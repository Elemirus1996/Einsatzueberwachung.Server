using System.Security.Cryptography;
using System.Text;
using Einsatzueberwachung.Server.Models;

namespace Einsatzueberwachung.Server.Services;

public interface ILiveTrackingTransferService
{
    event Action? Changed;

    IReadOnlyList<LiveTrackingTransferDevice> GetOnlineDevices();
    LiveTrackingHeartbeatResult ReportHeartbeat(LiveTrackingHeartbeatRequest request, out string? error);
    Guid QueueGpxTransfer(string clientId, string deviceId, string fileName, string gpxContent);
    LiveTrackingTransferJobResponse? ClaimNext(string clientId);
    byte[]? ReadPayload(string clientId, Guid jobId);
    LiveTrackingTransferCompletionResult Complete(
        string clientId,
        Guid jobId,
        bool succeeded,
        string? message);
    LiveTrackingTransferJobStatus? GetStatus(Guid jobId);
    void PruneExpired();
}

public enum LiveTrackingHeartbeatResult
{
    Accepted,
    Invalid,
    CapacityReached,
}

public enum LiveTrackingTransferCompletionResult
{
    Completed,
    NotFound,
    Conflict,
}

public enum LiveTrackingTransferState
{
    Queued,
    InProgress,
    Completed,
    Failed,
}

/// <summary>Online erkanntes Garmin-Gerät und dessen Transferfähigkeit.</summary>
public sealed record LiveTrackingTransferDevice(
    string SelectionId,
    string ClientId,
    string ClientName,
    string DeviceId,
    string DisplayName,
    string HardwareId,
    string ModeLabel,
    bool CanWriteGpx,
    DateTimeOffset LastSeenAt);

/// <summary>Transferstatus für die Kartenansicht.</summary>
public sealed record LiveTrackingTransferJobStatus(
    Guid JobId,
    string FileName,
    string ClientName,
    string DeviceName,
    LiveTrackingTransferState State,
    string Message,
    DateTimeOffset UpdatedAt);

/// <summary>GPX-Datei und ausgewähltes Online-Gerät aus der Kartenansicht.</summary>
public sealed record GpxTransferPayload(string SelectionId, string FileName, string Content);

public sealed class LiveTrackingTransferService(TimeProvider timeProvider) : ILiveTrackingTransferService
{
    public static readonly TimeSpan ClientOnlineWindow = TimeSpan.FromSeconds(30);
    public const int MaxDevicesPerClient = 64;

    private static readonly TimeSpan JobLease = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan QueuedJobLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan CompletedJobLifetime = TimeSpan.FromHours(1);
    private const int MaxClients = 32;
    private const int MaxActiveJobs = 20;
    private const int MaxTransferAttempts = 3;
    private const int MaxGpxBytes = 2 * 1024 * 1024;
    private const int MaxFileStemLength = 64;

    private readonly object _sync = new();
    private readonly Dictionary<string, ClientState> _clients = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, TransferJob> _jobs = new();

    public event Action? Changed;

