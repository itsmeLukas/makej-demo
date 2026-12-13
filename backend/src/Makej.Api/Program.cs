using Makej.Api.Data;
using Makej.Api.Data.Interceptors;
using Makej.Api.Features.Jobs.CreateJob;
using Makej.Api.Features.Jobs.GetJob;
using Makej.Api.Features.Jobs.GetJobs;
using Makej.Api.Features.Jobs.UpdateJob;
using Makej.Api.Features.JobTasks.CompleteJobTask;
using Makej.Api.Features.JobTasks.CreateJobTask;
using Makej.Api.Features.JobTasks.UpdateJobTask;
using Makej.Api.Shared.ErrorHandling;
using Makej.Api.Shared.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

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

builder.Services.Configure<RouteHandlerOptions>(options =>
{
    options.ThrowOnBadRequest = false;
});

builder.Services.AddValidation();
builder.Services.AddProblemDetails();

var app = builder.Build();


// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseHttpsRedirection();

app.MapGet("/api/health", () =>
{
    var healthResponse = new HealthResponse
    (
     "healthy",
     "Makej Api"
    );
    return Results.Ok<HealthResponse>(healthResponse);
});

app.MapCreateJobEndpoint();
app.MapGetJobsEndpoint();
app.MapGetJobEndpoint();
app.MapCreateJobTaskEndpoint();
app.MapCompleteJobTaskEndpoint();
app.MapUpdateJobEndpoint();
app.MapUpdateJobTaskEndpoint();

app.Run();

public record HealthResponse(string Status, string Service);

public partial class Program
{

}