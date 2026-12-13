using Makej.Api.Shared.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Makej.Api.Data.Interceptors;

public class AuditingInterceptor(
    TimeProvider timeProvider
) : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default(CancellationToken))
    {

        ApplyAuditing(eventData.Context);
        return new ValueTask<InterceptionResult<int>>(result);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ApplyAuditing(eventData.Context);
        return result;
    }

    private void ApplyAuditing(DbContext? dbContext)
    {
        if (dbContext == null)
            return;
        var entries = dbContext.ChangeTracker.Entries<IAuditableEntity>();
        var utcNow = timeProvider.GetUtcNow().UtcDateTime;

        foreach (var entry in entries)
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Property(e => e.UpdatedAt).CurrentValue = entry.Entity.CreatedAt;
                    break;

                case EntityState.Modified:
                    entry.Property(e => e.UpdatedAt).CurrentValue = utcNow;
                    break;
            }
        }
    }
}