    public IReadOnlyList<LiveTrackingTransferDevice> GetOnlineDevices()
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        lock (_sync)
        {
            return _clients.Values
                .Where(client => IsOnline(client, now))
                .SelectMany(client => client.Devices.Select(device => new LiveTrackingTransferDevice(
                    CreateSelectionId(client.ClientId, device.DeviceId),
                    client.ClientId,
                    client.ClientName,
                    device.DeviceId,
                    device.DisplayName,
                    device.HardwareId,
                    device.ModeLabel,
                    device.CanWriteGpx,
                    client.LastSeenAt)))
                .OrderBy(device => device.ClientName, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(device => device.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(device => device.HardwareId, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
    }

    public LiveTrackingHeartbeatResult ReportHeartbeat(LiveTrackingHeartbeatRequest request, out string? error)
    {
        ArgumentNullException.ThrowIfNull(request);
        error = null;

        if (!TryNormalizeClientId(request.ClientId, out string clientId) ||
            !IsValidText(request.ClientName, 128) ||
            request.Devices is null ||
            request.Devices.Count > MaxDevicesPerClient ||
            request.Devices.Any(device => !IsValidDevice(device)) ||
            request.Devices.Select(device => device.DeviceId).Distinct(StringComparer.Ordinal).Count() != request.Devices.Count)
        {
            error = "Client- oder Geräteinventar ist ungültig.";
            return LiveTrackingHeartbeatResult.Invalid;
        }

        LiveTrackingDeviceHeartbeat[] devices = request.Devices
            .Select(device => device with
            {
                CanWriteGpx = device.CanWriteGpx &&
                    device.ModeLabel.Contains("Massenspeicher", StringComparison.OrdinalIgnoreCase)
            })
            .ToArray();

        DateTimeOffset now = timeProvider.GetUtcNow();
        bool changed;
        LiveTrackingHeartbeatResult result;

        lock (_sync)
        {
            changed = PruneExpiredLocked(now);
            if (!_clients.ContainsKey(clientId) && _clients.Count >= MaxClients)
            {
                error = "Maximale Anzahl verbundener LiveTracking-Clients erreicht.";
                result = LiveTrackingHeartbeatResult.CapacityReached;
            }
            else
            {
                bool inventoryChanged = !_clients.TryGetValue(clientId, out ClientState? previous) ||
                    !string.Equals(previous.ClientName, request.ClientName.Trim(), StringComparison.Ordinal) ||
                    !previous.Devices.SequenceEqual(devices);

                _clients[clientId] = new ClientState(clientId, request.ClientName.Trim(), devices, now);
                changed |= inventoryChanged;
                if (inventoryChanged)
                    FailJobsForUnavailableDevicesLocked(clientId, devices, now);

                result = LiveTrackingHeartbeatResult.Accepted;
            }
        }

        if (changed)
            Changed?.Invoke();

        return result;
    }

    public Guid QueueGpxTransfer(string clientId, string deviceId, string fileName, string gpxContent)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(gpxContent);

        if (!TryNormalizeClientId(clientId, out string normalizedClientId))
            throw new ArgumentException("LiveTracking-Client-ID ist ungültig.", nameof(clientId));

        string safeFileName = NormalizeFileName(fileName);
        byte[] content = Encoding.UTF8.GetBytes(gpxContent);
        if (content.Length > MaxGpxBytes)
            throw new ArgumentException("Die GPX-Datei überschreitet die zulässige Größe.", nameof(gpxContent));

        DateTimeOffset now = timeProvider.GetUtcNow();
        Guid jobId = Guid.NewGuid();

        lock (_sync)
        {
            if (!_clients.TryGetValue(normalizedClientId, out ClientState? client) ||
                !IsOnline(client, now))
            {
                throw new InvalidOperationException("Das ausgewählte LiveTracking-Gerät ist nicht mehr online.");
            }

            LiveTrackingDeviceHeartbeat? device = client.Devices.FirstOrDefault(
                candidate => string.Equals(candidate.DeviceId, deviceId, StringComparison.Ordinal));
            if (device is null || !device.CanWriteGpx)
                throw new InvalidOperationException("Das ausgewählte Garmin-Gerät kann keine GPX-Dateien empfangen.");

            if (_jobs.Values.Count(job => IsActive(job.State)) >= MaxActiveJobs)
                throw new InvalidOperationException("Die Transfer-Warteschlange ist ausgelastet. Bitte später erneut versuchen.");

            _jobs.Add(jobId, new TransferJob(
                jobId,
                normalizedClientId,
                deviceId,
                safeFileName,
                content,
                Convert.ToHexString(SHA256.HashData(content)),
                now,
                now,
                LiveTrackingTransferState.Queued,
                "Wartet auf die LiveTracking-App.",
                0,
                null));
        }

        Changed?.Invoke();
        return jobId;
    }

    public LiveTrackingTransferJobResponse? ClaimNext(string clientId)
    {
        if (!TryNormalizeClientId(clientId, out string normalizedClientId))
            return null;

        DateTimeOffset now = timeProvider.GetUtcNow();
        LiveTrackingTransferJobResponse? response = null;
        bool changed;

        lock (_sync)
        {
            changed = PruneExpiredLocked(now);
            if (_clients.TryGetValue(normalizedClientId, out ClientState? client) && IsOnline(client, now))
            {
                TransferJob? job = _jobs.Values
                    .Where(candidate => candidate.ClientId == normalizedClientId &&
                        candidate.State == LiveTrackingTransferState.Queued)
                    .OrderBy(candidate => candidate.CreatedAt)
                    .FirstOrDefault();

                if (job is not null)
                {
                    if (!client.Devices.Any(device =>
                            device.DeviceId == job.DeviceId && device.CanWriteGpx))
                    {
                        FailJob(job, "Das Garmin-Gerät ist nicht mehr verfügbar.", now);
                        changed = true;
                    }
                    else
                    {
                        job.State = LiveTrackingTransferState.InProgress;
                        job.UpdatedAt = now;
                        job.Message = "GPX-Datei wird übertragen.";
                        job.Attempts++;
                        job.LeaseExpiresAt = now + JobLease;
                        response = new LiveTrackingTransferJobResponse(
                            job.JobId,
                            job.DeviceId,
                            job.FileName,
                            job.Sha256,
                            job.Content.Length,
                            job.CreatedAt);
                        changed = true;
                    }
                }
            }
        }

        if (changed)
            Changed?.Invoke();

        return response;
    }

    public byte[]? ReadPayload(string clientId, Guid jobId)
    {
        if (!TryNormalizeClientId(clientId, out string normalizedClientId))
            return null;

        lock (_sync)
        {
            if (!_jobs.TryGetValue(jobId, out TransferJob? job) ||
                job.ClientId != normalizedClientId ||
                job.State != LiveTrackingTransferState.InProgress)
            {
                return null;
            }

            return job.Content.ToArray();
        }
    }

    public LiveTrackingTransferCompletionResult Complete(
        string clientId,
        Guid jobId,
        bool succeeded,
        string? message)
    {
        if (!TryNormalizeClientId(clientId, out string normalizedClientId))
            return LiveTrackingTransferCompletionResult.NotFound;

        DateTimeOffset now = timeProvider.GetUtcNow();
        LiveTrackingTransferCompletionResult result;

        lock (_sync)
        {
            if (!_jobs.TryGetValue(jobId, out TransferJob? job) || job.ClientId != normalizedClientId)
                return LiveTrackingTransferCompletionResult.NotFound;

            if (job.State != LiveTrackingTransferState.InProgress)
                return LiveTrackingTransferCompletionResult.Conflict;

            job.State = succeeded ? LiveTrackingTransferState.Completed : LiveTrackingTransferState.Failed;
            job.UpdatedAt = now;
            job.LeaseExpiresAt = null;
            job.Message = NormalizeMessage(message, succeeded);
            if (_clients.TryGetValue(normalizedClientId, out ClientState? client))
                _clients[normalizedClientId] = client with { LastSeenAt = now };

            result = LiveTrackingTransferCompletionResult.Completed;
        }

        Changed?.Invoke();
        return result;
    }

    public LiveTrackingTransferJobStatus? GetStatus(Guid jobId)
    {
        lock (_sync)
        {
            if (!_jobs.TryGetValue(jobId, out TransferJob? job))
                return null;

            if (!_clients.TryGetValue(job.ClientId, out ClientState? client))
                return new LiveTrackingTransferJobStatus(
                    job.JobId, job.FileName, "LiveTracking", "Garmin-Gerät",
                    job.State, job.Message, job.UpdatedAt);

            LiveTrackingDeviceHeartbeat? device = client.Devices.FirstOrDefault(
                candidate => candidate.DeviceId == job.DeviceId);

            return new LiveTrackingTransferJobStatus(
                job.JobId,
                job.FileName,
                client.ClientName,
                device?.DisplayName ?? "Garmin-Gerät",
                job.State,
                job.Message,
                job.UpdatedAt);
        }
    }

    public void PruneExpired()
    {
        bool changed;
        lock (_sync)
            changed = PruneExpiredLocked(timeProvider.GetUtcNow());

        if (changed)
            Changed?.Invoke();
    }

    private bool PruneExpiredLocked(DateTimeOffset now)
    {
        bool changed = false;

        foreach (string clientId in _clients
                     .Where(pair => !IsOnline(pair.Value, now))
                     .Select(pair => pair.Key)
                     .ToArray())
        {
            _clients.Remove(clientId);
            changed = true;
        }

        foreach (TransferJob job in _jobs.Values.ToArray())
        {
            if (job.State is LiveTrackingTransferState.Completed or LiveTrackingTransferState.Failed)
            {
                if (now - job.UpdatedAt >= CompletedJobLifetime)
                {
                    _jobs.Remove(job.JobId);
                    changed = true;
                }
                continue;
            }

            if (!_clients.TryGetValue(job.ClientId, out ClientState? client))
            {
                FailJob(job, "Das LiveTracking-Gerät ist nicht mehr online.", now);
                changed = true;
                continue;
            }

            if (!client.Devices.Any(device => device.DeviceId == job.DeviceId && device.CanWriteGpx))
            {
                FailJob(job, "Das Garmin-Gerät ist nicht mehr verfügbar.", now);
                changed = true;
                continue;
            }

            if (job.State == LiveTrackingTransferState.Queued && now - job.CreatedAt >= QueuedJobLifetime)
            {
                FailJob(job, "Der GPX-Transferauftrag ist abgelaufen.", now);
                changed = true;
            }
            else if (job.State == LiveTrackingTransferState.InProgress &&
                     job.LeaseExpiresAt is { } leaseExpiresAt &&
                     leaseExpiresAt <= now)
            {
                if (job.Attempts >= MaxTransferAttempts)
                {
                    FailJob(job, "Die LiveTracking-App hat den Transfer nicht bestätigt.", now);
                }
                else
                {
                    job.State = LiveTrackingTransferState.Queued;
                    job.UpdatedAt = now;
                    job.LeaseExpiresAt = null;
                    job.Message = "Transfer wird erneut versucht.";
                }

                changed = true;
            }
        }

        return changed;
    }

    private void FailJobsForUnavailableDevicesLocked(
        string clientId,
        IReadOnlyList<LiveTrackingDeviceHeartbeat> devices,
        DateTimeOffset now)
    {
        foreach (TransferJob job in _jobs.Values.Where(job =>
                     job.ClientId == clientId && IsActive(job.State)))
        {
            if (!devices.Any(device => device.DeviceId == job.DeviceId && device.CanWriteGpx))
                FailJob(job, "Das Garmin-Gerät ist nicht mehr verfügbar.", now);
        }
    }

    private static bool IsValidDevice(LiveTrackingDeviceHeartbeat? device) =>
        device is not null &&
        IsValidText(device.DeviceId, 512) &&
        IsValidText(device.DisplayName, 128) &&
        IsValidOptionalText(device.HardwareId, 256) &&
        IsValidText(device.ModeLabel, 128);

    private static bool IsValidText(string value, int maxLength) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= maxLength &&
        !value.Any(char.IsControl);

    private static bool IsValidOptionalText(string? value, int maxLength) =>
        value is null || (value.Length <= maxLength && !value.Any(char.IsControl));

    private static bool TryNormalizeClientId(string? value, out string normalized)
    {
        if (Guid.TryParseExact(value, "N", out Guid parsed))
        {
            normalized = parsed.ToString("N");
            return true;
        }

        normalized = string.Empty;
        return false;
    }

    private static bool IsOnline(ClientState client, DateTimeOffset now) =>
        now - client.LastSeenAt <= ClientOnlineWindow;

    private static bool IsActive(LiveTrackingTransferState state) =>
        state is LiveTrackingTransferState.Queued or LiveTrackingTransferState.InProgress;

    private static string CreateSelectionId(string clientId, string deviceId)
    {
        byte[] value = Encoding.UTF8.GetBytes($"{clientId}\0{deviceId}");
        return Convert.ToBase64String(value).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    private static string NormalizeFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) ||
            fileName.Any(character => character is '/' or '\\' or ':') ||
            !fileName.EndsWith(".gpx", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Der Dateiname muss eine einzelne GPX-Datei sein.", nameof(fileName));
        }

        string stem = Path.GetFileNameWithoutExtension(fileName);
        var safeStem = new StringBuilder(stem.Length);
        foreach (char character in stem)
        {
            safeStem.Append(char.IsLetterOrDigit(character) || character is '-' or '_' or '.'
                ? character
                : '_');
        }

        string normalizedStem = safeStem.ToString().Trim('.', '_');
        if (normalizedStem.Length == 0)
            normalizedStem = "Einsatz";
        if (normalizedStem.Length > MaxFileStemLength)
            normalizedStem = normalizedStem[..MaxFileStemLength];

        return $"{normalizedStem}.gpx";
    }

    private static string NormalizeMessage(string? message, bool succeeded)
    {
        if (string.IsNullOrWhiteSpace(message))
            return succeeded ? "GPX-Transfer abgeschlossen." : "GPX-Transfer fehlgeschlagen.";

        string clean = new(message.Where(character => !char.IsControl(character)).Take(512).ToArray());
        return string.IsNullOrWhiteSpace(clean)
            ? succeeded ? "GPX-Transfer abgeschlossen." : "GPX-Transfer fehlgeschlagen."
            : clean;
    }

    private static void FailJob(TransferJob job, string message, DateTimeOffset now)
    {
        job.State = LiveTrackingTransferState.Failed;
        job.UpdatedAt = now;
        job.LeaseExpiresAt = null;
        job.Message = message;
    }

    private sealed record ClientState(
        string ClientId,
        string ClientName,
        IReadOnlyList<LiveTrackingDeviceHeartbeat> Devices,
        DateTimeOffset LastSeenAt);

    private sealed class TransferJob(
        Guid jobId,
        string clientId,
        string deviceId,
        string fileName,
        byte[] content,
        string sha256,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        LiveTrackingTransferState state,
        string message,
        int attempts,
        DateTimeOffset? leaseExpiresAt)
    {
        public Guid JobId { get; } = jobId;
        public string ClientId { get; } = clientId;
        public string DeviceId { get; } = deviceId;
        public string FileName { get; } = fileName;
        public byte[] Content { get; } = content;
        public string Sha256 { get; } = sha256;
        public DateTimeOffset CreatedAt { get; } = createdAt;
        public DateTimeOffset UpdatedAt { get; set; } = updatedAt;
        public LiveTrackingTransferState State { get; set; } = state;
        public string Message { get; set; } = message;
        public int Attempts { get; set; } = attempts;
        public DateTimeOffset? LeaseExpiresAt { get; set; } = leaseExpiresAt;
    }
}
