using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MoneyCare.Data;

namespace MoneyCare.Services;

public sealed class BankSimSyncBackgroundService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<BankSimSyncBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalSeconds = configuration.GetValue<int?>("BankSim:SyncIntervalSeconds") ?? 60;
        var interval = TimeSpan.FromSeconds(Math.Clamp(intervalSeconds, 15, 3600));

        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var syncService = scope.ServiceProvider.GetRequiredService<BankSimSyncService>();
                var results = await syncService.SyncAllActiveAsync(stoppingToken);
                var failed = results.Count(result => !result.Success);
                logger.LogInformation(
                    "Periodic BankSim sync finished for {AccountCount} accounts; {FailedCount} failed.",
                    results.Count,
                    failed);
            }
            catch (SqlException ex)
            {
                logger.LogError(ex, "Database error during periodic BankSim synchronization.");
            }
            catch (DbUpdateException ex)
            {
                logger.LogError(ex, "Could not persist periodic BankSim synchronization results.");
            }
            catch (HttpRequestException ex)
            {
                logger.LogError(ex, "Could not contact BankSim during periodic synchronization.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
