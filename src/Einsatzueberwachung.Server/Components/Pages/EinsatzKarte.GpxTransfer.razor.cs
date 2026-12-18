using Einsatzueberwachung.Domain.Interfaces;
using Einsatzueberwachung.Domain.Models;
using Einsatzueberwachung.Domain.Models.Enums;
using Einsatzueberwachung.Domain.Services;
using Einsatzueberwachung.Server.Components.Pages.KarteComponents;
using Einsatzueberwachung.Server.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Einsatzueberwachung.Server.Components.Pages;

public partial class EinsatzKarte
{
    private void OnTransferServiceChanged()
    {
        if (_isDisposed)
            return;

        _ = InvokeAsync(() =>
        {
            if (_isDisposed)
                return;

            LiveTrackingTransferJobStatus? previousStatus = _transferStatus;
            RefreshTransferState();
            if (_transferStatus is { } currentStatus &&
                (previousStatus?.State != currentStatus.State || previousStatus?.Message != currentStatus.Message) &&
                currentStatus.State is LiveTrackingTransferState.InProgress or
                    LiveTrackingTransferState.Completed or LiveTrackingTransferState.Failed)
            {
                SetSearchMessage($"{currentStatus.DeviceName}: {currentStatus.Message}");
            }
            StateHasChanged();
        });
    }

    private void RefreshTransferState()
    {
        _onlineTransferDevices = LiveTrackingTransferService.GetOnlineDevices();
        _transferStatus = _lastTransferJobId is { } jobId
            ? LiveTrackingTransferService.GetStatus(jobId)
            : null;
    }

    private Task QueueGpxTransferAsync(GpxTransferPayload payload)
    {
        LiveTrackingTransferDevice? device = _onlineTransferDevices.FirstOrDefault(candidate =>
            candidate.SelectionId == payload.SelectionId && candidate.CanWriteGpx);
        if (device is null)
        {
            SetSearchMessage("Das ausgewählte Garmin-Gerät ist nicht mehr online. Bitte erneut öffnen und ein verfügbares Gerät wählen.");
            return Task.CompletedTask;
        }

        try
        {
            _lastTransferJobId = LiveTrackingTransferService.QueueGpxTransfer(
                device.ClientId,
                device.DeviceId,
                payload.FileName,
                payload.Content);
            _transferStatus = LiveTrackingTransferService.GetStatus(_lastTransferJobId.Value);
            SetSearchMessage($"{device.DisplayName}: GPX-Transfer wartet auf die LiveTracking-App.");
        }
        catch (InvalidOperationException ex)
        {
            SetSearchMessage(ex.Message);
        }
        catch (ArgumentException ex)
        {
            SetSearchMessage($"GPX-Transfer konnte nicht vorbereitet werden: {ex.Message}");
        }

        return Task.CompletedTask;
    }


}
