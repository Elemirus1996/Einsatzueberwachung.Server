using System.Text;
using Einsatzueberwachung.Server.Controllers;
using Einsatzueberwachung.Server.Models;
using Einsatzueberwachung.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Einsatzueberwachung.Tests;

public sealed class LiveTrackingTransferControllerTests
{
    [Fact]
    public void TransferEndpoints_ReturnClaimedFileAndCompletionStatuses()
    {
        var service = new LiveTrackingTransferService(TimeProvider.System);
        string clientId = Guid.NewGuid().ToString("N");
        service.ReportHeartbeat(new LiveTrackingHeartbeatRequest
        {
            ClientId = clientId,
            ClientName = "Test-PC",
            Devices =
            [
                new LiveTrackingDeviceHeartbeat
                {
                    DeviceId = "garmin-storage",
                    DisplayName = "Garmin-Handgerät",
                    HardwareId = "VID_091E&PID_2E8D",
                    ModeLabel = "Massenspeicher",
                    CanWriteGpx = true
                }
            ]
        }, out _);
        string gpx = "<?xml version=\"1.0\"?><gpx/>";
        Guid jobId = service.QueueGpxTransfer(clientId, "garmin-storage", "Suchgebiet.gpx", gpx);
        var controller = new LiveTrackingTransferController(service);

        ActionResult<LiveTrackingTransferJobResponse> claim = controller.ClaimNext(clientId, CancellationToken.None);
        var job = Assert.IsType<LiveTrackingTransferJobResponse>(Assert.IsType<OkObjectResult>(claim.Result).Value);
        Assert.Equal(jobId, job.JobId);

        var file = Assert.IsType<FileContentResult>(
            controller.GetContent(job.JobId, clientId, CancellationToken.None));
        Assert.Equal("application/gpx+xml", file.ContentType);
        Assert.Equal(Encoding.UTF8.GetBytes(gpx), file.FileContents);

        var completion = new CompleteLiveTrackingTransferRequest
        {
            ClientId = clientId,
            Succeeded = true,
            Message = "Datei gespeichert."
        };
        Assert.IsType<NoContentResult>(
            controller.Complete(job.JobId, completion, CancellationToken.None));
    }

    [Fact]
    public void ClaimNext_ReturnsNoContentWhenNoJobIsWaiting()
    {
        var service = new LiveTrackingTransferService(TimeProvider.System);
        var controller = new LiveTrackingTransferController(service);
        string clientId = Guid.NewGuid().ToString("N");
        service.ReportHeartbeat(new LiveTrackingHeartbeatRequest
        {
            ClientId = clientId,
            ClientName = "Test-PC",
            Devices = []
        }, out _);

        ActionResult<LiveTrackingTransferJobResponse> result =
            controller.ClaimNext(clientId, CancellationToken.None);

        Assert.IsType<NoContentResult>(result.Result);
    }
}
