using Gouws.HideMyEmail.Web.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Gouws.HideMyEmail.Web.Infrastructure;

/// <summary>Healthy when the SQLite database accepts a connection.</summary>
internal sealed class DatabaseHealthCheck(HideMyEmailDbContext db) : IHealthCheck
{
	public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context,
		CancellationToken cancellationToken = default) =>
		await db.Database.CanConnectAsync(cancellationToken)
			? HealthCheckResult.Healthy()
			: HealthCheckResult.Unhealthy("Database is unreachable.");
}
