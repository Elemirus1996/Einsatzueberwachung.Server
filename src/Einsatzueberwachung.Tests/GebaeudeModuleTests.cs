using System.Net;
using System.Text;
using Einsatzueberwachung.Domain.Interfaces;
using Einsatzueberwachung.Domain.Models;
using Einsatzueberwachung.Domain.Models.Enums;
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
    public async Task MarkerLifecyle_ClearanceUndPflichtSperrgrund_UndUnveraenderbaresProtokoll()
    {
        var svc = new EinsatzService();
        var obj = await svc.EnsureDefaultGebaeudeObjektAsync("EL · Tablet 1");
        var eg = await svc.AddGebaeudeEtageAsync(obj.Id, "Erdgeschoss", 0, "EL · Tablet 1");

        // 1. In Absuche (/) platzieren -> kein Eintrag in Monitor-Notizen, aber im Gebäude-Protokoll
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

        // 5. Verschieben & Stornieren bleiben im Protokoll erhalten
        await svc.MoveGebaeudeMarkerAsync(frei.Id, 30.0, 62.0, "EL · Tablet 1");
        var deleted = await svc.RemoveGebaeudeMarkerAsync(frei.Id, "Doppelt erfasst", "EL · Tablet 1");

        Assert.True(deleted);
        Assert.Single(svc.CurrentEinsatz.GebaeudeMarker); // Nur noch S-1 aktiv
        Assert.Contains(svc.CurrentEinsatz.GebaeudeProtokoll, p => p.Aktion.Contains("verschoben"));
        Assert.Contains(svc.CurrentEinsatz.GebaeudeProtokoll, p => p.Aktion.Contains("gelöscht") && p.NeuerZustand!.Contains("Doppelt erfasst"));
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
        svc.CurrentEinsatz.Szenario = EinsatzSzenarioType.Gebaeude;
        svc.CurrentEinsatz.Einsatzort = "Altes Klinikum";
        var obj = await svc.EnsureDefaultGebaeudeObjektAsync();
        var eg = await svc.AddGebaeudeEtageAsync(obj.Id, "Erdgeschoss", 0);
        await svc.PlaceGebaeudeMarkerAsync(new GebaeudeMarker
        {
            EtageId = eg.Id,
            Typ = GebaeudeMarkerTyp.Lebendfund,
            PersonenAnzahl = 2,
            PersonenBeschreibung = "Max Beispiel, ansprechbar",
            XPercent = 42,
            YPercent = 58
        });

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
        Assert.NotEmpty(archived.GebaeudeProtokoll);

        // Löschfrist "Vermisste" entfernt Personenbeschreibung am Marker, behält aber den Marker selbst
        var jetzt = new DateTime(2026, 12, 4, 12, 0, 0);
        Loeschfristen.Anwenden(archived, [Loeschfristen.Vermisste], jetzt);
        Assert.Single(archived.GebaeudeMarker);
        Assert.Null(archived.GebaeudeMarker[0].PersonenBeschreibung);

        // Löschfrist "Notizen" entfernt Marker und Gebäude-Protokoll
        Loeschfristen.Anwenden(archived, [Loeschfristen.Notizen], jetzt);
        Assert.Empty(archived.GebaeudeMarker);
        Assert.Empty(archived.GebaeudeProtokoll);
    }

    [Fact]
    public async Task PdfExport_GebaeudeUebergabeUndHauptbericht_LiefertGueltigePdfs()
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

            // 1. Einzel-Etagen-PDF
            var singleFloorPdf = await pdfService.ExportGebaeudeBerichtToPdfBytesAsync(svc.CurrentEinsatz, eg.Id);
            Assert.True(singleFloorPdf.Length > 1500);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(singleFloorPdf, 0, 5));

            // 2. Gesamtdokument über alle Etagen inkl. Räumungsbericht
            var fullBuildingPdf = await pdfService.ExportGebaeudeBerichtToPdfBytesAsync(svc.CurrentEinsatz);
            Assert.True(fullBuildingPdf.Length > singleFloorPdf.Length);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(fullBuildingPdf, 0, 5));

            // 3. Archivierter Gesamteinsatzbericht inkl. Gebäude-Folgeseite (Quer- UND Hochformat-Plan!)
            var archived = ArchivedEinsatz.FromEinsatzData(EinsatzAbschlussService.BuildArchiveSnapshot(svc), "Suche abgeschlossen");
            var mainReportPdf = await pdfService.ExportArchivedEinsatzToPdfBytesAsync(archived, new PdfBerichtOptionen());
            Assert.True(mainReportPdf.Length > 2000);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(mainReportPdf, 0, 5));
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
        Assert.False(PublicAccess.IsPublicPath("/downloads/gebaeude-bericht.pdf"));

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
        var persistence1 = new RuntimeStatePersistenceService(factory, svc1, collar1, NullLogger<RuntimeStatePersistenceService>.Instance);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await persistence1.StartAsync(cts.Token);
        while (!persistence1.DatenbankBereit && !cts.IsCancellationRequested)
        {
            await Task.Delay(20);
        }
        await Task.Delay(50);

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

    private sealed class SimpleDbFactory(DbContextOptions<RuntimeDbContext> options) : IDbContextFactory<RuntimeDbContext>
    {
        public RuntimeDbContext CreateDbContext() => new(options);
    }
}
