using System.Net;
using System.Text;
using System.Text.Json;
using Einsatzueberwachung.Domain.Interfaces;
using Einsatzueberwachung.Domain.Models;
using Einsatzueberwachung.Domain.Models.Enums;
using Einsatzueberwachung.Domain.Models.Merge;
using Einsatzueberwachung.Domain.Services;
using Einsatzueberwachung.Server.Components.Pages;
using Einsatzueberwachung.Server.Controllers;
using Einsatzueberwachung.Server.Data;
using Einsatzueberwachung.Server.Security;
using Einsatzueberwachung.Server.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;

namespace Einsatzueberwachung.Tests;

public class GebaeudeModuleTests
{
    [Fact]
    public void LegacyGebaeudeProtokoll_WirdInsGemeinsameAuditLogMigriert()
    {
        const string legacyJson = "{\"GebaeudeProtokoll\":[{\"Id\":\"e318ba15-37c3-43c6-bc16-87dcc3dbb57c\",\"Timestamp\":\"2026-01-01T00:00:00Z\",\"ObjektName\":\"Hauptgebäude\",\"EtageName\":\"Erdgeschoss\",\"MarkerDisplayId\":\"L-1\",\"Aktion\":\"Fund dokumentiert\",\"NeuerZustand\":\"Personen-Info: Lena Beispiel · Status: gerettet\"}]}";

        var einsatz = JsonSerializer.Deserialize<EinsatzData>(legacyJson)!;
        var migrated = Assert.Single(einsatz.AuditLogEntries);

        Assert.Equal(AuditLogKategorie.Gebaeude, migrated.Kategorie);
        Assert.Contains("L-1: Fund dokumentiert", migrated.Details);
        Assert.DoesNotContain("Lena Beispiel", migrated.Details);
        Assert.DoesNotContain("GebaeudeProtokoll", JsonSerializer.Serialize(einsatz));
    }

    [Fact]
    public void ClearanceIcons_EntsprechenDenTaktischenSymbolen()
    {
        Assert.Equal("bi-slash-lg", GebaeudeMarkerTyp.InAbsuche.GetBootstrapIcon());
        Assert.Equal("/", GebaeudeMarkerTyp.InAbsuche.GetKurzSymbol());
        Assert.Equal("bi-x-lg", GebaeudeMarkerTyp.AbgesuchtFrei.GetBootstrapIcon());
        Assert.Equal("X", GebaeudeMarkerTyp.AbgesuchtFrei.GetKurzSymbol());
    }

    [Fact]
    public void AuditLogClear_BewahrtUnveraenderbareGebaeudeEintraege()
    {
        var einsatz = new EinsatzService();
        einsatz.CurrentEinsatz.AuditLogEntries =
        [
            new AuditLogEntry { Aktion = "Gebäude · Marker gesetzt", Kategorie = AuditLogKategorie.Gebaeude },
            new AuditLogEntry { Aktion = "Team gestartet", Kategorie = AuditLogKategorie.Team }
        ];
        var auditLog = new AuditLogService(einsatz);
        var buildingEntryId = einsatz.CurrentEinsatz.AuditLogEntries[0].Id;

        auditLog.Clear();

        var remaining = Assert.Single(auditLog.Entries);
        Assert.Equal(buildingEntryId, remaining.Id);
        Assert.Equal(AuditLogKategorie.Gebaeude, remaining.Kategorie);

        auditLog.Clear();
        Assert.Single(auditLog.Entries);
    }

