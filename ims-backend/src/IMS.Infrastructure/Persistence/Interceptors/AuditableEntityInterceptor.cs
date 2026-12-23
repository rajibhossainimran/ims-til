using System.Text.Json;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Common;
using IMS.Domain.Entities;
using IMS.Domain.Entities.Identity;
using IMS.Domain.Entities.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace IMS.Infrastructure.Persistence.Interceptors
{
    /// <summary>Stamps created/updated fields and writes audit rows in the same transaction as the change.</summary>
    public class AuditableEntityInterceptor : SaveChangesInterceptor
    {
        // Session bookkeeping, not business changes.
        private static readonly HashSet<string> Ignored =
        [
            nameof(User.LastSeenAt), nameof(User.IsSignedIn), nameof(User.RefreshTokenHash), nameof(User.RefreshTokenExpiry), nameof(User.FailedLoginAttempts),
            nameof(User.LockoutEnd), nameof(User.LastLoginAt),
            nameof(IAuditableEntity.UpdatedAt), nameof(IAuditableEntity.UpdatedBy)
        ];

        private readonly ICurrentUserService _currentUser;

        public AuditableEntityInterceptor(ICurrentUserService currentUser)
        {
            _currentUser = currentUser;
        }

        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            Apply(eventData.Context);
            return base.SavingChanges(eventData, result);
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Apply(eventData.Context);
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        private void Apply(DbContext? context)
        {
            if (context == null) return;

            var now = DateTime.UtcNow;
            var logs = new List<AuditLog>();

            foreach (var entry in context.ChangeTracker.Entries().ToList())
            {
                // The stock ledger is its own audit trail.
                if (entry.Entity is AuditLog or StockLedgerEntry || entry.State is EntityState.Unchanged or EntityState.Detached)
                    continue;

                if (entry.Entity is IAuditableEntity auditable)
                {
                    if (entry.State == EntityState.Added)
                    {
                        if (auditable.CreatedAt == default) auditable.CreatedAt = now;
                        auditable.CreatedBy = _currentUser.UserId;
                    }
                    // Anonymous saves are logins and token refreshes; they are not edits.
                    else if (entry.State == EntityState.Modified && _currentUser.UserId != null)
                    {
                        auditable.UpdatedAt = now;
                        auditable.UpdatedBy = _currentUser.UserId;
                    }
                }

                var changes = Changes(entry);
                if (changes.Count == 0) continue;

                logs.Add(new AuditLog
                {
                    Timestamp = now,
                    EntityType = entry.Metadata.ClrType.Name,
                    EntityKey = string.Join(",", entry.Properties.Where(p => p.Metadata.IsPrimaryKey()).Select(p => p.CurrentValue)),
                    Action = entry.State.ToString(),
                    ChangesJson = JsonSerializer.Serialize(changes),
                    ActorId = _currentUser.UserId,
                    ActorName = _currentUser.Username,
                    IpAddress = _currentUser.IpAddress
                });
            }

            context.Set<AuditLog>().AddRange(logs);
        }

        private static Dictionary<string, object?> Changes(EntityEntry entry)
        {
            var changes = new Dictionary<string, object?>();
            foreach (var property in entry.Properties)
            {
                var name = property.Metadata.Name;
                if (Ignored.Contains(name)) continue;
                if (entry.State == EntityState.Modified &&
                    (!property.IsModified || Equals(property.OriginalValue, property.CurrentValue))) continue;

                var isSecret = name == nameof(User.PasswordHash);
                changes[name] = isSecret ? "***" : new
                {
                    old = entry.State == EntityState.Added ? null : property.OriginalValue,
                    @new = entry.State == EntityState.Deleted ? null : property.CurrentValue
                };
            }
            return changes;
        }
    }
}
