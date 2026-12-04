using Einsatzueberwachung.Domain.Models;
using Einsatzueberwachung.Domain.Models.Enums;

namespace Einsatzueberwachung.Server.Components.Pages;

public partial class Stammdaten
{
    internal async Task SavePersonalAsync()
    {
        if (string.IsNullOrWhiteSpace(_personalDraft.Vorname) || string.IsNullOrWhiteSpace(_personalDraft.Nachname))
        {
            _modalError = "Vorname und Nachname sind erforderlich.";
            return;
        }

        if (_editingPersonalId is null)
        {
            await MasterDataService.AddPersonalAsync(ClonePersonal(_personalDraft));
            _status = "Personal angelegt.";
        }
        else
        {
            await MasterDataService.UpdatePersonalAsync(ClonePersonal(_personalDraft));
            _status = "Personal gespeichert.";
        }

        ClosePersonalModal();
        await RefreshAsync();
    }

    internal void EditPersonal(string id)
    {
        var person = _personal.First(entry => entry.Id == id);
        _editingPersonalId = id;
        _personalDraft = ClonePersonal(person);
        _modalError = string.Empty;
        _showPersonalModal = true;
    }

    private async Task DeletePersonalAsync(string id)
    {
        await MasterDataService.DeletePersonalAsync(id);
        if (_editingPersonalId == id)
        {
            ClosePersonalModal();
        }

        _status = "Personal gelöscht.";
        await RefreshAsync();
    }

    private void ResetPersonalForm()
    {
        _editingPersonalId = null;
        _personalDraft = new PersonalEntry();
        _modalError = string.Empty;
    }

    private void TogglePersonalSkill(PersonalSkills skill, bool enabled)
    {
        _personalDraft.Skills = enabled
            ? _personalDraft.Skills | skill
            : _personalDraft.Skills & ~skill;
    }

    private void OpenCreatePersonalModal()
    {
        ResetPersonalForm();
        _showPersonalModal = true;
    }

    private void ClosePersonalModal()
    {
        _showPersonalModal = false;
        ResetPersonalForm();
    }

    private static PersonalEntry ClonePersonal(PersonalEntry source)
    {
        return new PersonalEntry
        {
            Id = source.Id,
            Vorname = source.Vorname,
            Nachname = source.Nachname,
            Organisation = source.Organisation,
            Skills = source.Skills,
            Notizen = source.Notizen,
            IsActive = source.IsActive,
            DiveraUserId = source.DiveraUserId
        };
    }
}