    [Fact]
    public async Task MarkerLifecycle_ClearanceUndPflichtSperrgrund_LandetImGemeinsamenAuditLog()
    {
        var svc = new EinsatzService();
        var auditLog = new AuditLogService(svc);
        var relay = new AuditLogRelayService(svc, auditLog);
        await relay.StartAsync(CancellationToken.None);
        var obj = await svc.EnsureDefaultGebaeudeObjektAsync("EL · Tablet 1");
        var eg = await svc.AddGebaeudeEtageAsync(obj.Id, "Erdgeschoss", 0, "EL · Tablet 1");

        // 1. In Absuche (/) platzieren -> kein Eintrag in Monitor-Notizen
        var inAbsuche = await svc.PlaceGebaeudeMarkerAsync(new GebaeudeMarker
        {
            EtageId = eg.Id,
            Typ = GebaeudeMarkerTyp.InAbsuche,
            XPercent = 25.5,
            YPercent = 60.2,
            RaumBezeichnung = "Raum 0.12",
            AssignedTeamName = "K9-Team 1"
        }, "EL · Tablet 1");

        Assert.Equal("A-1", inAbsuche.DisplayId);
        Assert.Empty(svc.GlobalNotes);

        // 2. Konvertierung auf Gesperrt ohne Sperrgrund muss fehlschlagen
        await Assert.ThrowsAsync<ArgumentException>(() =>
            svc.ConvertGebaeudeMarkerStatusAsync(inAbsuche.Id, GebaeudeMarkerTyp.Gesperrt, sperrgrund: "   "));

        // 3. Schnell-Konvertierung / -> Grünes X (AbgesuchtFrei)
        var frei = await svc.ConvertGebaeudeMarkerStatusAsync(
            inAbsuche.Id,
            GebaeudeMarkerTyp.AbgesuchtFrei,
            bediener: "EL · Tablet 1");

        Assert.NotNull(frei);
        Assert.Equal(GebaeudeMarkerTyp.AbgesuchtFrei, frei!.Typ);
        Assert.Equal("X-1", frei.DisplayId);
        Assert.Empty(svc.GlobalNotes); // Reine Raumfreigabe flutet nicht den Monitor-Notizstrom

        // 4. Gesperrt mit Sperrgrund platzieren -> erzeugt Schlüssel-Notiz im Monitor
        var gesperrt = await svc.PlaceGebaeudeMarkerAsync(new GebaeudeMarker
        {
            EtageId = eg.Id,
            Typ = GebaeudeMarkerTyp.Gesperrt,
            XPercent = 40,
            YPercent = 50,
            Sperrgrund = "Brandschutztür verriegelt"
        }, "EL · Tablet 1");

        Assert.Equal("S-1", gesperrt.DisplayId);
        Assert.Single(svc.GlobalNotes);
        Assert.Contains("Brandschutztür verriegelt", svc.GlobalNotes[0].Text);

        // 5. Verschieben & Stornieren bleiben im gemeinsamen Audit-Log erhalten
        await svc.MoveGebaeudeMarkerAsync(frei.Id, 30.0, 62.0, "EL · Tablet 1");
        var deleted = await svc.RemoveGebaeudeMarkerAsync(frei.Id, "Doppelt erfasst", "EL · Tablet 1");
        await relay.StopAsync(CancellationToken.None);

        Assert.True(deleted);
        Assert.Single(svc.CurrentEinsatz.GebaeudeMarker); // Nur noch S-1 aktiv
        Assert.Contains(auditLog.Entries, entry =>
            entry.Kategorie == AuditLogKategorie.Gebaeude &&
            entry.Details.Contains("verschoben", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(auditLog.Entries, entry =>
            entry.Kategorie == AuditLogKategorie.Gebaeude &&
            entry.Details.Contains("gelöscht", StringComparison.OrdinalIgnoreCase) &&
            entry.Details.Contains("Doppelt erfasst", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StatistikUndBadges_SummierenPersonenUndAktiveGefahrenUeberMehrereObjekteUndEtagen()
    {
        var svc = new EinsatzService();
        var hausA = await svc.AddGebaeudeObjektAsync("Haus A");
        var hausB = await svc.AddGebaeudeObjektAsync("Haus B");
        var ug = await svc.AddGebaeudeEtageAsync(hausA.Id, "1. Untergeschoss", -1);
        var og = await svc.AddGebaeudeEtageAsync(hausB.Id, "1. Obergeschoss", 1);

        // Lebendfund mit 3 Personen auf OG
        await svc.PlaceGebaeudeMarkerAsync(new GebaeudeMarker
        {
            EtageId = og.Id,
            Typ = GebaeudeMarkerTyp.Lebendfund,
            PersonenAnzahl = 3,
            PersonenZustand = GebaeudePersonenZustand.Ansprechbar,
            XPercent = 10,
            YPercent = 20
        });

        // Totfund mit 1 Person auf UG
        await svc.PlaceGebaeudeMarkerAsync(new GebaeudeMarker
        {
            EtageId = ug.Id,
            Typ = GebaeudeMarkerTyp.Totfund,
            PersonenAnzahl = 1,
            XPercent = 50,
            YPercent = 50
        });

        // Zwei Gefahren auf UG, davon eine gelöst
        var gefahr1 = await svc.PlaceGebaeudeMarkerAsync(new GebaeudeMarker
        {
            EtageId = ug.Id,
            Typ = GebaeudeMarkerTyp.AkuteGefahr,
            Bemerkung = "Offener Schacht",
            XPercent = 70,
            YPercent = 30
        });
        var gefahr2 = await svc.PlaceGebaeudeMarkerAsync(new GebaeudeMarker
        {
            EtageId = ug.Id,
            Typ = GebaeudeMarkerTyp.AkuteGefahr,
            Bemerkung = "Stromkabel",
            XPercent = 80,
            YPercent = 30
        });

        gefahr2.IstGefahrGeloest = true;
        await svc.UpdateGebaeudeMarkerDetailsAsync(gefahr2);

        var gesamt = GebaeudeStatistik.BerechneGesamt(svc.CurrentEinsatz.GebaeudeMarker);
        Assert.Equal(3, gesamt.LebendfundPersonen);
        Assert.Equal(1, gesamt.TotfundPersonen);
        Assert.Equal(1, gesamt.AktiveGefahren);
        Assert.Equal(1, gesamt.GeloesteGefahren);

        var ugBadges = GebaeudeStatistik.BerechneEtagenBadges(svc.CurrentEinsatz.GebaeudeMarker, ug.Id);
        Assert.True(ugBadges.HatAktiveGefahr);
        Assert.Equal(1, ugBadges.AktiveGefahren);
        Assert.True(ugBadges.HatFundstelle);
    }

    [Fact]
    public async Task MarkerDetails_AendernTeamnameLoestNeuesTeamStattAlteTeamIdAuf()
    {
        var svc = new EinsatzService();
        var altesTeam = await svc.AddTeamAsync(new Team { TeamId = "team-old", TeamName = "Team Alt" });
        var neuesTeam = await svc.AddTeamAsync(new Team { TeamId = "team-new", TeamName = "Team Neu" });
        var objekt = await svc.EnsureDefaultGebaeudeObjektAsync();
        var etage = await svc.AddGebaeudeEtageAsync(objekt.Id, "Erdgeschoss", 0);
        var marker = await svc.PlaceGebaeudeMarkerAsync(new GebaeudeMarker
        {
            EtageId = etage.Id,
            AssignedTeamId = altesTeam.TeamId,
            AssignedTeamName = altesTeam.TeamName
        });

        marker.AssignedTeamName = neuesTeam.TeamName;
        var aktualisiert = await svc.UpdateGebaeudeMarkerDetailsAsync(marker);

        Assert.NotNull(aktualisiert);
        Assert.Equal(neuesTeam.TeamId, aktualisiert!.AssignedTeamId);
        Assert.Equal(neuesTeam.TeamName, aktualisiert.AssignedTeamName);
    }

    [Fact]
    public void CollectMedien_LehntUebergrossesReferenziertesMediumAb()
    {
        var storageId = Guid.NewGuid();
        var fileName = $"{Guid.NewGuid():N}.png";
        var relativePath = $"gebaeude/{storageId:N}/plans/{fileName}";
        var fullPath = Path.Combine(
            AppPathResolver.GetGebaeudeDirectory(),
            storageId.ToString("N"),
            "plans",
            fileName);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        try
        {
            using (var stream = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write))
                stream.SetLength(GebaeudePortableMedia.MaxMediaBytes + 1);

            var floor = new GebaeudeEtage
            {
                PlanImageRelativePath = relativePath,
                PlanWidthPx = 100,
                PlanHeightPx = 100
            };

            var error = Assert.Throws<InvalidDataException>(() =>
                GebaeudePortableMedia.CollectMedien([floor], []));
            Assert.Contains("maximale Exportgröße", error.Message);
        }
        finally
        {
            File.Delete(fullPath);
            Directory.Delete(Path.GetDirectoryName(fullPath)!);
            Directory.Delete(Path.GetDirectoryName(Path.GetDirectoryName(fullPath)!)!);
        }
    }

    [Fact]
    public void MergeGebaeudePacket_EtagenOhnePlanWerdenNichtAufEtageMitPlanAbgebildet()
    {
        var objektId = Guid.NewGuid();
        var bestehendeEtage = new GebaeudeEtage
        {
            ObjektId = objektId,
            Name = "Erdgeschoss",
            PlanImageRelativePath = "gebaeude/test/plans/existing.png",
            PlanWidthPx = 100,
            PlanHeightPx = 100
        };
        var importEtage = new GebaeudeEtage
        {
            Id = Guid.NewGuid(),
            ObjektId = objektId,
            Name = "Erdgeschoss"
        };
        var importMarker = new GebaeudeMarker { EtageId = importEtage.Id, XPercent = 25, YPercent = 75 };
        var targetEtagen = new List<GebaeudeEtage> { bestehendeEtage };
        var targetMarker = new List<GebaeudeMarker>();
        var packet = new EinsatzExportPacket
        {
            GebaeudeObjekte = [new GebaeudeObjekt { Id = objektId, Name = "Haus" }],
            GebaeudeEtagen = [importEtage],
            GebaeudeMarker = [importMarker]
        };

        GebaeudePortableMedia.MergeIntoCollections(
            packet,
            Guid.NewGuid(),
            [new GebaeudeObjekt { Id = objektId, Name = "Haus" }],
            targetEtagen,
            targetMarker);

        Assert.Equal(2, targetEtagen.Count);
        Assert.NotEqual(bestehendeEtage.Id, targetMarker.Single().EtageId);
        Assert.Equal("Erdgeschoss (Import)", targetEtagen.Single(e => e.Id == targetMarker[0].EtageId).Name);
    }

    [Fact]
    public async Task GebaeudeAuditRelay_SchreibtKeinePersonenbeschreibungInAllgemeinesAuditLog()
    {
        var svc = new EinsatzService();
        var objekt = await svc.EnsureDefaultGebaeudeObjektAsync();
        var etage = await svc.AddGebaeudeEtageAsync(objekt.Id, "Erdgeschoss", 0);
        var auditLog = new AuditLogService(svc);
        var relay = new AuditLogRelayService(svc, auditLog);
        await relay.StartAsync(CancellationToken.None);

        try
        {
            await svc.PlaceGebaeudeMarkerAsync(new GebaeudeMarker
            {
                EtageId = etage.Id,
                Typ = GebaeudeMarkerTyp.Lebendfund,
                PersonenBeschreibung = "Max Beispiel, ansprechbar"
            });
        }
        finally
        {
            await relay.StopAsync(CancellationToken.None);
        }

        var buildingEntries = auditLog.Entries
            .Where(entry => entry.Aktion == "Gebäude-Lagekarte")
            .ToList();
        Assert.Contains(buildingEntries, entry => entry.Details.Contains("L-1", StringComparison.Ordinal));
        Assert.All(buildingEntries, entry => Assert.DoesNotContain("Max Beispiel", entry.Details));
        Assert.DoesNotContain(auditLog.Entries, entry => entry.Aktion == "Einsatz geändert");
    }

    [Fact]
    public async Task EinsatzdatenAktualisieren_WirdEinmaligImAuditLogErfasst()
    {
        var svc = new EinsatzService();
        var auditLog = new AuditLogService(svc);
        var relay = new AuditLogRelayService(svc, auditLog);
        await relay.StartAsync(CancellationToken.None);

        try
        {
            await svc.UpdateEinsatzAsync(new EinsatzData { Einsatzort = "Testwald" });
        }
        finally
        {
            await relay.StopAsync(CancellationToken.None);
        }

        var entry = Assert.Single(auditLog.Entries);
        Assert.Equal("Einsatzdaten aktualisiert", entry.Aktion);
        Assert.Equal(AuditLogKategorie.Einsatz, entry.Kategorie);
    }

    [Fact]
    public async Task MarkerStatuswechsel_AufNichtGesperrtEntferntSperrgrund()
    {
        var svc = new EinsatzService();
        var objekt = await svc.EnsureDefaultGebaeudeObjektAsync();
        var etage = await svc.AddGebaeudeEtageAsync(objekt.Id, "Erdgeschoss", 0);
        var marker = await svc.PlaceGebaeudeMarkerAsync(new GebaeudeMarker
        {
            EtageId = etage.Id,
            Typ = GebaeudeMarkerTyp.Gesperrt,
            Sperrgrund = "Baulicher Schaden"
        });

        var freigegeben = await svc.ConvertGebaeudeMarkerStatusAsync(
            marker.Id,
            GebaeudeMarkerTyp.AbgesuchtFrei);

        Assert.NotNull(freigegeben);
        Assert.Null(freigegeben!.Sperrgrund);
    }

    [Fact]
    public async Task KoordinatenTransformation_Bei90GradDrehungUndZuschnitt_VerankertMarkerKorrekt()
    {
        // Punkt bei (20%, 10%) -> nach 90° Rechtsdrehung: (100 - 10, 20) = (90%, 20%)
        var (rx, ry) = GebaeudeStatistik.RotatePercentCoordinates(20, 10, quarterTurnsClockwise: 1);
        Assert.Equal(90.0, rx, 3);
        Assert.Equal(20.0, ry, 3);

        // Zuschnitt auf die innere Hälfte (left=25%, top=25%, width=50%, height=50%): Punkt (50%, 50%) bleibt (50%, 50%)
        var (cx, cy) = GebaeudeStatistik.CropPercentCoordinates(50, 50, 25, 25, 50, 50);
        Assert.Equal(50.0, cx, 3);
        Assert.Equal(50.0, cy, 3);

        var svc = new EinsatzService();
        var obj = await svc.EnsureDefaultGebaeudeObjektAsync();
        var eg = await svc.AddGebaeudeEtageAsync(obj.Id, "EG", 0);
        var marker = await svc.PlaceGebaeudeMarkerAsync(new GebaeudeMarker
        {
            EtageId = eg.Id,
            Typ = GebaeudeMarkerTyp.K9Anzeige,
            XPercent = 20,
            YPercent = 10
        });

        await svc.TransformGebaeudeEtageMarkerAsync(eg.Id, 1, 0, 0, 100, 100);
        var updated = Assert.Single(svc.CurrentEinsatz.GebaeudeMarker);
        Assert.Equal(marker.Id, updated.Id);
        Assert.Equal(90.0, updated.XPercent, 3);
        Assert.Equal(20.0, updated.YPercent, 3);
    }

    [Fact]
    public void SvgSanitizer_EntferntSkripteUndExterneLinks_UndRastertSauber()
    {
        var maliciousSvg = Encoding.UTF8.GetBytes("""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 200 100" onload="alert(1)">
              <script>alert('xss')</script>
              <a href="https://evil.example/track"><rect x="10" y="10" width="180" height="80" fill="none" stroke="#000000" stroke-width="4"/></a>
            </svg>
            """);

        var clean = GebaeudeMedienSpeicher.SanitizeFloorplanSvg(maliciousSvg);
        Assert.NotNull(clean);
        Assert.DoesNotContain("script", clean!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onload", clean!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("evil.example", clean!, StringComparison.OrdinalIgnoreCase);

        using var bitmap = GebaeudeMedienSpeicher.RasterizeSvg(maliciousSvg);
        Assert.NotNull(bitmap);
        Assert.True(bitmap!.Width >= 1800);
        Assert.True(bitmap.Height >= 900);
    }

    [Fact]
    public async Task SnapshotArchivUndLoeschfristen_BewahrenUndBereinigenGebaeudedaten()
    {
        var svc = new EinsatzService();
        var auditLog = new AuditLogService(svc);
        var relay = new AuditLogRelayService(svc, auditLog);
        await relay.StartAsync(CancellationToken.None);
        svc.CurrentEinsatz.Szenario = EinsatzSzenarioType.Gebaeude;
        svc.CurrentEinsatz.Einsatzort = "Altes Klinikum";
        var vermisst = new VermisstenInfo
        {
            Vorname = "Max",
            Nachname = "Beispiel",
            Alter = "74",
            Beschreibung = "Graue Jacke"
        };
        await svc.UpsertVermisstenAsync(vermisst);
        var obj = await svc.EnsureDefaultGebaeudeObjektAsync();
        var eg = await svc.AddGebaeudeEtageAsync(obj.Id, "Erdgeschoss", 0);
        var placed = await svc.PlaceGebaeudeMarkerAsync(new GebaeudeMarker
        {
            EtageId = eg.Id,
            Typ = GebaeudeMarkerTyp.Lebendfund,
            PersonenAnzahl = 2,
            PersonenBeschreibung = "Max Beispiel, 74J",
            VermissteIds = [vermisst.Id],
            XPercent = 42,
            YPercent = 58
        });

        // Zweite Bearbeitung, damit PersonenBeschreibung sowohl in AlterZustand als auch NeuerZustand steht
        placed.PersonenBeschreibung = "Max Beispiel, ansprechbar";
        await svc.UpdateGebaeudeMarkerDetailsAsync(placed);
        await relay.StopAsync(CancellationToken.None);

        // Runtime-Snapshot Roundtrip
        var runtimeSnap = svc.ExportRuntimeSnapshot();
        var restoredSvc = new EinsatzService();
        await restoredSvc.ImportRuntimeSnapshotAsync(runtimeSnap);
        Assert.Single(restoredSvc.CurrentEinsatz.GebaeudeObjekte);
        Assert.Single(restoredSvc.CurrentEinsatz.GebaeudeEtagen);
        Assert.Single(restoredSvc.CurrentEinsatz.GebaeudeMarker);

        // Archiv-Snapshot (über BuildArchiveSnapshot + ArchivedEinsatz.FromEinsatzData)
        var archiveInput = EinsatzAbschlussService.BuildArchiveSnapshot(restoredSvc);
        var archived = ArchivedEinsatz.FromEinsatzData(archiveInput, "Person gefunden - lebend");
        Assert.Single(archived.GebaeudeEtagen);
        Assert.Single(archived.GebaeudeMarker);
        Assert.Contains(archived.Vermisste, person => person.Id == vermisst.Id && person.VollerName == "Max Beispiel");
        Assert.Contains(vermisst.Id, archived.GebaeudeMarker[0].VermissteIds);
        Assert.Contains(archived.AuditLogEntries, entry => entry.Kategorie == AuditLogKategorie.Gebaeude);
        Assert.Contains(archived.GlobalNotesEntries, n => n.Text.Contains("Max Beispiel"));
        Assert.DoesNotContain(archived.AuditLogEntries.Where(entry => entry.Kategorie == AuditLogKategorie.Gebaeude),
            entry => entry.Details.Contains("Max Beispiel", StringComparison.OrdinalIgnoreCase));

        // Löschfrist "Vermisste" entfernt strukturierte und markergebundene Personendaten.
        var jetzt = new DateTime(2026, 12, 4, 12, 0, 0);
        Loeschfristen.Anwenden(archived, [Loeschfristen.Vermisste], jetzt);
        Assert.Empty(archived.Vermisste);
        Assert.Single(archived.GebaeudeMarker);
        Assert.Null(archived.GebaeudeMarker[0].PersonenBeschreibung);
        Assert.Empty(archived.GebaeudeMarker[0].VermissteIds);
        Assert.DoesNotContain(archived.GlobalNotesEntries, n => (n.Text ?? string.Empty).Contains("Max Beispiel", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(archived.AuditLogEntries.Where(entry => entry.Kategorie == AuditLogKategorie.Gebaeude),
            entry => entry.Details.Contains("Max Beispiel", StringComparison.OrdinalIgnoreCase));

        // Löschfrist "Notizen" entfernt Marker und Gebäude-Einträge aus dem gemeinsamen Audit-Log.
        Loeschfristen.Anwenden(archived, [Loeschfristen.Notizen], jetzt);
        Assert.Empty(archived.GebaeudeMarker);
        Assert.DoesNotContain(archived.AuditLogEntries, entry =>
            entry.Kategorie is AuditLogKategorie.Notiz or AuditLogKategorie.Gebaeude);
    }

    [Fact]
    public void NotizenRetention_LoeschtGebaeudeplaeneUndEntferntVerweise()
    {
        var storageId = Guid.NewGuid().ToString("N");
        var storageRoot = Path.Combine(AppPathResolver.GetGebaeudeDirectory(), storageId);
        var planPath = Path.Combine(storageRoot, "plans", "plan.png");
        var fotoPath = Path.Combine(storageRoot, "fotos", "foto.jpg");
        var planRelativePath = Path.Combine("gebaeude", storageId, "plans", "plan.png").Replace('\\', '/');
        var fotoRelativePath = Path.Combine("gebaeude", storageId, "fotos", "foto.jpg").Replace('\\', '/');

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(planPath)!);
            Directory.CreateDirectory(Path.GetDirectoryName(fotoPath)!);
            File.WriteAllBytes(planPath, [1]);
            File.WriteAllBytes(fotoPath, [1]);

            var etage = new GebaeudeEtage
            {
                PlanImageRelativePath = planRelativePath,
                PlanWidthPx = 100,
                PlanHeightPx = 100,
                OriginalFileName = "lageplan.png",
                PlanUploadedAt = DateTime.UtcNow
            };
            var archiviert = new ArchivedEinsatz
            {
                GebaeudeEtagen = [etage],
                GebaeudeMarker =
                [
                    new GebaeudeMarker
                    {
                        Fotos = [new GebaeudeMarkerFoto { ImageRelativePath = fotoRelativePath }]
                    }
                ]
            };

            Loeschfristen.Anwenden(archiviert, [Loeschfristen.Notizen], DateTime.UtcNow);

            Assert.False(File.Exists(planPath));
            Assert.False(File.Exists(fotoPath));
            Assert.Null(etage.PlanImageRelativePath);
            Assert.Equal(0, etage.PlanWidthPx);
            Assert.Equal(0, etage.PlanHeightPx);
            Assert.Null(etage.OriginalFileName);
            Assert.Null(etage.PlanUploadedAt);
        }
        finally
        {
            if (Directory.Exists(storageRoot))
                Directory.Delete(storageRoot, recursive: true);
        }
    }

    [Fact]
    public async Task PdfExport_GebaeudeanhangIstImHauptberichtEnthalten()
    {
        var svc = new EinsatzService();
        svc.CurrentEinsatz.EinsatzNummer = "GB-2026-42";
        svc.CurrentEinsatz.Stichwort = "Vermisstensuche Industriebrache";
        svc.CurrentEinsatz.Einsatzort = "Werkstraße 12";
        svc.CurrentEinsatz.Einsatzleiter = "Sabine Beispiel";
        svc.CurrentEinsatz.Szenario = EinsatzSzenarioType.Gebaeude;

        var obj = await svc.EnsureDefaultGebaeudeObjektAsync();
        var ug = await svc.AddGebaeudeEtageAsync(obj.Id, "1. Untergeschoss", -1);
        var eg = await svc.AddGebaeudeEtageAsync(obj.Id, "Erdgeschoss", 0);

        // Kleinen Test-Lageplan im Gebäude-Verzeichnis anlegen (Querformat für EG, Hochformat für UG)
        var speicher = new GebaeudeMedienSpeicher(svc);
        static byte[] CreateTestPng(int w, int h)
        {
            using var bmp = new SKBitmap(w, h);
            using (var canvas = new SKCanvas(bmp))
            {
                canvas.Clear(SKColors.White);
                using var paint = new SKPaint { Color = SKColors.Black, StrokeWidth = 4, IsStroke = true };
                canvas.DrawRect(10, 10, w - 20, h - 20, paint);
            }
            using var img = SKImage.FromBitmap(bmp);
            return img.Encode(SKEncodedImageFormat.Png, 100).ToArray();
        }

        var (savedEg, fehlerEg) = await speicher.SpeicherePlanAsync(eg.Id, CreateTestPng(1200, 400), "eg-wide.png");
        var (savedUg, fehlerUg) = await speicher.SpeicherePlanAsync(ug.Id, CreateTestPng(400, 1000), "ug-tall.png");
        Assert.Null(fehlerEg);
        Assert.Null(fehlerUg);
        Assert.NotNull(savedEg);
        Assert.NotNull(savedUg);

        try
        {
            await svc.PlaceGebaeudeMarkerAsync(new GebaeudeMarker
            {
                EtageId = eg.Id,
                Typ = GebaeudeMarkerTyp.AbgesuchtFrei,
                XPercent = 30,
                YPercent = 40,
                RaumBezeichnung = "Halle 1",
                AssignedTeamName = "Team Alpha"
            });
            await svc.PlaceGebaeudeMarkerAsync(new GebaeudeMarker
            {
                EtageId = ug.Id,
                Typ = GebaeudeMarkerTyp.AkuteGefahr,
                XPercent = 65,
                YPercent = 55,
                Bemerkung = "Offener Installationsschacht"
            });

            var pdfService = new PdfExportService();

            // Aktiver Einsatzbericht enthält den vollständigen Gebäudeanhang.
            var activeReportPdf = await pdfService.ExportEinsatzToPdfBytesAsync(
                svc.CurrentEinsatz, svc.Teams, svc.GlobalNotes);
            Assert.True(activeReportPdf.Length > 2000);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(activeReportPdf, 0, 5));

            // Der archivierte Einsatzbericht enthält dieselben Lagepläne und Räumungsdaten.
            var archived = ArchivedEinsatz.FromEinsatzData(EinsatzAbschlussService.BuildArchiveSnapshot(svc), "Suche abgeschlossen");
            var mainReportPdf = await pdfService.ExportArchivedEinsatzToPdfBytesAsync(archived, new PdfBerichtOptionen());
            Assert.True(mainReportPdf.Length > 2000);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(mainReportPdf, 0, 5));

            var reportWithoutBuilding = ArchivedEinsatz.FromEinsatzData(
                EinsatzAbschlussService.BuildArchiveSnapshot(svc), "Suche abgeschlossen");
            reportWithoutBuilding.GebaeudeObjekte = [];
            reportWithoutBuilding.GebaeudeEtagen = [];
            reportWithoutBuilding.GebaeudeMarker = [];
            var reportWithoutBuildingPdf = await pdfService.ExportArchivedEinsatzToPdfBytesAsync(
                reportWithoutBuilding, new PdfBerichtOptionen());
            Assert.True(mainReportPdf.Length > reportWithoutBuildingPdf.Length);
        }
        finally
        {
            GebaeudeMedienSpeicher.TryDeleteRelativeFile(savedEg?.PlanImageRelativePath);
            GebaeudeMedienSpeicher.TryDeleteRelativeFile(savedUg?.PlanImageRelativePath);
        }
    }

    [Fact]
    public async Task GebaeudeController_UploadPlanAnpassenUndFotoEndpunkte_FunktionierenEndToEnd()
    {
        var svc = new EinsatzService();
        var obj = await svc.EnsureDefaultGebaeudeObjektAsync();
        var eg = await svc.AddGebaeudeEtageAsync(obj.Id, "Erdgeschoss", 0);
        var marker = await svc.PlaceGebaeudeMarkerAsync(new GebaeudeMarker
        {
            EtageId = eg.Id,
            Typ = GebaeudeMarkerTyp.InAbsuche,
            XPercent = 20,
            YPercent = 10
        });

        var tempVpnDir = Path.Combine(Path.GetTempPath(), "eu-gb-vpn-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempVpnDir);
        var vpnStore = new VpnDeviceStore(tempVpnDir);
        var geraeteNamen = new LeitungsGeraetNamen(vpnStore);
        var speicher = new GebaeudeMedienSpeicher(svc);
        var archiv = new ArchivService();

        var controller = new GebaeudeController(svc, archiv, speicher, geraeteNamen)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    Connection = { RemoteIpAddress = IPAddress.Loopback }
                }
            }
        };

        byte[] planPng;
        using (var bmp = new SKBitmap(800, 400))
        {
            using var c = new SKCanvas(bmp);
            c.Clear(SKColors.White);
            using var img = SKImage.FromBitmap(bmp);
            planPng = img.Encode(SKEncodedImageFormat.Png, 100).ToArray();
        }

        string? currentPlanRel = null;
        string? fotoRel = null;

        try
        {
            // 1. Plan-Upload per Controller
            await using var planStream = new MemoryStream(planPng);
            var formFile = new FormFile(planStream, 0, planPng.Length, "file", "plan.png");
            var uploadRes = await controller.UploadEtagenPlan(eg.Id, formFile, quarterTurns: 0, displayName: "Hauptplan.pdf (Seite 1/3)");
            var okPlan = Assert.IsType<OkObjectResult>(uploadRes);
            var uploadedEtage = Assert.IsType<GebaeudeEtage>(okPlan.Value);
            currentPlanRel = uploadedEtage.PlanImageRelativePath;
            Assert.Equal(800, uploadedEtage.PlanWidthPx);
            Assert.Equal(400, uploadedEtage.PlanHeightPx);
            Assert.Equal("Hauptplan.pdf (Seite 1/3)", uploadedEtage.OriginalFileName);

            // 2. Plan abrufen
            var getPlanRes = await controller.GetEtagenPlan(eg.Id);
            Assert.IsType<PhysicalFileResult>(getPlanRes);

            // 3. Bestehenden Plan um 90° drehen inkl. Marker-Mittransformation
            var adjustRes = await controller.PassePlanAn(eg.Id, new GebaeudeController.PlanAnpassenAnfrage(
                QuarterTurns: 1, CropLeft: 0, CropTop: 0, CropWidth: 100, CropHeight: 100, MarkerMittransformieren: true));
            var okAdj = Assert.IsType<OkObjectResult>(adjustRes);
            var adjustedEtage = Assert.IsType<GebaeudeEtage>(okAdj.Value);
            currentPlanRel = adjustedEtage.PlanImageRelativePath;
            Assert.Equal(400, adjustedEtage.PlanWidthPx);
            Assert.Equal(800, adjustedEtage.PlanHeightPx);

            var transformedMarker = Assert.Single(svc.CurrentEinsatz.GebaeudeMarker);
            Assert.Equal(90.0, transformedMarker.XPercent, 3);
            Assert.Equal(20.0, transformedMarker.YPercent, 3);

            // 4. Foto an Marker anhängen, abrufen und wieder löschen
            await using var fotoStream = new MemoryStream(planPng);
            var fotoFormFile = new FormFile(fotoStream, 0, planPng.Length, "file", "raumfoto.png");
            var fotoRes = await controller.UploadMarkerFoto(marker.Id, fotoFormFile, "Tür versperrt");
            var okFoto = Assert.IsType<OkObjectResult>(fotoRes);
            var savedFoto = Assert.IsType<GebaeudeMarkerFoto>(okFoto.Value);
            fotoRel = savedFoto.ImageRelativePath;

            var getFotoRes = await controller.GetMarkerFoto(savedFoto.Id);
            Assert.IsType<PhysicalFileResult>(getFotoRes);

            var delFotoRes = await controller.DeleteMarkerFoto(marker.Id, savedFoto.Id);
            Assert.IsType<NoContentResult>(delFotoRes);
            fotoRel = null;
        }
        finally
        {
            GebaeudeMedienSpeicher.TryDeleteRelativeFile(currentPlanRel);
            GebaeudeMedienSpeicher.TryDeleteRelativeFile(fotoRel);
            try { File.Delete(Path.Combine(tempVpnDir, "vpn-devices.json")); } catch { /* ignore */ }
            try { Directory.Delete(tempVpnDir); } catch { /* ignore */ }
        }
    }

    [Fact]
    public async Task RuntimePersistenceUndSicherheit_SpeichertGebaeudeAenderungenUndSperrtPublicAccess()
    {
        // Sicherheitsgrenzen: weder Seite noch API oder PDF-Download dürfen auf dem öffentlichen Team-Port frei sein
        Assert.False(PublicAccess.IsPublicPage(typeof(Gebaeude)));
        Assert.False(LeitungAccess.IsAnonymousPage(typeof(Gebaeude)));
        Assert.False(PublicAccess.IsPublicPath("/gebaeude"));
        Assert.False(PublicAccess.IsPublicPath("/api/gebaeude/etagen"));

        // Pfad-Traversal-Schutz
        Assert.False(GebaeudeMedienSpeicher.TryResolveFullPath("../../etc/passwd", out _));
        Assert.False(GebaeudeMedienSpeicher.TryResolveFullPath("truemmer/fremd.png", out _));

        // RuntimeStatePersistenceService: GebaeudeChanged setzt _isDirty und überlebt SQLite-Neustart
        using var conn = new SqliteConnection("DataSource=:memory:");
        await conn.OpenAsync();
        var options = new DbContextOptionsBuilder<RuntimeDbContext>().UseSqlite(conn).Options;
        var factory = new SimpleDbFactory(options);

        var svc1 = new EinsatzService();
        var collar1 = new CollarTrackingService(svc1);
        var auditLog1 = new AuditLogService(svc1);
        var persistence1 = new RuntimeStatePersistenceService(
            factory, svc1, collar1, NullLogger<RuntimeStatePersistenceService>.Instance, auditLogService: auditLog1);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await persistence1.StartAsync(cts.Token);
        while (!persistence1.DatenbankBereit && !cts.IsCancellationRequested)
        {
            await Task.Delay(20);
        }
        await Task.Delay(50);

        auditLog1.Log("Gebäude-Lagekarte", "Erdgeschoss: Fund dokumentiert");
        var obj = await svc1.AddGebaeudeObjektAsync("Industriewerk West");
        var eg = await svc1.AddGebaeudeEtageAsync(obj.Id, "Erdgeschoss", 0);
        await svc1.PlaceGebaeudeMarkerAsync(new GebaeudeMarker
        {
            EtageId = eg.Id,
            Typ = GebaeudeMarkerTyp.SpurGegenstand,
            XPercent = 44,
            YPercent = 66,
            Bemerkung = "Rucksack gefunden"
        });

        await persistence1.StopAsync(CancellationToken.None);

        var svc2 = new EinsatzService();
        var persistence2 = new RuntimeStatePersistenceService(factory, svc2, new CollarTrackingService(svc2), NullLogger<RuntimeStatePersistenceService>.Instance);
        Assert.True(await persistence2.DatenbankStartenAsync(wiederherstellen: true, CancellationToken.None));

        Assert.Single(svc2.CurrentEinsatz.GebaeudeObjekte);
        Assert.Equal("Industriewerk West", svc2.CurrentEinsatz.GebaeudeObjekte[0].Name);
        Assert.Single(svc2.CurrentEinsatz.GebaeudeMarker);
        Assert.Equal("SP-1", svc2.CurrentEinsatz.GebaeudeMarker[0].DisplayId);
        Assert.Contains(svc2.CurrentEinsatz.AuditLogEntries, entry => entry.Kategorie == AuditLogKategorie.Gebaeude);
    }

    [Fact]
    public async Task StartUndResetEinsatz_FeuernSzenarioChangedFuerNavigation()
    {
        var svc = new EinsatzService();
        int szenarioEvents = 0;
        svc.SzenarioChanged += () => szenarioEvents++;

        await svc.StartEinsatzAsync(new EinsatzData
        {
            Einsatzort = "Krankenhaus Nord",
            Szenario = EinsatzSzenarioType.Gebaeude
        });

        Assert.Equal(1, szenarioEvents);
        Assert.True(svc.CurrentEinsatz.Szenario.AllowsGebaeudeKarte());

        svc.ResetEinsatz();
        Assert.Equal(2, szenarioEvents);
        Assert.False(svc.CurrentEinsatz.Szenario.AllowsGebaeudeKarte());
    }

    [Fact]
    public async Task DecodeRasterBitmap_LehntUebergrosseBildabmessungenVorVollstaendigemDecodeAb()
    {
        // Erzeuge ein schmales, komprimiert winziges PNG (13000 × 2 px > MaxDecodeDimensionPx = 12000)
        byte[] oversizedPng;
        using (var bmp = new SKBitmap(GebaeudeMedienSpeicher.MaxDecodeDimensionPx + 1000, 2))
        {
            bmp.Erase(SKColors.White);
            using var img = SKImage.FromBitmap(bmp);
            oversizedPng = img.Encode(SKEncodedImageFormat.Png, 100).ToArray();
        }

        var decoded = GebaeudeMedienSpeicher.DecodeRasterBitmap(oversizedPng, flattenOnWhite: true, GebaeudeMedienSpeicher.MaxPlanEdgePx, out var err);
        Assert.Null(decoded);
        Assert.NotNull(err);
        Assert.Contains("Bildauflösung zu groß", err!);

        var svc = new EinsatzService();
        var obj = await svc.EnsureDefaultGebaeudeObjektAsync();
        var eg = await svc.AddGebaeudeEtageAsync(obj.Id, "EG", 0);
        var speicher = new GebaeudeMedienSpeicher(svc);

        var (savedPlan, planFehler) = await speicher.SpeicherePlanAsync(eg.Id, oversizedPng, "huge.png");
        Assert.Null(savedPlan);
        Assert.Contains("Bildauflösung zu groß", planFehler!);
    }

    [Fact]
    public async Task PortablerExportUndAlleDreiImportPfade_ErhaltenMedienBeziehungenUndRevert()
    {
        // 1. Quelleinsatz mit Team, Objekt, Etagenplan und Marker-Foto aufbauen
        var sourceSvc = new EinsatzService();
        sourceSvc.CurrentEinsatz.EinsatzNummer = "EXP-108";
        var sourceMaster = new FakeMasterDataService();
        var exportedTeam = await sourceSvc.AddTeamAsync(new Team
        {
            TeamId = "team-shared",
            TeamName = "Trupp Nord"
        });

        var srcObj = await sourceSvc.EnsureDefaultGebaeudeObjektAsync("EL Nord");
        var srcEg = await sourceSvc.AddGebaeudeEtageAsync(srcObj.Id, "Erdgeschoss", 0, "EL Nord");
        var srcSpeicher = new GebaeudeMedienSpeicher(sourceSvc);

        byte[] testPng;
        using (var bmp = new SKBitmap(320, 200))
        {
            bmp.Erase(SKColors.White);
            using var img = SKImage.FromBitmap(bmp);
            testPng = img.Encode(SKEncodedImageFormat.Png, 100).ToArray();
        }

        var (savedSrcEtage, _) = await srcSpeicher.SpeicherePlanAsync(srcEg.Id, testPng, "nord-eg.png");
        var vermisst = new VermisstenInfo
        {
            Vorname = "Lena",
            Nachname = "Beispiel",
            Alter = "31"
        };
        await sourceSvc.UpsertVermisstenAsync(vermisst);
        var srcMarker = await sourceSvc.PlaceGebaeudeMarkerAsync(new GebaeudeMarker
        {
            EtageId = srcEg.Id,
            Typ = GebaeudeMarkerTyp.Lebendfund,
            PersonenAnzahl = 1,
            VermissteIds = [vermisst.Id],
            AssignedTeamId = exportedTeam.TeamId,
            AssignedTeamName = exportedTeam.TeamName,
            RaumBezeichnung = "Raum 0.05",
            XPercent = 33.3,
            YPercent = 66.6
        }, "EL Nord");
        var (savedSrcFoto, _) = await srcSpeicher.SpeichereMarkerFotoAsync(srcMarker.Id, testPng, "fundort.png");
        var auditEntry = new AuditLogEntry
        {
            Id = "building-audit-entry",
            Aktion = "Gebäude-Lagekarte",
            Details = "[Hauptgebäude / Erdgeschoss] L-1: Fund dokumentiert",
            Kategorie = AuditLogKategorie.Gebaeude
        };
        sourceSvc.CurrentEinsatz.AuditLogEntries.Add(auditEntry);

        var exportService = new EinsatzExportService(sourceSvc, sourceMaster);
        var packet = await exportService.BuildExportPacketAsync([exportedTeam.TeamId], "Abschnitt Nord");

        Assert.Equal(2, packet.GebaeudeMedien.Count); // Plan + Foto eingebettet!

        // Quelldateien löschen -> simuliert den Import auf einem komplett anderen Server!
        GebaeudeMedienSpeicher.TryDeleteRelativeFile(savedSrcEtage!.PlanImageRelativePath);
        GebaeudeMedienSpeicher.TryDeleteRelativeFile(savedSrcFoto!.ImageRelativePath);

        var cleanupRelPaths = new List<string?>();
        string? newArchivIdToDelete = null;
        var realArchivService = new ArchivService();

        try
        {
            // === PFAD A: Merge in laufenden Einsatz (inkl. TeamId- & DisplayId-Konflikt + Revert) ===
            var targetSvc = new EinsatzService();
            await targetSvc.AddTeamAsync(new Team { TeamId = "team-shared", TeamName = "Lokales Team" });
            var localObj = await targetSvc.EnsureDefaultGebaeudeObjektAsync("EL Lokal");
            var localEg = await targetSvc.AddGebaeudeEtageAsync(localObj.Id, "Erdgeschoss", 0, "EL Lokal");
            var targetSpeicher = new GebaeudeMedienSpeicher(targetSvc);
            var (localSavedEg, _) = await targetSpeicher.SpeicherePlanAsync(localEg.Id, testPng, "lokal-eg.png");
            cleanupRelPaths.Add(localSavedEg!.PlanImageRelativePath);

            // Lokales L-1 erzeugen, damit das importierte L-1 konfliktfrei auf L-2 umnummeriert wird
            await targetSvc.PlaceGebaeudeMarkerAsync(new GebaeudeMarker
            {
                EtageId = localEg.Id,
                Typ = GebaeudeMarkerTyp.Lebendfund,
                PersonenAnzahl = 1,
                XPercent = 10,
                YPercent = 10
            });

            var fakeArchiv = new FakeArchivService();
            var mergeSvc = new EinsatzMergeService(targetSvc, new FakeMasterDataService(), fakeArchiv);
            var sessionActive = await mergeSvc.CreateSessionAsync(packet, targetArchivedEinsatzId: null);
            var activeHistory = await mergeSvc.ApplyMergeAsync(sessionActive);

            Assert.Single(targetSvc.CurrentEinsatz.GebaeudeObjekte); // „Hauptgebäude“ zusammengeführt
            Assert.Equal(2, targetSvc.CurrentEinsatz.GebaeudeEtagen.Count); // „Erdgeschoss“ + „Erdgeschoss (Abschnitt Nord)“
            Assert.Equal(2, targetSvc.CurrentEinsatz.GebaeudeMarker.Count);

            var importedActiveMarker = targetSvc.CurrentEinsatz.GebaeudeMarker.First(m => m.Id == srcMarker.Id);
            Assert.Equal("L-2", importedActiveMarker.DisplayId);
            Assert.NotEqual("team-shared", importedActiveMarker.AssignedTeamId); // Auf neue konfliktfreie TeamId umgebogen!
            Assert.Contains(vermisst.Id, importedActiveMarker.VermissteIds);
            Assert.Contains(targetSvc.CurrentEinsatz.Vermisste, person => person.Id == vermisst.Id);
            Assert.Contains(targetSvc.CurrentEinsatz.AuditLogEntries, entry => entry.Id == auditEntry.Id);
            var importedActiveEtage = targetSvc.CurrentEinsatz.GebaeudeEtagen.First(e => e.Id == importedActiveMarker.EtageId);
            Assert.True(GebaeudeMedienSpeicher.TryResolveFullPath(importedActiveEtage.PlanImageRelativePath, out var activePlanFull) && File.Exists(activePlanFull));
            Assert.True(GebaeudeMedienSpeicher.TryResolveFullPath(importedActiveMarker.Fotos[0].ImageRelativePath, out var activeFotoFull) && File.Exists(activeFotoFull));

            // Revert stellt Ausgangszustand exakt wieder her und räumt importierte Mediendateien ab
            await mergeSvc.RevertMergeAsync(activeHistory.MergeId, archivedEinsatzId: null);
            Assert.Single(targetSvc.CurrentEinsatz.GebaeudeEtagen);
            Assert.Single(targetSvc.CurrentEinsatz.GebaeudeMarker);
            Assert.DoesNotContain(targetSvc.CurrentEinsatz.AuditLogEntries, entry => entry.Id == auditEntry.Id);
            Assert.DoesNotContain(targetSvc.CurrentEinsatz.Vermisste, person => person.Id == vermisst.Id);
            Assert.False(File.Exists(activePlanFull));
            Assert.False(File.Exists(activeFotoFull));

            // === PFAD B: Merge in archivierten Einsatz + Revert ===
            var targetArchived = new ArchivedEinsatz
            {
                Id = "arch-target-1",
                EinsatzNummer = "EXP-108",
                Einsatzort = "Klinik"
            };
            fakeArchiv.Add(targetArchived);

            var sessionArchived = await mergeSvc.CreateSessionAsync(packet, targetArchivedEinsatzId: targetArchived.Id);
            var archHistory = await mergeSvc.ApplyMergeAsync(sessionArchived);

            Assert.Single(targetArchived.GebaeudeObjekte);
            Assert.Single(targetArchived.GebaeudeEtagen);
            Assert.Single(targetArchived.GebaeudeMarker);
            Assert.Contains(targetArchived.AuditLogEntries, entry => entry.Id == auditEntry.Id);
            Assert.Contains(targetArchived.Vermisste, person => person.Id == vermisst.Id);
            Assert.Contains(vermisst.Id, targetArchived.GebaeudeMarker[0].VermissteIds);
            Assert.True(GebaeudeMedienSpeicher.TryResolveFullPath(targetArchived.GebaeudeEtagen[0].PlanImageRelativePath, out var archPlanFull) && File.Exists(archPlanFull));

            await mergeSvc.RevertMergeAsync(archHistory.MergeId, targetArchived.Id);
            Assert.Empty(targetArchived.GebaeudeObjekte);
            Assert.Empty(targetArchived.GebaeudeEtagen);
            Assert.Empty(targetArchived.GebaeudeMarker);
            Assert.DoesNotContain(targetArchived.AuditLogEntries, entry => entry.Id == auditEntry.Id);
            Assert.DoesNotContain(targetArchived.Vermisste, person => person.Id == vermisst.Id);
            Assert.False(File.Exists(archPlanFull));

            // === PFAD C: Import als neuer Archiveintrag (ArchivService.ImportPacketAsNewEinsatzAsync) ===
            var newlyImportedArchive = await realArchivService.ImportPacketAsNewEinsatzAsync(packet, "Import-Ort", "Abgeschlossen");
            newArchivIdToDelete = newlyImportedArchive.Id;

            Assert.Equal(EinsatzSzenarioType.Gebaeude, newlyImportedArchive.Szenario);
            Assert.Single(newlyImportedArchive.GebaeudeObjekte);
            Assert.Single(newlyImportedArchive.GebaeudeEtagen);
            Assert.Single(newlyImportedArchive.GebaeudeMarker);
            Assert.Contains(newlyImportedArchive.AuditLogEntries, entry => entry.Id == auditEntry.Id);
            Assert.Contains(newlyImportedArchive.Vermisste, person => person.Id == vermisst.Id);
            Assert.Contains(vermisst.Id, newlyImportedArchive.GebaeudeMarker[0].VermissteIds);

            var newArchPlanRel = newlyImportedArchive.GebaeudeEtagen[0].PlanImageRelativePath;
            var newArchFotoRel = newlyImportedArchive.GebaeudeMarker[0].Fotos[0].ImageRelativePath;
            cleanupRelPaths.Add(newArchPlanRel);
            cleanupRelPaths.Add(newArchFotoRel);

            Assert.True(GebaeudeMedienSpeicher.TryResolveFullPath(newArchPlanRel, out var p3PlanFull) && File.Exists(p3PlanFull));
            Assert.True(GebaeudeMedienSpeicher.TryResolveFullPath(newArchFotoRel, out var p3FotoFull) && File.Exists(p3FotoFull));
        }
        finally
        {
            foreach (var rel in cleanupRelPaths)
                GebaeudeMedienSpeicher.TryDeleteRelativeFile(rel);
            if (newArchivIdToDelete is not null)
                await realArchivService.DeleteAsync(newArchivIdToDelete);
        }
    }

    private sealed class SimpleDbFactory(DbContextOptions<RuntimeDbContext> options) : IDbContextFactory<RuntimeDbContext>
    {
        public RuntimeDbContext CreateDbContext() => new(options);
    }
}
