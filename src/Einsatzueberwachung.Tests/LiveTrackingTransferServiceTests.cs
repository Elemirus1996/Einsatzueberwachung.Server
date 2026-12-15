using System.Text;
using Einsatzueberwachung.Server.Models;
using Einsatzueberwachung.Server.Services;

namespace Einsatzueberwachung.Tests;

public sealed class LiveTrackingTransferServiceTests
{
    [Fact]
    public void GetOnlineDevices_ExcludesExpiredClients_AndPreservesCurrentInventory()
    {
        var clock = new ManualTimeProvider(DateTimeOffset.Parse("2026-01-01T00:00:00Z"));
        var service = new LiveTrackingTransferService(clock);
        string clientId = Guid.NewGuid().ToString("N");

        Assert.Equal(
            LiveTrackingHeartbeatResult.Accepted,
            service.ReportHeartbeat(Heartbeat(clientId,
                Device("gps", "GPSMAP", "USB-GPS", canWriteGpx: false),
                Device("storage", "Garmin-Handgerät", "Massenspeicher", canWriteGpx: true)),
                out string? error));
        Assert.Null(error);

        IReadOnlyList<LiveTrackingTransferDevice> online = service.GetOnlineDevices();
        Assert.Equal(2, online.Count);
        Assert.True(Assert.Single(online, device => device.DeviceId == "storage").CanWriteGpx);

        clock.Advance(LiveTrackingTransferService.ClientOnlineWindow + TimeSpan.FromTicks(1));
        Assert.Empty(service.GetOnlineDevices());
    }

    [Fact]
    public void TransferJobs_AreClaimedOnlyByTheirClient_AndCompletedOnce()
    {
        var service = new LiveTrackingTransferService(TimeProvider.System);
        string targetClientId = Guid.NewGuid().ToString("N");
        string otherClientId = Guid.NewGuid().ToString("N");
        service.ReportHeartbeat(Heartbeat(targetClientId, Device("storage", "GPSMAP", "Massenspeicher", true)), out _);
        service.ReportHeartbeat(Heartbeat(otherClientId, Device("other", "Garmin", "Massenspeicher", true)), out _);

        Guid jobId = service.QueueGpxTransfer(targetClientId, "storage", "Route.gpx", "<gpx>route</gpx>");

        Assert.Null(service.ClaimNext(otherClientId));
        LiveTrackingTransferJobResponse job = Assert.IsType<LiveTrackingTransferJobResponse>(service.ClaimNext(targetClientId));
        Assert.Equal(jobId, job.JobId);
        Assert.Equal("Route.gpx", job.FileName);
        Assert.Equal(Encoding.UTF8.GetBytes("<gpx>route</gpx>"), service.ReadPayload(targetClientId, jobId));
        Assert.Equal(
            LiveTrackingTransferCompletionResult.NotFound,
            service.Complete(otherClientId, jobId, true, "wrong client"));
        Assert.Equal(
            LiveTrackingTransferCompletionResult.Completed,
            service.Complete(targetClientId, jobId, true, "Datei gespeichert."));
        Assert.Equal(
            LiveTrackingTransferCompletionResult.Conflict,
            service.Complete(targetClientId, jobId, true, "duplicate result"));

        LiveTrackingTransferJobStatus status = Assert.IsType<LiveTrackingTransferJobStatus>(service.GetStatus(jobId));
        Assert.Equal(LiveTrackingTransferState.Completed, status.State);
        Assert.Equal("Datei gespeichert.", status.Message);
    }

    [Fact]
    public void QueueGpxTransfer_RejectsOfflineAndNonMassStorageDevices()
    {
        var clock = new ManualTimeProvider(DateTimeOffset.Parse("2026-01-01T00:00:00Z"));
        var service = new LiveTrackingTransferService(clock);
        string clientId = Guid.NewGuid().ToString("N");
        service.ReportHeartbeat(Heartbeat(clientId, Device("gps", "GPS", "USB-GPS", canWriteGpx: false)), out _);

        Assert.Throws<InvalidOperationException>(
            () => service.QueueGpxTransfer(clientId, "gps", "Route.gpx", "<gpx/>"));

        clock.Advance(LiveTrackingTransferService.ClientOnlineWindow + TimeSpan.FromTicks(1));
        Assert.Throws<InvalidOperationException>(
            () => service.QueueGpxTransfer(clientId, "gps", "Route.gpx", "<gpx/>"));
    }

    [Fact]
    public void PruneExpired_FailsQueuedJobsWhenClientGoesOffline()
    {
        var clock = new ManualTimeProvider(DateTimeOffset.Parse("2026-01-01T00:00:00Z"));
        var service = new LiveTrackingTransferService(clock);
        string clientId = Guid.NewGuid().ToString("N");
        service.ReportHeartbeat(Heartbeat(clientId, Device("storage", "GPSMAP", "Massenspeicher", true)), out _);
        Guid jobId = service.QueueGpxTransfer(clientId, "storage", "Route.gpx", "<gpx/>");

        clock.Advance(LiveTrackingTransferService.ClientOnlineWindow + TimeSpan.FromTicks(1));
        service.PruneExpired();

        LiveTrackingTransferJobStatus status = Assert.IsType<LiveTrackingTransferJobStatus>(service.GetStatus(jobId));
        Assert.Equal(LiveTrackingTransferState.Failed, status.State);
        Assert.Contains("nicht mehr online", status.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static LiveTrackingHeartbeatRequest Heartbeat(
        string clientId,
        params LiveTrackingDeviceHeartbeat[] devices) =>
        new()
        {
            ClientId = clientId,
            ClientName = "Test-PC",
            Devices = devices.ToList()
        };

    private static LiveTrackingDeviceHeartbeat Device(
        string deviceId,
        string displayName,
        string mode,
        bool canWriteGpx) =>
        new()
        {
            DeviceId = deviceId,
            DisplayName = displayName,
            HardwareId = "VID_091E&PID_1234",
            ModeLabel = mode,
            CanWriteGpx = canWriteGpx
        };

    private sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan amount) => _now += amount;
    }
}
