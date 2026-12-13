using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;

namespace Einsatzueberwachung.LiveTracking
{
        public class GpsUsbService : IDisposable
        {
            private readonly GpsUsbDevice _gpsDevice;
            private readonly object _lock = new();
            private readonly object _inventoryLock = new();
            private IReadOnlyList<GarminDetectedDevice> _lastDeviceInventory = Array.Empty<GarminDetectedDevice>();
            private CancellationTokenSource? _cts;
            private bool _isProcessing;

            public bool IsProcessing
            {
                get { lock (_lock) { return _isProcessing; } }
            }

            public event Action<PvtDataD800>? MainDevicePvtUpdated;
            public event Action<DogCollarData>? DogDataUpdated;
            // public event Action<List<TrackedEntityData>>? MultiPersonDataUpdated; // If using packet 0x72
            public event Action<string>? StatusMessageChanged;
            public event Action<bool>? IsConnectedChanged;
            public event Action<IReadOnlyList<GarminDetectedDevice>>? DeviceInventoryChanged;

            public GpsUsbService()
            {
                // GpsPacketProcessor is not strictly needed if GpsUsbDevice now dispatches typed data
                _gpsDevice = new GpsUsbDevice(null); // Pass null or a simplified processor

                // Configure GpsUsbDevice to call our handlers
                _gpsDevice.SetPvtDataHandler(pvtData =>
                    Application.Current.Dispatcher.Invoke(() => MainDevicePvtUpdated?.Invoke(pvtData)));

                _gpsDevice.SetDogCollarDataHandler(dogData =>
                    Application.Current.Dispatcher.Invoke(() => DogDataUpdated?.Invoke(dogData)));

                // If you had a multi-person handler for packet 0x72
                // _gpsDevice.SetMultiPersonDataHandler(entities =>
                //    Application.Current.Dispatcher.Invoke(() => MultiPersonDataUpdated?.Invoke(entities)));

                _gpsDevice.SetStatusMessageHandler(message =>
                    Application.Current.Dispatcher.Invoke(() => StatusMessageChanged?.Invoke(message)));

                _gpsDevice.SetUsbProtocolLayerDataHandler(usbHeader =>
                {
                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        if (usbHeader.PacketType != 0)
                            return;

                        switch (usbHeader.ApplicationPacketID)
                        {
                            case NativeMethods.PID_SESSION_STARTED:
                                StatusMessageChanged?.Invoke("Garmin-Sitzung gestartet. Geräteidentität wird abgefragt und PVT gestartet...");
                                _gpsDevice.RequestProductData();
                                _gpsDevice.SendStartPvtDataCommand();
                                StatusMessageChanged?.Invoke(_gpsDevice.GetDeviceSummary());
                                break;
                            case NativeMethods.PID_PRODUCT_DATA:
                                StatusMessageChanged?.Invoke(_gpsDevice.GetDeviceSummary());
                                break;
                        }
                    });
                });
            }

            public void RefreshDeviceInventory()
            {
                IReadOnlyList<GarminDetectedDevice> devices;
                bool changed;
                try
                {
                    string? activeInstanceId = IsProcessing ? _gpsDevice.ConnectedDeviceInstanceId : null;
                    devices = GarminDeviceDiscovery.Discover(
                        activeInstanceId,
                        activeInstanceId == null ? null : _gpsDevice.ConnectedDeviceName,
                        activeInstanceId == null ? null : _gpsDevice.ConnectedDeviceHardwareId);
                }
                catch (Win32Exception ex)
                {
                    StatusMessageChanged?.Invoke($"Garmin-Geräte konnten nicht erkannt werden (Win32 {ex.NativeErrorCode}).");
                    return;
                }

                lock (_inventoryLock)
                {
                    changed = !_lastDeviceInventory.SequenceEqual(devices);
                    if (changed)
                        _lastDeviceInventory = devices;
                }

                if (changed)
                    DeviceInventoryChanged?.Invoke(devices);
            }

            public async Task StartAsync()
            {
                CancellationToken token;
                lock (_lock)
                {
                    if (_isProcessing) return;
                    _isProcessing = true;

                    // Dispose the previous token source and create a new one atomically.
                    _cts?.Dispose();
                    _cts = new CancellationTokenSource();
                    token = _cts.Token;
                }

                bool wasConnected = false;
                try
                {
                    StatusMessageChanged?.Invoke("Verbinde mit GPS-Gerät...");

                    bool connected = await Task.Run(() => _gpsDevice.Connect(), token);

                    if (connected)
                    {
                        RefreshDeviceInventory();
                        Application.Current.Dispatcher.Invoke(() => IsConnectedChanged?.Invoke(true));
                        StatusMessageChanged?.Invoke("GPS-Gerät verbunden.");
                        wasConnected = true;
                        await Task.Run(() => _gpsDevice.StartListening(), token);
                    }
                    else
                    {
                        StatusMessageChanged?.Invoke("Konnte GPS-Gerät nicht verbinden.");
                    }
                }
                catch (OperationCanceledException)
                {
                    StatusMessageChanged?.Invoke("GPS connection cancelled.");
                }
                catch (Exception ex)
                {
                    StatusMessageChanged?.Invoke($"GPS error: {ex.Message}");
                }
                finally
                {
                    // Always notify disconnection if we were connected, and always release the
                    // processing flag so the timer can trigger a new attempt.
                    if (wasConnected)
                    {
                        Application.Current.Dispatcher.Invoke(() => IsConnectedChanged?.Invoke(false));
                        StatusMessageChanged?.Invoke("USB listening stopped.");
                    }
                    lock (_lock) { _isProcessing = false; }
                    RefreshDeviceInventory();
                }
            }

            public void Stop()
            {
                CancellationTokenSource? cts;
                lock (_lock)
                {
                    cts = _cts;
                }
                // Cancel the token so the Task.Run inside StartAsync finishes.
                // StartAsync's finally block will reset _isProcessing and fire IsConnectedChanged(false).
                // The CTS may have been disposed by a concurrent StartAsync initialisation;
                // in that case the old token is irrelevant (a new one has replaced it).
                try { cts?.Cancel(); }
                catch (ObjectDisposedException) { }
                _gpsDevice.StopListening();
            }

            public void Dispose()
            {
                Stop();
                _gpsDevice?.Dispose();
                _cts?.Dispose();
            }
        }
    }
