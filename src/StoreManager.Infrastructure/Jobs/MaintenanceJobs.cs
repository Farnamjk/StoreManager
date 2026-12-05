using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using StoreManager.Application.Interfaces;

namespace StoreManager.Infrastructure.Jobs;

/// <summary>
/// Recurring maintenance, run by Hangfire (daily) and on demand from the
/// admin jobs endpoint. Keeps the database tidy: expired refresh tokens,
/// old audit rows and expired coupons.
/// </summary>
public sealed class MaintenanceJobs(IAppDbContext db, IConfiguration configuration, ILogger<MaintenanceJobs> logger)
{
    public async Task CleanupAsync()
    {
        var now = DateTime.UtcNow;

        // Expired refresh tokens, plus revoked ones older than 7 days.
        var expiredTokens = await db.RefreshTokens
            .Where(t => t.ExpiresAt < now || (t.RevokedAt != null && t.RevokedAt < now.AddDays(-7)))
            .ExecuteDeleteAsync();
        _ = expiredTokens;

        // Audit log pruning (retention configurable, default 90 days).
        var retentionDays = configuration.GetValue("Hangfire:AuditRetentionDays", 90);
        var prunedAudits = await db.AuditLogs
            .Where(a => a.CreatedAt < now.AddDays(-retentionDays))
            .ExecuteDeleteAsync();

        // Expired coupons are deactivated (never deleted — history matters).
        var expiredCoupons = await db.Coupons
            .Where(c => c.IsActive && c.ExpiresAt != null && c.ExpiresAt < now)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.IsActive, false));

        logger.LogInformation(
            "Maintenance cleanup finished: {Tokens} refresh tokens removed, {Audits} audit rows pruned, {Coupons} coupons deactivated",
            expiredTokens, prunedAudits, expiredCoupons);
    }
}
