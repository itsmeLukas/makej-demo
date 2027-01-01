using System.Net.Http.Headers;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Makej.Api.Data;
using Makej.Api.Data.Interceptors;
using Makej.Api.Features.AiCommands;
using Makej.Api.Features.AiProposals.CancelAiProposal;
using Makej.Api.Features.AiProposals.ConfirmAiProposal;
using Makej.Api.Features.Auth.GetCsrfToken;
using Makej.Api.Features.Auth.GetCurrentUser;
using Makej.Api.Features.Auth.Login;
using Makej.Api.Features.Auth.Logout;
using Makej.Api.Features.Auth.Provisioning;
using Makej.Api.Features.CrewMembers.GetCrewMembers;
using Makej.Api.Features.Jobs.CreateJob;
using Makej.Api.Features.Jobs.GetJob;
using Makej.Api.Features.Jobs.GetJobs;
using Makej.Api.Features.Jobs.UpdateJob;
using Makej.Api.Features.JobTasks.CompleteJobTask;
using Makej.Api.Features.JobTasks.CreateJobTask;
using Makej.Api.Features.JobTasks.UpdateJobTask;
using Makej.Api.Shared.ErrorHandling;
using Makej.Api.Shared.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Anthropic;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using Anthropic.Models.Messages;
using Makej.Api.Features.AiCommands.InterpretCommand;
using Makej.Api.Features.AiCommands.TranscribeCommand;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddOpenApi();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<AuditingInterceptor>();

// Fail fast if the database connection string is missing.
var connectionString = builder.Configuration
    .GetConnectionString("PostgresConnection")
    ?? throw new InvalidOperationException(
        "Connection string 'PostgresConnection' is missing.");

builder.Services.AddDbContext<MakejDbContext>(
    (serviceProvider, options) => options
        .UseNpgsql(connectionString)
        // Suppress raw query exceptions in EF logs.
        // The exception still propagates; GlobalExceptionHandler logs a safe correlated error.
        .ConfigureWarnings(warnings =>
            warnings.Ignore(CoreEventId.QueryIterationFailed))
        .AddInterceptors(serviceProvider.GetRequiredService<AuditingInterceptor>())
);

builder.Services.AddIdentityCore<IdentityUser<Guid>>()
    .AddEntityFrameworkStores<MakejDbContext>()
    .AddSignInManager();

builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddIdentityCookies();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = false;
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});

builder.Services.Configure<IdentityOptions>(options =>
{
    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
    options.Password.RequiredLength = 15;
    options.Password.RequireDigit = false;
    options.Password.RequireLowercase = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireNonAlphanumeric = false;
});

builder.Services.Configure<SecurityStampValidatorOptions>(options =>
{
    options.ValidationInterval = TimeSpan.Zero;
});

builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.SuppressReadingTokenFromFormBody = true;
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth-login", context =>
    {
        var ipAddress = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: ipAddress,
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }
        );
    });
    options.AddPolicy("ai-commands", context =>
    {
        var ipAddress = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: ipAddress,
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }
        );
    });
});

builder.Services.Configure<RouteHandlerOptions>(options =>
{
    options.ThrowOnBadRequest = false;
});

builder.Services.AddValidation();
builder.Services.AddProblemDetails();

builder.Services.ConfigureHttpJsonOptions(
    options =>
    {
        options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
    }
);

builder.Services.Configure<AiOptions>(
    config: builder.Configuration.GetSection("Ai")
);

builder.Services.AddSingleton<IChatClient>(
    serviceProvider =>
    {
        var options = serviceProvider.GetRequiredService<IOptions<AiOptions>>().Value;
        var configuration = serviceProvider.GetRequiredService<IConfiguration>();
        var apiKey = configuration["Anthropic:ApiKey"];
        return AnthropicChatClientFactory.Create(options, apiKey);
    }
);

builder.Services.AddSingleton<CommandInterpreter>();

builder.Services.Configure<SpeechTranscriberOptions>(
    config: builder.Configuration.GetSection("SpeechToText")
);

builder.Services.AddHttpClient<SpeechTranscriber>(
    (serviceProvider, httpClient) =>
    {
        var options = serviceProvider.GetRequiredService<IOptions<SpeechTranscriberOptions>>().Value;
        var configuration = serviceProvider.GetRequiredService<IConfiguration>();
        var apiKey = configuration["OpenAI:ApiKey"];

        if (string.IsNullOrWhiteSpace(options.Model) || string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Speech-to-text model or OpenAI API key is missing.");

        httpClient.BaseAddress = new Uri("https://api.openai.com/v1/");
        httpClient.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
        httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
    }
);


var app = builder.Build();

if (args.Contains("--provision-user=true", StringComparer.Ordinal))
{
    if (!app.Environment.IsDevelopment())
    {
        throw new InvalidOperationException(
            "Local provisioning requires the Development environment.");
    }

    try
    {
        await UserProvisioner.ProvisionAsync(app.Services);
    }
    finally
    {
        await app.DisposeAsync();
    }

    return;
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseHttpsRedirection();

app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapGet("/api/health", () =>
{
    var healthResponse = new HealthResponse(
        "healthy",
        "Makej Api"
    );

    return Results.Ok<HealthResponse>(healthResponse);
})
.AllowAnonymous();

// Standard API routes share one CSRF filter; safe HTTP methods pass through.
// The metadata is used by a regression test to detect new writes outside this group.
var api = app.MapGroup(string.Empty)
    .AddEndpointFilter<CsrfValidationFilter>()
    .WithMetadata(typeof(CsrfValidationFilter));

api.MapLoginEndpoint();
api.MapLogoutEndpoint();
api.MapCreateJobEndpoint();
api.MapGetJobsEndpoint();
api.MapGetJobEndpoint();
api.MapCreateJobTaskEndpoint();
api.MapCompleteJobTaskEndpoint();
api.MapUpdateJobEndpoint();
api.MapUpdateJobTaskEndpoint();
api.MapGetCsrfTokenEndpoint();
api.MapGetCurrentUserEndpoint();
api.MapGetCrewMembersEndpoint();
api.MapConfirmAiProposalEndpoint();
api.MapCancelAiProposalEndpoint();
api.MapInterpretCommandEndpoint();
api.MapTranscribeCommandEndpoint();

app.Run();

public record HealthResponse(string Status, string Service);

public partial class Program
{

}