using Einsatzueberwachung.Domain.Models;
using Einsatzueberwachung.Domain.Models.Enums;

namespace Einsatzueberwachung.Server.Components.Pages;

public partial class Stammdaten
{
    internal async Task SaveDogAsync()
    {
        if (string.IsNullOrWhiteSpace(_dogDraft.Name) || string.IsNullOrWhiteSpace(_dogDraft.Rasse))
        {
            _modalError = "Hundename und Rasse sind erforderlich.";
            return;
        }

        if (_editingDogId is null)
        {
            await MasterDataService.AddDogAsync(CloneDog(_dogDraft));
            _status = "Hund angelegt.";
        }
        else
        {
            await MasterDataService.UpdateDogAsync(CloneDog(_dogDraft));
            _status = "Hund gespeichert.";
        }

        CloseDogModal();
        await RefreshAsync();
    }

    internal void EditDog(string id)
    {
        var dog = _dogs.First(entry => entry.Id == id);
        _editingDogId = id;
        _dogDraft = CloneDog(dog);
        _modalError = string.Empty;
        _showDogModal = true;
    }

    private async Task DeleteDogAsync(string id)
    {
        await MasterDataService.DeleteDogAsync(id);
        if (_editingDogId == id)
        {
            CloseDogModal();
        }

        _status = "Hund gelöscht.";
        await RefreshAsync();
    }

    private void ResetDogForm()
    {
        _editingDogId = null;
        _dogDraft = new DogEntry();
        _modalError = string.Empty;
    }

    private void ToggleDogSpecialization(DogSpecialization specialization, bool enabled)
    {
        _dogDraft.Specializations = enabled
            ? _dogDraft.Specializations | specialization
            : _dogDraft.Specializations & ~specialization;
    }

    private void OpenCreateDogModal()
    {
        ResetDogForm();
        _showDogModal = true;
    }

    private void CloseDogModal()
    {
        _showDogModal = false;
        ResetDogForm();
    }

    private void ToggleHundefuehrer(string personalId, bool enabled)
    {
        if (enabled)
        {
            if (!_dogDraft.HundefuehrerIds.Contains(personalId))
                _dogDraft.HundefuehrerIds.Add(personalId);
        }
        else
        {
            _dogDraft.HundefuehrerIds.Remove(personalId);
        }
    }

    private static DogEntry CloneDog(DogEntry source)
    {
        return new DogEntry
        {
            Id = source.Id,
            Name = source.Name,
            Rasse = source.Rasse,
            Organisation = source.Organisation,
            Alter = source.Alter,
            Specializations = source.Specializations,
            HundefuehrerIds = new List<string>(source.HundefuehrerIds),
            Notizen = source.Notizen,
            IsActive = source.IsActive
        };
    }
}
