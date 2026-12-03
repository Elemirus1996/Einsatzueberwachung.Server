using Einsatzueberwachung.Domain.Interfaces;
using Einsatzueberwachung.Domain.Models;
using Einsatzueberwachung.Server.Components.Pages;

namespace Einsatzueberwachung.Tests;

public sealed class StammdatenRenderTests
{
    [Fact]
    public void OpenActiveTabCreateModal_OpensMatchingModalAndUpdatesCreateLabelPerTab()
    {
        var page = new Stammdaten();

        Assert.Equal("Personal anlegen", page.GetCreateButtonLabel());
        page.OpenActiveTabCreateModal();
        Assert.True(page._showPersonalModal);

        page.SetActiveTab("dogs");
        Assert.Equal("Hund anlegen", page.GetCreateButtonLabel());
        page.OpenActiveTabCreateModal();
        Assert.True(page._showDogModal);

        page.SetActiveTab("drones");
        Assert.Equal("Drohne anlegen", page.GetCreateButtonLabel());
        page.OpenActiveTabCreateModal();
        Assert.True(page._showDroneModal);

        page.SetActiveTab("checklists");
        Assert.Equal("Checkliste anlegen", page.GetCreateButtonLabel());
        page.OpenActiveTabCreateModal();
        Assert.True(page._showChecklistTemplateModal);
    }

    [Fact]
    public async Task SavePersonalAsync_WhenNameMissing_KeepsModalOpenAndSetsModalError()
    {
        var (page, _, _, _) = await CreateLoadedPageAsync();
        page.OpenActiveTabCreateModal();
        page._personalDraft.Vorname = "Anna";
        page._personalDraft.Nachname = "   ";

        await page.SavePersonalAsync();

        Assert.True(page._showPersonalModal);
        Assert.Equal("Vorname und Nachname sind erforderlich.", page._modalError);
        Assert.Equal(string.Empty, page._status);
    }

    [Fact]
    public async Task EditDogAndDrone_OpenUnifiedModalAndPreserveAllFieldsOnSave()
    {
        var (page, _, dogs, drones) = await CreateLoadedPageAsync(
            dogs:
            [
                new DogEntry
                {
                    Id = "dog-1",
                    Name = "Rex",
                    Rasse = "Malinois",
                    Notizen = "Geprüft",
                    IsActive = false
                }
            ],
            drones:
            [
                new DroneEntry
                {
                    Id = "drone-1",
                    Name = "Falke 1",
                    Hersteller = "DJI",
                    Modell = "M30T",
                    Seriennummer = "SN-99",
                    Notizen = "Wärmebild",
                    IsActive = false
                }
            ]);

        page.EditDog("dog-1");
        Assert.True(page._showDogModal);
        Assert.Equal("Geprüft", page._dogDraft.Notizen);
        Assert.False(page._dogDraft.IsActive);

        page._dogDraft.Notizen = "Neu geprüft";
        await page.SaveDogAsync();

        Assert.False(page._showDogModal);
        Assert.Equal("Neu geprüft", Assert.Single(dogs).Notizen);
        Assert.False(Assert.Single(dogs).IsActive);

        page.EditDrone("drone-1");
        Assert.True(page._showDroneModal);
        Assert.Equal("SN-99", page._droneDraft.Seriennummer);
        Assert.Equal("Wärmebild", page._droneDraft.Notizen);
        Assert.False(page._droneDraft.IsActive);

        page._droneDraft.Seriennummer = "SN-100";
        await page.SaveDroneAsync();

        Assert.False(page._showDroneModal);
        Assert.Equal("SN-100", Assert.Single(drones).Seriennummer);
        Assert.Equal("Wärmebild", Assert.Single(drones).Notizen);
        Assert.False(Assert.Single(drones).IsActive);
    }

    private static async Task<(Stammdaten Page, List<PersonalEntry> Personal, List<DogEntry> Dogs, List<DroneEntry> Drones)> CreateLoadedPageAsync(
        List<PersonalEntry>? personal = null,
        List<DogEntry>? dogs = null,
        List<DroneEntry>? drones = null)
    {
        personal ??= [];
        dogs ??= [];
        drones ??= [];
        var checklists = new List<ChecklistTemplate>();

        var recorder = EinsatzAbschlussTests.Recorder<IMasterDataService>.Create((method, args) =>
        {
            switch (method.Name)
            {
                case nameof(IMasterDataService.GetPersonalListAsync):
                    return Task.FromResult(personal.ToList());
                case nameof(IMasterDataService.GetDogListAsync):
                    return Task.FromResult(dogs.ToList());
                case nameof(IMasterDataService.GetDroneListAsync):
                    return Task.FromResult(drones.ToList());
                case nameof(IMasterDataService.GetChecklistTemplatesAsync):
                    return Task.FromResult(checklists.ToList());
                case nameof(IMasterDataService.UpdateDogAsync):
                    var updatedDog = (DogEntry)args![0]!;
                    dogs[dogs.FindIndex(d => d.Id == updatedDog.Id)] = updatedDog;
                    return Task.CompletedTask;
                case nameof(IMasterDataService.UpdateDroneAsync):
                    var updatedDrone = (DroneEntry)args![0]!;
                    drones[drones.FindIndex(d => d.Id == updatedDrone.Id)] = updatedDrone;
                    return Task.CompletedTask;
                default:
                    throw new NotSupportedException(method.Name);
            }
        });

        var page = new Stammdaten { MasterDataServiceInternal = recorder.Proxy };
        await page.RefreshAsync();
        return (page, personal, dogs, drones);
    }
}
