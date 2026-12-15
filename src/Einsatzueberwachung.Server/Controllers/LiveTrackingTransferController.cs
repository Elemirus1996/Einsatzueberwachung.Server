using Einsatzueberwachung.Server.Models;
using Einsatzueberwachung.Server.Security;
using Einsatzueberwachung.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Einsatzueberwachung.Server.Controllers;

/// <summary>Client-initiierte GPX-Übertragung an online erkannte Garmin-Geräte.</summary>
[ApiController]
[Route("api/live-tracking")]
[Produces("application/json")]
[AllowAnonymous]
[RequireLiveTrackingKey]
public sealed class LiveTrackingTransferController(
    ILiveTrackingTransferService transferService) : ControllerBase
{
    /// <summary>Meldet den aktuellen LiveTracking-Client und sein Garmin-Geräteinventar.</summary>
    [HttpPost("clients/heartbeat")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public IActionResult Heartbeat(
        [FromBody] LiveTrackingHeartbeatRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        LiveTrackingHeartbeatResult result = transferService.ReportHeartbeat(request, out string? error);
        return result switch
        {
            LiveTrackingHeartbeatResult.Accepted => NoContent(),
            LiveTrackingHeartbeatResult.CapacityReached =>
                Problem(statusCode: StatusCodes.Status429TooManyRequests, title: "Zu viele LiveTracking-Clients", detail: error),
            _ => Problem(statusCode: StatusCodes.Status400BadRequest, title: "Ungültiger Heartbeat", detail: error)
        };
    }

    /// <summary>Übernimmt den nächsten GPX-Transferauftrag für diesen Client.</summary>
    [HttpGet("transfers/next")]
    [ProducesResponseType(typeof(LiveTrackingTransferJobResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public ActionResult<LiveTrackingTransferJobResponse> ClaimNext(
        [FromQuery] string clientId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Guid.TryParseExact(clientId, "N", out _))
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Ungültige Client-ID");

        LiveTrackingTransferJobResponse? job = transferService.ClaimNext(clientId);
        if (job is null)
            return NoContent();

        return Ok(job);
    }

    /// <summary>Liefert den GPX-Inhalt eines übernommenen Transferauftrags.</summary>
    [HttpGet("transfers/{jobId:guid}/content")]
    [Produces("application/gpx+xml")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public IActionResult GetContent(
        Guid jobId,
        [FromQuery] string clientId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Guid.TryParseExact(clientId, "N", out _))
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Ungültige Client-ID");

        byte[]? content = transferService.ReadPayload(clientId, jobId);
        return content is null
            ? NotFound()
            : File(content, "application/gpx+xml");
    }

    /// <summary>Meldet das Ergebnis des lokalen Schreibvorgangs.</summary>
    [HttpPost("transfers/{jobId:guid}/complete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public IActionResult Complete(
        Guid jobId,
        [FromBody] CompleteLiveTrackingTransferRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return transferService.Complete(request.ClientId, jobId, request.Succeeded, request.Message) switch
        {
            LiveTrackingTransferCompletionResult.Completed => NoContent(),
            LiveTrackingTransferCompletionResult.Conflict =>
                Problem(statusCode: StatusCodes.Status409Conflict, title: "Transferauftrag wurde bereits abgeschlossen"),
            _ => NotFound()
        };
    }
}
