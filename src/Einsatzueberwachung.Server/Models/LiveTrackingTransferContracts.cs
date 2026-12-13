using System.ComponentModel.DataAnnotations;

namespace Einsatzueberwachung.Server.Models;

/// <summary>Eine aktuelle Garmin-Geräteinventarliste eines LiveTracking-Clients.</summary>
public sealed record LiveTrackingHeartbeatRequest
{
    [Required, StringLength(32, MinimumLength = 32), RegularExpression("^[A-Fa-f0-9]{32}$")]
    public required string ClientId { get; init; }

    [Required, StringLength(128, MinimumLength = 1)]
    public required string ClientName { get; init; }

    [Required, MaxLength(64)]
    public required List<LiveTrackingDeviceHeartbeat> Devices { get; init; }
}

/// <summary>Ein lokal erkanntes Garmin-Gerät; lokale Laufwerkspfade werden nicht übertragen.</summary>
public sealed record LiveTrackingDeviceHeartbeat
{
    [Required, StringLength(512, MinimumLength = 1)]
    public required string DeviceId { get; init; }

    [Required, StringLength(128, MinimumLength = 1)]
    public required string DisplayName { get; init; }

    [StringLength(256)]
    public string HardwareId { get; init; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 1)]
    public required string ModeLabel { get; init; }

    public bool CanWriteGpx { get; init; }
}

/// <summary>Quittung eines GPX-Transferauftrags durch den LiveTracking-Client.</summary>
public sealed record CompleteLiveTrackingTransferRequest
{
    [Required, StringLength(32, MinimumLength = 32), RegularExpression("^[A-Fa-f0-9]{32}$")]
    public required string ClientId { get; init; }

    public required bool Succeeded { get; init; }

    [StringLength(512)]
    public string? Message { get; init; }
}

/// <summary>Metadaten eines vom LiveTracking-Client übernommenen GPX-Auftrags.</summary>
public sealed record LiveTrackingTransferJobResponse(
    Guid JobId,
    string DeviceId,
    string FileName,
    string Sha256,
    long Length,
    DateTimeOffset CreatedAt);
