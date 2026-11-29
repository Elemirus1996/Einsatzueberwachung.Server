using Einsatzueberwachung.Domain.Interfaces;
using Einsatzueberwachung.Domain.Models;
using Einsatzueberwachung.Domain.Models.Divera;
using Einsatzueberwachung.Domain.Models.Enums;
using Einsatzueberwachung.Domain.Services;
using Einsatzueberwachung.Server.Services;

namespace Einsatzueberwachung.Tests;

/// <summary>DIVERA-Rückmeldungen pro Status einstellbar (Einstellungen → Integration)</summary>
public sealed class DiveraRueckmeldungRegelTests
{
    [Fact]
    public void OhneRegel_GiltEingebauteErkennung()
    {
        Assert.True(DiveraRueckmeldungen.IstZusage(new DiveraUcrEntry { Status = 56296 }, null));
        Assert.False(DiveraRueckmeldungen.IstZusage(new DiveraUcrEntry { Status = 777, StatusColor = "FF8800" }, []));
        Assert.Equal(ResourceStatus.AufAnfahrt, DiveraRueckmeldungen.CheckInStatus(56296, null));
    }

    [Fact]
    public void Regel_UeberschreibtErkennungInBeideRichtungen()
    {
        List<DiveraRueckmeldungRegel> regeln =
        [
            new() { StatusId = 777, ZaehltAlsZusage = true, CheckInStatus = ResourceStatus.Verfuegbar },
            new() { StatusId = 56297, ZaehltAlsZusage = false }
        ];

        Assert.True(DiveraRueckmeldungen.IstZusage(new DiveraUcrEntry { Status = 777, StatusColor = "FF8800" }, regeln));
        Assert.False(DiveraRueckmeldungen.IstZusage(new DiveraUcrEntry { Status = 56297 }, regeln));
        Assert.Equal(ResourceStatus.Verfuegbar, DiveraRueckmeldungen.CheckInStatus(777, regeln));
    }

    [Fact]
    public void CheckInStatus_NurAufAnfahrtOderVerfuegungsraum()
    {
        List<DiveraRueckmeldungRegel> regeln = [new() { StatusId = 1, ZaehltAlsZusage = true, CheckInStatus = ResourceStatus.InSuche }];

        Assert.Equal(ResourceStatus.AufAnfahrt, DiveraRueckmeldungen.CheckInStatus(1, regeln));
    }

    [Fact]
    public void Zusammenfuehren_BehaeltEinstellungenUndBelegtNeueVor()
    {
        List<DiveraRueckmeldungRegel> gespeichert =
        [
            new() { StatusId = 56296, Name = "alt", ZaehltAlsZusage = false, CheckInStatus = ResourceStatus.Verfuegbar },
            new() { StatusId = 999, Name = "gelöscht", ZaehltAlsZusage = true }
        ];
        var ausDivera = new[]
        {
            new DiveraStatusDefinition { Id = 56296, Name = "30 Minuten", Color = "28A745" },
            new DiveraStatusDefinition { Id = 56298, Name = "Nicht einsatzbereit", Color = "DC3545" },
            new DiveraStatusDefinition { Id = 800, Name = "Komme später", Color = "FFC107" }
        };

        var ergebnis = DiveraRueckmeldungen.Zusammenfuehren(gespeichert, ausDivera);

        var bestehend = Assert.Single(ergebnis, r => r.StatusId == 56296);
        Assert.Equal("30 Minuten", bestehend.Name);
        Assert.False(bestehend.ZaehltAlsZusage);
        Assert.Equal(ResourceStatus.Verfuegbar, bestehend.CheckInStatus);
        Assert.False(Assert.Single(ergebnis, r => r.StatusId == 56298).ZaehltAlsZusage);
        Assert.True(Assert.Single(ergebnis, r => r.StatusId == 800).ZaehltAlsZusage);
        Assert.Contains(ergebnis, r => r.StatusId == 999);
    }

    [Fact]
    public async Task SammelCheckIn_NutztRegelnDerStaffel()
    {
        var einsatz = new EinsatzService();
        await einsatz.StartEinsatzAsync(new EinsatzData { Einsatzort = "Testort", DiveraAlarmId = 1234, IstEinsatz = false });

        var vorOrt = new PersonalEntry { Id = "p-vor-ort", DiveraUserId = 42 };
        var orange = new PersonalEntry { Id = "p-orange", DiveraUserId = 43 };
        var ausgeschlossen = new PersonalEntry { Id = "p-ausgeschlossen", DiveraUserId = 44 };
        var alarm = new DiveraAlarm
        {
            Id = 1234,
            UcrDetails =
            [
                new DiveraUcrEntry { MemberId = 42, Status = 500, StatusName = "Vor Ort", StatusColor = "28A745" },
                new DiveraUcrEntry { MemberId = 43, Status = 501, StatusName = "30–60 Min.", StatusColor = "FF8800" },
                new DiveraUcrEntry { MemberId = 44, Status = 56297, StatusName = "1 Stunde" }
            ]
        };
        var einstellungen = new AppSettings
        {
            RessourcenverwaltungAktiv = true,
            DiveraRueckmeldungRegeln =
            [
                new() { StatusId = 500, ZaehltAlsZusage = true, CheckInStatus = ResourceStatus.Verfuegbar },
                new() { StatusId = 501, ZaehltAlsZusage = true },
                new() { StatusId = 56297, ZaehltAlsZusage = false }
            ]
        };
        var divera = EinsatzAbschlussTests.Recorder<IDiveraService>.Create((m, _) => m.Name switch
        {
            nameof(IDiveraService.GetActiveAlarmsAsync) => Task.FromResult(new List<DiveraAlarm> { alarm }),
            _ => throw new NotSupportedException(m.Name)
        });
        var stammdaten = EinsatzAbschlussTests.Recorder<IMasterDataService>.Create((m, _) => m.Name switch
        {
            nameof(IMasterDataService.GetPersonalListAsync) => Task.FromResult(new List<PersonalEntry> { vorOrt, orange, ausgeschlossen }),
            _ => throw new NotSupportedException(m.Name)
        });
        var settings = EinsatzAbschlussTests.Recorder<ISettingsService>.Create((m, _) => m.Name switch
        {
            nameof(ISettingsService.GetAppSettingsAsync) => Task.FromResult(einstellungen),
            _ => null
        });
        var sync = new DiveraResourceSyncService(
            einsatz,
            divera.Proxy,
            stammdaten.Proxy,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<DiveraResourceSyncService>.Instance,
            settingsService: settings.Proxy);

        var anzahl = await sync.CheckInPendingPositiveResponsesAsync();

        Assert.Equal(2, anzahl);
        var ressourcen = einsatz.GetEinsatzResources();
        Assert.Equal(ResourceStatus.Verfuegbar, Assert.Single(ressourcen, r => r.EntityId == vorOrt.Id).Status);
        Assert.Equal(ResourceStatus.AufAnfahrt, Assert.Single(ressourcen, r => r.EntityId == orange.Id).Status);
        Assert.DoesNotContain(ressourcen, r => r.EntityId == ausgeschlossen.Id);
    }
}
