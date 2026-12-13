using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Einsatzueberwachung.LiveTracking.Models;
using Einsatzueberwachung.LiveTracking.Services;
using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Einsatzueberwachung.LiveTracking
{
    public partial class MainViewModel : ObservableObject, IAsyncDisposable
    {
        private readonly GpsUsbService _gpsService;
        private readonly ServerApiClient _serverApiClient;
        private readonly GpsSimulationService _simulationService;
        private readonly Dictionary<int, DogTrackInfo> _dogTrackMap = new();
        private readonly Timer _gpsCheckTimer;
        private readonly object _connectLock = new();
        private readonly object _inventorySync = new();
        private Task? _connectTask;
        private Task? _transferPollingTask;
        private CancellationTokenSource? _transferPollingCts;
        private GarminDetectedDevice[] _currentGarminDevices = Array.Empty<GarminDetectedDevice>();
        private bool _gpsSearchUnavailableLogged;
        private bool _isDisposed;

        [ObservableProperty]
        private string _statusMessage = "Bereit. Warte auf GPS-Gerät...";

        [ObservableProperty]
        private bool _isGpsConnected;

        [ObservableProperty]
        private GarminDetectedDevice? _activeTrackingDevice;

        [ObservableProperty]
        private bool _isServerConnected;

        [ObservableProperty]
        private string _serverUrl = string.Empty;

        [ObservableProperty]
        private PvtDataD800? _currentPvtData;

        [ObservableProperty]
        private string _currentUtmString = "N/A";

        [ObservableProperty]
        private string _mainDeviceCoords = "--";

        [ObservableProperty]
        private string _mainDeviceDecimalLonLat = "--";

        [ObservableProperty]
        private int _totalLocationsSent;

        [ObservableProperty]
        private int _totalLocationsFailed;

        [ObservableProperty]
        private bool _isSimulationActive;

        /// <summary>Positionen, die wegen Netzausfall noch auf das Senden warten.</summary>
        [ObservableProperty]
        private int _pendingLocations;

        public string ServerConnectButtonText => IsServerConnected ? "Trennen" : "Verbinden";
        public string SimulationButtonText => IsSimulationActive ? "Simulation stoppen" : "Simulation starten";

        public ObservableCollection<DogTrackInfo> DogTracks { get; } = new();
        public ObservableCollection<GarminDetectedDevice> OtherGarminDevices { get; } = new();
        public ObservableCollection<string> LogMessages { get; } = new();

        public MainViewModel()
        {
            _serverApiClient = new ServerApiClient();
            _serverApiClient.StatusChanged += msg => AddLog(msg);
            _serverApiClient.LocationDelivered += OnLocationDelivered;
            _serverApiClient.LocationDropped += _ => Application.Current?.Dispatcher.Invoke(() => TotalLocationsFailed++);
            _serverApiClient.PendingCountChanged += count => Application.Current?.Dispatcher.Invoke(() => PendingLocations = count);

            _gpsService = new GpsUsbService();
            _gpsService.StatusMessageChanged += OnGpsStatusChanged;
            _gpsService.IsConnectedChanged += OnGpsConnectionChanged;
            _gpsService.DeviceInventoryChanged += OnGarminDeviceInventoryChanged;
            _gpsService.MainDevicePvtUpdated += OnMainDevicePvtUpdated;
            _gpsService.DogDataUpdated += OnDogDataUpdated;

            _simulationService = new GpsSimulationService();
            _simulationService.StatusMessageChanged += OnGpsStatusChanged;
            _simulationService.IsConnectedChanged += OnGpsConnectionChanged;
            _simulationService.MainDevicePvtUpdated += OnMainDevicePvtUpdated;
            _simulationService.DogDataUpdated += OnDogDataUpdated;

            // Start checking for the GPS device immediately, then every 5 seconds.
            _gpsCheckTimer = new Timer(OnGpsCheckTimerTick, null, TimeSpan.Zero, TimeSpan.FromSeconds(5));
        }

        private void OnGpsCheckTimerTick(object? state)
        {
            _gpsService.RefreshDeviceInventory();

            lock (_connectLock)
            {
                // Skip if a previous attempt is still in flight.
                if (_connectTask != null && !_connectTask.IsCompleted)
                    return;

                if (!IsGpsConnected && !_gpsService.IsProcessing)
                {
                    if (!_gpsSearchUnavailableLogged)
                    {
                        AddLog("GPS-Gerät nicht verbunden. Suche läuft im Hintergrund.");
                        _gpsSearchUnavailableLogged = true;
                    }

                    _connectTask = TryStartGpsAsync();
                }
            }
        }

        private async Task TryStartGpsAsync()
        {
            try
            {
                await _gpsService.StartAsync();
            }
            catch (Exception ex)
            {
                AddLog($"Unerwarteter GPS-Fehler: {ex.Message}");
            }
        }

        [RelayCommand]
        private async Task ConnectServerAsync()
        {
            if (IsServerConnected)
            {
                await StopTransferPollingAsync();
                _serverApiClient.Disconnect();
                IsServerConnected = false;
                AddLog("Server-Verbindung getrennt.");
                StatusMessage = "Server getrennt.";
                return;
            }

            await StopTransferPollingAsync();
            if (string.IsNullOrWhiteSpace(ServerUrl))
            {
                StatusMessage = "Bitte den Verbindungscode aus den Einstellungen der Einsatzüberwachung einfügen.";
                return;
            }

            if (!_serverApiClient.Configure(ServerUrl))
            {
                StatusMessage = "Verbindungscode ungültig.";
                return;
            }
            AddLog($"Teste Verbindung zu {_serverApiClient.ServerUrl}...");

            var result = await _serverApiClient.TestConnectionAsync();
            IsServerConnected = result == ConnectionTestResult.Ok;

            StatusMessage = result switch
            {
                ConnectionTestResult.Ok => "Server verbunden.",
                ConnectionTestResult.Unauthorized => "API-Schlüssel ungültig – neuen Verbindungscode aus den Einstellungen verwenden.",
                ConnectionTestResult.CertificateRejected => "Zertifikat abgelehnt – bitte den Verbindungscode statt nur der Adresse verwenden.",
                ConnectionTestResult.ServerError => "Server antwortet mit einem Fehler.",
                _ => "Server nicht erreichbar – ist der Rechner im VPN?",
            };
            AddLog(StatusMessage);

            if (IsServerConnected)
            {
                // Code (mit Schlüssel) merken, damit nach einem Neustart der App direkt weitergesendet wird
                Properties.Settings.Default.ServerUrl = ServerUrl;
                Properties.Settings.Default.Save();
                await _serverApiClient.FlushAsync();
                StartTransferPolling();
            }
        }

        [RelayCommand]
        private void OpenGarminDeviceInExplorer(GarminDetectedDevice? device)
        {
            string? path = device?.ExplorerPath;
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            {
                const string message = "Das Laufwerk des Garmin-Geräts ist nicht verfügbar.";
                StatusMessage = message;
                AddLog(message);
                return;
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = "explorer.exe",
                UseShellExecute = true
            };
            startInfo.ArgumentList.Add(path);

            try
            {
                using Process? explorer = Process.Start(startInfo);
                if (explorer == null)
                {
                    const string message = "Der Datei-Explorer konnte nicht gestartet werden.";
                    StatusMessage = message;
                    AddLog(message);
                }
            }
            catch (Win32Exception ex)
            {
                string message = $"Der Datei-Explorer konnte nicht gestartet werden: {ex.Message}";
                StatusMessage = message;
                AddLog(message);
            }
            catch (InvalidOperationException ex)
            {
                string message = $"Der Datei-Explorer konnte nicht gestartet werden: {ex.Message}";
                StatusMessage = message;
                AddLog(message);
            }
        }

        partial void OnIsServerConnectedChanged(bool value)
        {
            OnPropertyChanged(nameof(ServerConnectButtonText));
        }

        partial void OnIsSimulationActiveChanged(bool value)
        {
            OnPropertyChanged(nameof(SimulationButtonText));
        }

        [RelayCommand]
        private void ToggleSimulation()
        {
            if (IsSimulationActive)
            {
                // Stop simulation, re-enable real device auto-connect
                _simulationService.Stop();
                IsSimulationActive = false;
                _gpsCheckTimer.Change(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
                AddLog("Simulation beendet. Automatische Gerätesuche wieder aktiv.");
            }
            else
            {
                // Stop real device attempts, start simulation
                _gpsCheckTimer.Change(Timeout.Infinite, Timeout.Infinite);
                _gpsService.Stop();
                _simulationService.Start();
                IsSimulationActive = true;
                AddLog("Simulationsmodus aktiviert.");
            }
        }

        public void LoadSettings()
        {
            ServerUrl = Properties.Settings.Default.ServerUrl ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(ServerUrl))
            {
                _serverApiClient.Configure(ServerUrl);
            }
        }

        private void OnGpsStatusChanged(string message)
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                StatusMessage = message;
            });
        }

        private void OnGpsConnectionChanged(bool connected)
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                IsGpsConnected = connected;
                _gpsSearchUnavailableLogged = !connected;
                AddLog(connected ? "GPS-Gerät verbunden." : "GPS-Gerät getrennt.");
            });
        }

        private void OnGarminDeviceInventoryChanged(IReadOnlyList<GarminDetectedDevice> devices)
        {
            lock (_inventorySync)
                _currentGarminDevices = devices.ToArray();

            void UpdateInventory()
            {
                ActiveTrackingDevice = devices.FirstOrDefault(device => device.IsActive);
                OtherGarminDevices.Clear();
                foreach (GarminDetectedDevice device in devices.Where(device => !device.IsActive))
                    OtherGarminDevices.Add(device);
            }

            if (Application.Current?.Dispatcher.CheckAccess() == true)
                UpdateInventory();
            else
                Application.Current?.Dispatcher.Invoke(UpdateInventory);
        }

        private void StartTransferPolling()
        {
            var cancellation = new CancellationTokenSource();
            _transferPollingCts = cancellation;
            _transferPollingTask = RunTransferPollingAsync(cancellation.Token);
        }

        private async Task StopTransferPollingAsync()
        {
            CancellationTokenSource? cancellation = _transferPollingCts;
            if (cancellation is null)
                return;

            cancellation.Cancel();
            try
            {
                if (_transferPollingTask is not null)
                    await _transferPollingTask;
            }
            finally
            {
                cancellation.Dispose();
                _transferPollingCts = null;
                _transferPollingTask = null;
            }
        }

        private async Task RunTransferPollingAsync(CancellationToken cancellationToken)
        {
            try
            {
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        await _serverApiClient.ReportDeviceInventoryAsync(GetCurrentDeviceInventory(), cancellationToken);
                        GpxTransferJob? job = await _serverApiClient.TryGetNextTransferAsync(cancellationToken);
                        if (job is not null)
                            await ProcessTransferJobAsync(job, cancellationToken);
                    }
                    catch (HttpRequestException ex)
                    {
                        AddLog($"GPX-Transfer: {ex.Message}");
                    }
                    catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        AddLog("GPX-Transfer: Zeitüberschreitung bei der Serveranfrage.");
                    }

                    await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
        }

        private async Task ProcessTransferJobAsync(GpxTransferJob job, CancellationToken cancellationToken)
        {
            GarminDetectedDevice? device = GetCurrentDeviceInventory()
                .FirstOrDefault(candidate => candidate.DeviceKey == job.DeviceId);
            if (device is null)
            {
                await _serverApiClient.CompleteTransferAsync(
                    job.JobId, false, "Das Garmin-Gerät ist nicht mehr verfügbar.", cancellationToken);
                AddLog($"GPX-Transfer {job.FileName} fehlgeschlagen: Garmin-Gerät nicht mehr verfügbar.");
                return;
            }

            byte[] content = await _serverApiClient.DownloadTransferPayloadAsync(job.JobId, cancellationToken);
            string sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(content));
            if (content.LongLength != job.Length ||
                !string.Equals(sha256, job.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                await _serverApiClient.CompleteTransferAsync(
                    job.JobId, false, "Die GPX-Datei konnte nicht verifiziert werden.", cancellationToken);
                AddLog($"GPX-Transfer {job.FileName} fehlgeschlagen: Prüfsumme stimmt nicht.");
                return;
            }

            try
            {
                string writtenFileName = GarminGpxFileWriter.Write(device, job.FileName, content);
                await _serverApiClient.CompleteTransferAsync(
                    job.JobId, true, $"Übertragung abgeschlossen: {writtenFileName}", cancellationToken);
                AddLog($"GPX-Datei auf {device.DisplayName} gespeichert: {writtenFileName}");
            }
            catch (IOException ex)
            {
                await ReportTransferWriteFailureAsync(job, ex, cancellationToken);
            }
            catch (UnauthorizedAccessException ex)
            {
                await ReportTransferWriteFailureAsync(job, ex, cancellationToken);
            }
            catch (ArgumentException ex)
            {
                await ReportTransferWriteFailureAsync(job, ex, cancellationToken);
            }
            catch (InvalidOperationException ex)
            {
                await ReportTransferWriteFailureAsync(job, ex, cancellationToken);
            }
        }

        private async Task ReportTransferWriteFailureAsync(
            GpxTransferJob job,
            Exception exception,
            CancellationToken cancellationToken)
        {
            AddLog($"GPX-Transfer {job.FileName} fehlgeschlagen: {exception.Message}");
            await _serverApiClient.CompleteTransferAsync(
                job.JobId,
                false,
                "GPX-Datei konnte nicht auf das Garmin-Gerät geschrieben werden.",
                cancellationToken);
        }

        private IReadOnlyList<GarminDetectedDevice> GetCurrentDeviceInventory()
        {
            lock (_inventorySync)
                return _currentGarminDevices.ToArray();
        }

        private void OnMainDevicePvtUpdated(PvtDataD800 pvtData)
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                CurrentPvtData = pvtData;

                if (pvtData.FixType >= 2 && pvtData.LatitudeDegrees >= -80 && pvtData.LatitudeDegrees <= 84)
                {
                    MainDeviceCoords = $"{pvtData.LatitudeDegrees:F5}°N, {pvtData.LongitudeDegrees:F5}°E";
                    MainDeviceDecimalLonLat = $"{pvtData.LatitudeDegrees:F6}, {pvtData.LongitudeDegrees:F6}";
                    try
                    {
                        CurrentUtmString = CoordinateTranformer.ToUtm(pvtData.LongitudeDegrees, pvtData.LatitudeDegrees).ToString();
                    }
                    catch
                    {
                        CurrentUtmString = "UTM Fehler";
                    }
                }
                else
                {
                    MainDeviceCoords = "Kein GPS-Empfang";
                    MainDeviceDecimalLonLat = "--";
                    CurrentUtmString = "Kein GPS-Empfang";
                }
            });
        }

        private async void OnDogDataUpdated(DogCollarData dogData)
        {
            DogTrackInfo? trackInfo = null;

            Application.Current.Dispatcher.Invoke(() =>
            {
                if (string.IsNullOrEmpty(dogData.DogName)) return;

                if (!_dogTrackMap.TryGetValue(dogData.ID, out trackInfo))
                {
                    trackInfo = new DogTrackInfo();
                    _dogTrackMap[dogData.ID] = trackInfo;
                    DogTracks.Add(trackInfo);
                    AddLog($"Neuer Hund erkannt: {dogData.DogName} (ID: {dogData.ID})");
                }

                trackInfo.UpdateFromCollarData(dogData);
            });

            if (trackInfo != null && IsServerConnected)
            {
                // Über den Puffer: bei Netzausfall wird später mit Originalzeit nachgesendet
                _serverApiClient.EnqueueCollarLocation(
                    dogData.ID.ToString(),
                    dogData.DogName,
                    dogData.LatitudeDegrees,
                    dogData.LongitudeDegrees,
                    dogData.BatteryLevel);
            }
            await Task.CompletedTask;
        }

        private void OnLocationDelivered(string collarId)
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                TotalLocationsSent++;
                if (int.TryParse(collarId, out var id) && _dogTrackMap.TryGetValue(id, out var trackInfo))
                {
                    trackInfo.LastSendSuccess = true;
                    trackInfo.TotalPointsSent++;
                }
            });
        }

        private void AddLog(string message)
        {
            var entry = $"[{DateTime.Now:HH:mm:ss}] {message}";
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher is null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
                return;

            void AppendEntry()
            {
                LogMessages.Insert(0, entry);
                if (LogMessages.Count > 200)
                    LogMessages.RemoveAt(LogMessages.Count - 1);
            }

            if (dispatcher.CheckAccess())
            {
                AppendEntry();
            }
            else
            {
                try
                {
                    dispatcher.BeginInvoke(new Action(AppendEntry));
                }
                catch (InvalidOperationException) when (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
                {
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_isDisposed)
                return;

            _isDisposed = true;
            await _gpsCheckTimer.DisposeAsync();
            _transferPollingCts?.Cancel();
            _serverApiClient.Disconnect();

            try
            {
                await StopTransferPollingAsync();
            }
            finally
            {
                _gpsService.Stop();
                if (_connectTask is not null)
                    await _connectTask;

                _simulationService.Dispose();
                _gpsService.Dispose();
                _serverApiClient.Dispose();
            }
        }
    }
}

