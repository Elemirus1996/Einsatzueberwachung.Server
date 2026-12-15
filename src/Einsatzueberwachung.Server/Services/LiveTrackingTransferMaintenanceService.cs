namespace Einsatzueberwachung.Server.Services;

internal sealed class LiveTrackingTransferMaintenanceService(
    ILiveTrackingTransferService transferService,
    ILogger<LiveTrackingTransferMaintenanceService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
                transferService.PruneExpired();
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogDebug("LiveTracking-Transferbereinigung beendet.");
        }
    }
}
