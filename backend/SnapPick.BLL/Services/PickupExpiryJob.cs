namespace SnapPick.BLL.Services;

// Background job (every 15 minutes): pickup reminders before the deadline, then expiry and return to sender.
public class PickupExpiryJob(IServiceScopeFactory scopes, ILogger<PickupExpiryJob> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var (reminded, expired) = await scope.ServiceProvider.GetRequiredService<ParcelService>().RunPickupDeadlines();
                if (reminded + expired > 0)
                    logger.LogInformation("Pickup deadlines: {Reminded} reminders sent, {Expired} parcels expired and sent back", reminded, expired);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Pickup deadline job failed");
            }
            await Task.Delay(Interval, stoppingToken);
        }
    }
}
