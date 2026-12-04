using Einsatzueberwachung.Domain.Models;

namespace Einsatzueberwachung.Server.Components.Pages;

public partial class Stammdaten
{
    internal async Task SaveDroneAsync()
    {
        if (string.IsNullOrWhiteSpace(_droneDraft.Name) || string.IsNullOrWhiteSpace(_droneDraft.Modell))
        {
            _modalError = "Drohnenname und Modell sind erforderlich.";
            return;
        }

        if (_editingDroneId is null)
        {
            await MasterDataService.AddDroneAsync(CloneDrone(_droneDraft));
            _status = "Drohne angelegt.";
        }
        else
        {
            await MasterDataService.UpdateDroneAsync(CloneDrone(_droneDraft));
            _status = "Drohne gespeichert.";
        }

        CloseDroneModal();
        await RefreshAsync();
    }

    internal void EditDrone(string id)
    {
        var drone = _drones.First(entry => entry.Id == id);
        _editingDroneId = id;
        _droneDraft = CloneDrone(drone);
        _modalError = string.Empty;
        _showDroneModal = true;
    }

    private async Task DeleteDroneAsync(string id)
    {
        await MasterDataService.DeleteDroneAsync(id);
        if (_editingDroneId == id)
        {
            CloseDroneModal();
        }

        _status = "Drohne gelöscht.";
        await RefreshAsync();
    }

    private void ResetDroneForm()
    {
        _editingDroneId = null;
        _droneDraft = new DroneEntry();
        _modalError = string.Empty;
    }

    private void OpenCreateDroneModal()
    {
        ResetDroneForm();
        _showDroneModal = true;
    }

    private void CloseDroneModal()
    {
        _showDroneModal = false;
        ResetDroneForm();
    }

    private static DroneEntry CloneDrone(DroneEntry source)
    {
        return new DroneEntry
        {
            Id = source.Id,
            Name = source.Name,
            Modell = source.Modell,
            Hersteller = source.Hersteller,
            Seriennummer = source.Seriennummer,
            DrohnenpilotId = source.DrohnenpilotId,
            Notizen = source.Notizen,
            LivestreamUrl = source.LivestreamUrl,
            IsActive = source.IsActive
        };
    }
}
