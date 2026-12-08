using System.Globalization;
using System.Security;
using System.Text;
using Einsatzueberwachung.Domain.Models;
using Einsatzueberwachung.Domain.Models.Enums;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Einsatzueberwachung.Domain.Services;

/// <summary>
/// Druckoptimierter PDF-Lagekarten-Export und tabellarischer Räumungsbericht für die Gebäudesuche (#108).
/// </summary>
public partial class PdfExportService
{
    private sealed record GebaeudePdfContext(
        string Stichwort,
        string Einsatzort,
        string EinsatzNummer,
        string Vorgangsnummer,
        string Einsatzleiter,
        bool IstEinsatz,
        DateTime EinsatzDatum,
        StaffelInfo Staffel,
        IReadOnlyList<GebaeudeObjekt> Objekte,
        IReadOnlyList<GebaeudeEtage> AlleEtagen,
        IReadOnlyList<GebaeudeMarker> AlleMarker,
        Guid? NurEtageId,
        GebaeudeLayerFilter Filter);

    public async Task<byte[]> ExportGebaeudeBerichtToPdfBytesAsync(
        EinsatzData einsatzData,
        Guid? etageId = null,
        GebaeudeLayerFilter filter = GebaeudeLayerFilter.Alle)
    {
        var staffel = await ResolveStaffelInfoAsync(einsatzData);
        var ctx = new GebaeudePdfContext(
            Stichwort: einsatzData.Stichwort ?? string.Empty,
            Einsatzort: einsatzData.Einsatzort ?? string.Empty,
            EinsatzNummer: einsatzData.EinsatzNummer ?? string.Empty,
            Vorgangsnummer: einsatzData.Vorgangsnummer ?? string.Empty,
            Einsatzleiter: einsatzData.Einsatzleiter ?? string.Empty,
            IstEinsatz: einsatzData.IstEinsatz,
            EinsatzDatum: einsatzData.AlarmierungsZeit ?? einsatzData.EinsatzDatum,
            Staffel: staffel,
            Objekte: einsatzData.GebaeudeObjekte ?? new List<GebaeudeObjekt>(),
            AlleEtagen: einsatzData.GebaeudeEtagen ?? new List<GebaeudeEtage>(),
            AlleMarker: einsatzData.GebaeudeMarker ?? new List<GebaeudeMarker>(),
            NurEtageId: etageId,
            Filter: filter);

        var doc = CreateGebaeudePdfDocument(ctx);
        return await Task.Run(() =>
        {
            using var ms = new MemoryStream();
            doc.GeneratePdf(ms);
            return ms.ToArray();
        });
    }

    public async Task<byte[]> ExportArchivedGebaeudeBerichtToPdfBytesAsync(
        ArchivedEinsatz archivedEinsatz,
        Guid? etageId = null,
        GebaeudeLayerFilter filter = GebaeudeLayerFilter.Alle)
    {
        var staffel = await ResolveStaffelInfoAsync(archivedEinsatz);
        var ctx = new GebaeudePdfContext(
            Stichwort: string.Empty,
            Einsatzort: archivedEinsatz.Einsatzort ?? string.Empty,
            EinsatzNummer: archivedEinsatz.EinsatzNummer ?? string.Empty,
            Vorgangsnummer: archivedEinsatz.Vorgangsnummer ?? string.Empty,
            Einsatzleiter: archivedEinsatz.Einsatzleiter ?? string.Empty,
            IstEinsatz: archivedEinsatz.IstEinsatz,
            EinsatzDatum: archivedEinsatz.AlarmierungsZeit ?? archivedEinsatz.EinsatzDatum,
            Staffel: staffel,
            Objekte: archivedEinsatz.GebaeudeObjekte ?? new List<GebaeudeObjekt>(),
            AlleEtagen: archivedEinsatz.GebaeudeEtagen ?? new List<GebaeudeEtage>(),
            AlleMarker: archivedEinsatz.GebaeudeMarker ?? new List<GebaeudeMarker>(),
            NurEtageId: etageId,
            Filter: filter);

        var doc = CreateGebaeudePdfDocument(ctx);
        return await Task.Run(() =>
        {
            using var ms = new MemoryStream();
            doc.GeneratePdf(ms);
            return ms.ToArray();
        });
    }

    private Document CreateGebaeudePdfDocument(GebaeudePdfContext ctx)
    {
        var printTime = Now;
        var objektOrder = ctx.Objekte
            .OrderBy(o => o.SortOrder)
            .ThenBy(o => o.CreatedAt)
            .ToList();

        var objektIndex = objektOrder
            .Select((o, idx) => (o.Id, idx))
            .ToDictionary(x => x.Id, x => x.idx);
        var objektNamen = objektOrder.ToDictionary(o => o.Id, o => o.Name);

        // Etagen logisch von unten nach oben sortiert (Objekt -> SortIndex aufsteigend)
        var geordneteEtagen = ctx.AlleEtagen
            .Where(e => !ctx.NurEtageId.HasValue || e.Id == ctx.NurEtageId.Value)
            .OrderBy(e => objektIndex.GetValueOrDefault(e.ObjektId, int.MaxValue))
            .ThenBy(e => e.SortIndex)
            .ThenBy(e => e.CreatedAt)
            .ToList();

        var sichtbareMarker = ctx.AlleMarker
            .Where(m => (!ctx.NurEtageId.HasValue || m.EtageId == ctx.NurEtageId.Value)
                && m.Typ.MatchesFilter(ctx.Filter))
            .ToList();

        var gesamtStatistik = GebaeudeStatistik.BerechneGesamt(sichtbareMarker);
        var alleEtagenStatistik = GebaeudeStatistik.BerechneGesamt(
            ctx.AlleMarker.Where(m => m.Typ.MatchesFilter(ctx.Filter)));

        return Document.Create(container =>
        {
            // 1. Je ausgewählter Etage eine eigene druckoptimierte A4-Querformat-Lagekartenseite mit Seitenrand-Legende
            foreach (var etage in geordneteEtagen)
            {
                var objName = objektNamen.GetValueOrDefault(etage.ObjektId, "Hauptgebäude");
                var etagenMarker = sichtbareMarker.Where(m => m.EtageId == etage.Id).ToList();
                var planBytes = TryReadGebaeudeFileBytes(etage.PlanImageRelativePath);

                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(1.1f, Unit.Centimetre);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontSize(9).FontColor(BerichtTinte));

                    page.Header().PaddingBottom(6).Element(h =>
                        ComposeGebaeudePdfHeader(h, ctx, $"{objName} — {etage.Name}", printTime));

                    page.Content().Row(row =>
                    {
                        // Hauptfläche: Lageplan + vektorscharfe Marker
                        row.RelativeItem().Border(1).BorderColor(BerichtLinie).Padding(4).Element(mapBox =>
                        {
                            if (planBytes is not null && etage.PlanWidthPx > 0 && etage.PlanHeightPx > 0)
                            {
                                var ratio = Math.Clamp((float)etage.PlanWidthPx / etage.PlanHeightPx, 0.25f, 4.0f);
                                var svgW = 1000f * ratio;
                                const float svgH = 1000f;
                                var overlaySvg = BuildGebaeudePlanOverlaySvg(svgW, svgH, etagenMarker);

                                mapBox.AlignCenter().AlignMiddle().AspectRatio(ratio, AspectRatioOption.FitArea).Layers(layers =>
                                {
                                    layers.PrimaryLayer().Image(planBytes).FitArea();
                                    layers.Layer().Svg(overlaySvg);
                                });
                            }
                            else
                            {
                                mapBox.AlignCenter().AlignMiddle().Padding(24)
                                    .Text($"Für die Ebene „{etage.Name}“ wurde kein Bild-Lageplan hinterlegt ({etagenMarker.Count} Marker erfasst).")
                                    .FontColor(BerichtGrau);
                            }
                        });

                        row.ConstantItem(10);

                        // Seitenrand-Legende mit Symbolerklärung und Summenwerten (Abschnitt 6.2)
                        row.ConstantItem(182).Border(1).BorderColor(BerichtLinie).Background("#FAFBFD").Padding(7)
                            .Element(leg => ComposeGebaeudeSeitenLegende(leg, etagenMarker, alleEtagenStatistik, ctx.Filter));
                    });

                    page.Footer().PaddingTop(4).Element(f => ComposeGebaeudePdfFooter(f, printTime));
                });
            }

            // 2. Tabellarischer Räumungsbericht (Übergabedokument für Polizei / Feuerwehr / TEL)
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(1.2f, Unit.Centimetre);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(9).FontColor(BerichtTinte));

                var scopeTitle = ctx.NurEtageId.HasValue && geordneteEtagen.Count == 1
                    ? $"Tabellarischer Räumungsbericht — {geordneteEtagen[0].Name}"
                    : "Tabellarischer Räumungsbericht — Gesamtobjekt";

                page.Header().PaddingBottom(8).Element(h =>
                    ComposeGebaeudePdfHeader(h, ctx, scopeTitle, printTime));

                page.Content().Column(col =>
                {
                    col.Item().Element(c => ComposeGebaeudeSummenLeiste(c, gesamtStatistik));

                    var etageSortMap = ctx.AlleEtagen.ToDictionary(e => e.Id, e => e.SortIndex);
                    var etageNameMap = ctx.AlleEtagen.ToDictionary(e => e.Id, e => e.Name);

                    var sortierteMarker = sichtbareMarker
                        .OrderBy(m => objektIndex.GetValueOrDefault(m.ObjektId, int.MaxValue))
                        .ThenBy(m => etageSortMap.GetValueOrDefault(m.EtageId, 0))
                        .ThenBy(m => (int)m.Typ)
                        .ThenBy(m => m.CreatedAt)
                        .ToList();

                    col.Item().PaddingTop(10).Element(c =>
                        ComposeGebaeudeRaeumungsTabelle(c, sortierteMarker, objektNamen, etageNameMap));

                    // Eingebettete Vor-Ort-Fotos (falls vorhanden)
                    var fotosMitBezug = sortierteMarker
                        .SelectMany(m => (m.Fotos ?? []).Select(f => (Marker: m, Foto: f, Bytes: TryReadGebaeudeFileBytes(f.ImageRelativePath))))
                        .Where(x => x.Bytes is not null)
                        .ToList();

                    if (fotosMitBezug.Count > 0)
                    {
                        col.Item().PaddingTop(12).EnsureSpace(130).Column(fotoCol =>
                        {
                            fotoCol.Item().PaddingBottom(4).BorderBottom(1).BorderColor(BerichtTinte)
                                .Text($"VOR-ORT-AUFNAHMEN ({fotosMitBezug.Count})").FontSize(9.5f).Bold();

                            foreach (var gruppe in fotosMitBezug.Chunk(3))
                            {
                                fotoCol.Item().PaddingTop(6).Row(r =>
                                {
                                    for (int i = 0; i < 3; i++)
                                    {
                                        if (i > 0) r.ConstantItem(8);
                                        if (i < gruppe.Length)
                                        {
                                            var item = gruppe[i];
                                            var etName = etageNameMap.GetValueOrDefault(item.Marker.EtageId, "—");
                                            r.RelativeItem().Border(1).BorderColor(BerichtLinie).Padding(4).Column(fc =>
                                            {
                                                fc.Item().Height(115).AlignCenter().AlignMiddle().Image(item.Bytes!).FitArea();
                                                fc.Item().PaddingTop(3).Text($"{item.Marker.DisplayId} · {etName} · {item.Foto.UploadedAt:dd.MM. HH:mm}")
                                                    .FontSize(7.5f).Bold();
                                                if (!string.IsNullOrWhiteSpace(item.Marker.RaumBezeichnung))
                                                    fc.Item().Text(item.Marker.RaumBezeichnung!).FontSize(7.5f).FontColor(BerichtGrau);
                                            });
                                        }
                                        else
                                        {
                                            r.RelativeItem();
                                        }
                                    }
                                });
                            }
                        });
                    }

                    // Formale Übergabe-Unterschriften (Polizei / Feuerwehr / TEL)
                    col.Item().PaddingTop(18).EnsureSpace(65).Row(sig =>
                    {
                        sig.RelativeItem().BorderTop(1).BorderColor(BerichtLinie).PaddingTop(4)
                            .Text($"Übergeben durch Einsatzleitung Rettungshundestaffel ({Leer(ctx.Einsatzleiter)})")
                            .FontSize(8).FontColor(BerichtGrau);
                        sig.ConstantItem(32);
                        sig.RelativeItem().BorderTop(1).BorderColor(BerichtLinie).PaddingTop(4)
                            .Text("Übernommen durch Polizei / Feuerwehr / Technische Einsatzleitung (Name, Einheit, Uhrzeit)")
                            .FontSize(8).FontColor(BerichtGrau);
                    });
                });

                page.Footer().PaddingTop(4).Element(f => ComposeGebaeudePdfFooter(f, printTime));
            });
        });
    }

    private void ComposeGebaeudePdfHeader(IContainer container, GebaeudePdfContext ctx, string untertitel, DateTime printTime)
    {
        var stichwortText = !string.IsNullOrWhiteSpace(ctx.Stichwort)
            ? ctx.Stichwort
            : (!string.IsNullOrWhiteSpace(ctx.Einsatzort) ? ctx.Einsatzort : "Gebäudesuche");

        container.BorderTop(3).BorderColor(ctx.IstEinsatz ? BerichtRot : BerichtTinte).PaddingTop(5).BorderBottom(1).BorderColor(BerichtLinie).PaddingBottom(5).Row(row =>
        {
            row.RelativeItem().Column(c =>
            {
                c.Item().Text($"GEBÄUDE-LAGEKARTE & CLEARANCE · {untertitel}")
                    .FontSize(12).Bold().FontColor(BerichtTinte);
                c.Item().PaddingTop(2).Text(txt =>
                {
                    txt.DefaultTextStyle(s => s.FontSize(8.5f));
                    txt.Span("Stichwort: ").FontColor(BerichtGrau);
                    txt.Span(stichwortText).Bold();
                    if (!string.IsNullOrWhiteSpace(ctx.Einsatzort))
                    {
                        txt.Span("   |   Ort: ").FontColor(BerichtGrau);
                        txt.Span(ctx.Einsatzort);
                    }
                    if (!string.IsNullOrWhiteSpace(ctx.EinsatzNummer))
                    {
                        txt.Span("   |   Einsatz-Nr.: ").FontColor(BerichtGrau);
                        txt.Span(ctx.EinsatzNummer).Bold();
                    }
                    if (!string.IsNullOrWhiteSpace(ctx.Vorgangsnummer))
                    {
                        txt.Span("   |   Polizei: ").FontColor(BerichtGrau);
                        txt.Span(ctx.Vorgangsnummer);
                    }
                });
            });

            row.ConstantItem(220).AlignRight().Column(c =>
            {
                if (!string.IsNullOrWhiteSpace(ctx.Staffel.Name))
                    c.Item().AlignRight().Text(ctx.Staffel.Name).FontSize(8.5f).Bold();
                c.Item().AlignRight().Text($"Einsatzleiter: {Leer(ctx.Einsatzleiter)}").FontSize(8.5f);
                c.Item().AlignRight().Text($"Ausdruck: {printTime:dd.MM.yyyy HH:mm} Uhr").FontSize(8f).FontColor(BerichtGrau);
            });

            if (TryLoadLogoBytes(ctx.Staffel.LogoPath, out var logo))
                row.ConstantItem(46).PaddingLeft(8).AlignRight().Height(34).Image(logo).FitArea();
        });
    }

    private void ComposeGebaeudePdfFooter(IContainer container, DateTime printTime)
    {
        container.BorderTop(1).BorderColor(BerichtLinie).PaddingTop(3).Row(row =>
        {
            row.RelativeItem().AlignMiddle().Text(txt =>
            {
                txt.DefaultTextStyle(s => s.FontSize(7.5f).FontColor(BerichtGrau));
                txt.Span($"Übergabedokument Gebäudesuche · Stand {printTime:dd.MM.yyyy HH:mm:ss} · Seite ");
                txt.CurrentPageNumber();
                txt.Span(" von ");
                txt.TotalPages();
            });
            row.ConstantItem(78).Element(ComposeFussLogo);
        });
    }

    private static void ComposeGebaeudeSeitenLegende(
        IContainer container,
        IReadOnlyCollection<GebaeudeMarker> etagenMarker,
        GebaeudeLageStatistik gesamt,
        GebaeudeLayerFilter filter)
    {
        var etagenStat = GebaeudeStatistik.BerechneGesamt(etagenMarker);

        container.Column(col =>
        {
            col.Item().Text("LEGENDE & SUMMEN").FontSize(8.5f).Bold().LetterSpacing(0.04f).FontColor(BerichtTinte);
            if (filter != GebaeudeLayerFilter.Alle)
            {
                col.Item().PaddingTop(1).Text($"Filter: {filter.GetDisplayName()}").FontSize(7f).FontColor(BerichtRot);
            }

            col.Item().PaddingTop(4).Table(t =>
            {
                t.ColumnsDefinition(c =>
                {
                    c.ConstantColumn(18);
                    c.RelativeColumn();
                    c.ConstantColumn(24);
                });

                foreach (var typ in GebaeudeEnumExtensions.AlleMarkerTypen)
                {
                    var countOnFloor = etagenMarker.Count(m => m.Typ == typ);
                    t.Cell().PaddingVertical(2).AlignMiddle().Height(14).Width(14).Svg(BuildSingleStampLegendSvg(typ));
                    t.Cell().PaddingVertical(2).PaddingLeft(3).AlignMiddle().Text(typ.GetDisplayName()).FontSize(7.5f);
                    t.Cell().PaddingVertical(2).AlignRight().AlignMiddle().Text(countOnFloor.ToString(CultureInfo.InvariantCulture))
                        .FontSize(7.5f).Bold();
                }
            });

            col.Item().PaddingTop(6).BorderTop(1).BorderColor(BerichtLinie).PaddingTop(5)
                .Text("EBENEN-BILANZ").FontSize(7.5f).Bold().FontColor(BerichtGrau);

            ComposeKeyValCompact(col, "Bereiche erfasst", etagenStat.BereicheGesamt.ToString());
            ComposeKeyValCompact(col, "In Absuche (/)", etagenStat.InAbsuche.ToString());
            ComposeKeyValCompact(col, "Abgesucht / Frei (X)", etagenStat.AbgesuchtFrei.ToString());
            ComposeKeyValCompact(col, "Gesperrt (X rot)", etagenStat.Gesperrt.ToString());
            ComposeKeyValCompact(col, "Lebendfunde (Pers.)", etagenStat.LebendfundPersonen.ToString());
            ComposeKeyValCompact(col, "Totfunde (Pers.)", etagenStat.TotfundPersonen.ToString());
            ComposeKeyValCompact(col, "Aktive Gefahren (!)", etagenStat.AktiveGefahren.ToString());

            col.Item().PaddingTop(6).BorderTop(1).BorderColor(BerichtLinie).PaddingTop(5)
                .Text("GESAMT (ALLE ETAGEN)").FontSize(7.5f).Bold().FontColor(BerichtGrau);

            ComposeKeyValCompact(col, "Bereiche gesamt", gesamt.BereicheGesamt.ToString());
            ComposeKeyValCompact(col, "Frei / Gesperrt", $"{gesamt.AbgesuchtFrei} / {gesamt.Gesperrt}");
            ComposeKeyValCompact(col, "Lebend / Tot (Pers.)", $"{gesamt.LebendfundPersonen} / {gesamt.TotfundPersonen}");
            ComposeKeyValCompact(col, "Aktive Gefahren", gesamt.AktiveGefahren.ToString());
        });
    }

    private static void ComposeKeyValCompact(ColumnDescriptor col, string label, string val)
    {
        col.Item().PaddingVertical(1).Row(r =>
        {
            r.RelativeItem().Text(label).FontSize(7.5f).FontColor(BerichtGrau);
            r.AutoItem().Text(val).FontSize(7.5f).Bold();
        });
    }

    private static void ComposeGebaeudeSummenLeiste(IContainer container, GebaeudeLageStatistik s)
    {
        var zellen = new (string Titel, string Wert)[]
        {
            ("Bereiche gesamt", s.BereicheGesamt.ToString()),
            ("In Absuche (/)", s.InAbsuche.ToString()),
            ("Abgesucht / Frei (X)", s.AbgesuchtFrei.ToString()),
            ("Gesperrt (X rot)", s.Gesperrt.ToString()),
            ("Nachsuche (?)", s.NachsucheErforderlich.ToString()),
            ("Lebendfunde (Pers.)", s.LebendfundPersonen.ToString()),
            ("Totfunde (Pers.)", s.TotfundPersonen.ToString()),
            ("Aktive Gefahren (!)", s.AktiveGefahren.ToString())
        };

        container.Border(1).BorderColor(BerichtLinie).Background(BerichtFlaeche).Row(row =>
        {
            for (int i = 0; i < zellen.Length; i++)
            {
                var cell = row.RelativeItem();
                if (i < zellen.Length - 1)
                    cell = cell.BorderRight(1).BorderColor(BerichtLinie);
                cell.PaddingVertical(4).PaddingHorizontal(6).Column(c =>
                {
                    c.Item().Text(zellen[i].Titel.ToUpperInvariant()).FontSize(6.5f).FontColor(BerichtGrau);
                    c.Item().Text(zellen[i].Wert).FontSize(10.5f).Bold();
                });
            }
        });
    }

    private static void ComposeGebaeudeRaeumungsTabelle(
        IContainer container,
        IReadOnlyList<GebaeudeMarker> markerListe,
        IReadOnlyDictionary<Guid, string> objektNamen,
        IReadOnlyDictionary<Guid, string> etageNamen)
    {
        if (markerListe.Count == 0)
        {
            container.PaddingVertical(8).Text("Keine Marker für diese Auswahl erfasst.").FontColor(BerichtGrau);
            return;
        }

        container.Table(t =>
        {
            t.ColumnsDefinition(c =>
            {
                c.ConstantColumn(46);    // ID
                c.RelativeColumn(1.4f);  // Objekt / Etage / Raum
                c.RelativeColumn(1.1f);  // Stempeltyp
                c.RelativeColumn(1.0f);  // Team
                c.RelativeColumn(2.4f);  // Details / Sperrgrund / Personen / Notiz
                c.ConstantColumn(74);    // Zeitstempel
            });

            BerichtKopfzeile(t, "ID", "Etage / Bereich", "Stempel / Status", "Suchtrupp", "Feststellung / Details", "Zeitpunkt");

            foreach (var m in markerListe)
            {
                var objName = objektNamen.GetValueOrDefault(m.ObjektId, "");
                var etName = etageNamen.GetValueOrDefault(m.EtageId, "—");
                var standort = objektNamen.Count > 1 && !string.IsNullOrWhiteSpace(objName)
                    ? $"{objName} · {etName}"
                    : etName;
                if (!string.IsNullOrWhiteSpace(m.RaumBezeichnung))
                    standort += $" ({m.RaumBezeichnung})";

                BerichtZeile(
                    t,
                    m.DisplayId,
                    standort,
                    $"{m.Typ.GetKurzSymbol()} {m.Typ.GetDisplayName()}",
                    Leer(m.AssignedTeamName),
                    FormatMarkerBerichtDetails(m),
                    m.CreatedAt.ToString("dd.MM. HH:mm"));
            }
        });
    }

    private static string FormatMarkerBerichtDetails(GebaeudeMarker m)
    {
        var parts = new List<string>();
        if (m.Typ == GebaeudeMarkerTyp.Gesperrt && !string.IsNullOrWhiteSpace(m.Sperrgrund))
            parts.Add($"Sperrgrund: {NotizText(m.Sperrgrund, m.CreatedAt)}");

        if (m.Typ is GebaeudeMarkerTyp.Lebendfund or GebaeudeMarkerTyp.Totfund)
        {
            var pers = $"Anzahl: {Math.Max(1, m.PersonenAnzahl)}";
            if (m.PersonenZustand.HasValue)
                pers += $", Zustand: {m.PersonenZustand.Value.GetDisplayName()}";
            if (m.SichtungsZeitpunkt.HasValue)
                pers += $", Sichtung: {m.SichtungsZeitpunkt.Value:HH:mm}";
            parts.Add(pers);
            if (!string.IsNullOrWhiteSpace(m.PersonenBeschreibung))
                parts.Add(NotizText(m.PersonenBeschreibung, m.CreatedAt));
        }

        if (m.Typ == GebaeudeMarkerTyp.K9Anzeige && !string.IsNullOrWhiteSpace(m.AnzeigeVerhalten))
            parts.Add($"Verhalten: {NotizText(m.AnzeigeVerhalten, m.CreatedAt)}");

        if (m.Typ == GebaeudeMarkerTyp.AkuteGefahr)
            parts.Add(m.IstGefahrGeloest ? "Gefahr behoben/gesichert" : "AKUT AKTIV");

        if (!string.IsNullOrWhiteSpace(m.Bemerkung))
            parts.Add(NotizText(m.Bemerkung, m.CreatedAt));

        if (m.Fotos is { Count: > 0 })
            parts.Add($"{m.Fotos.Count} Foto(s)");

        return parts.Count == 0 ? "–" : string.Join(" · ", parts);
    }

    /// <summary>
    /// Einbindung der Gebäudesuche in die Folgeseiten des Haupt-Einsatzberichts (Archiv & Abschluss).
    /// </summary>
    private static void ComposeBerichtGebaeude(ColumnDescriptor col, ArchivedEinsatz einsatz)
    {
        var etagen = einsatz.GebaeudeEtagen ?? new List<GebaeudeEtage>();
        var marker = einsatz.GebaeudeMarker ?? new List<GebaeudeMarker>();
        if (etagen.Count == 0 && marker.Count == 0)
            return;

        var objekte = (einsatz.GebaeudeObjekte ?? new List<GebaeudeObjekt>())
            .OrderBy(o => o.SortOrder)
            .ThenBy(o => o.CreatedAt)
            .ToList();
        var objektIndex = objekte.Select((o, idx) => (o.Id, idx)).ToDictionary(x => x.Id, x => x.idx);
        var objektNamen = objekte.ToDictionary(o => o.Id, o => o.Name);
        var etageSort = etagen.ToDictionary(e => e.Id, e => e.SortIndex);
        var etageNamen = etagen.ToDictionary(e => e.Id, e => e.Name);

        BerichtUeberschrift(col, "Gebäudesuche & Clearance-Übersicht");
        var stat = GebaeudeStatistik.BerechneGesamt(marker);
        col.Item().PaddingBottom(6).Element(c => ComposeGebaeudeSummenLeiste(c, stat));

        foreach (var etage in etagen
            .Where(e => e.HatPlan)
            .OrderBy(e => objektIndex.GetValueOrDefault(e.ObjektId, int.MaxValue))
            .ThenBy(e => e.SortIndex))
        {
            var planBytes = TryReadGebaeudeFileBytes(etage.PlanImageRelativePath);
            if (planBytes is null || etage.PlanWidthPx <= 0 || etage.PlanHeightPx <= 0)
                continue;

            var etagenMarker = marker.Where(m => m.EtageId == etage.Id).ToList();
            var objName = objektNamen.GetValueOrDefault(etage.ObjektId, "");
            var titel = objekte.Count > 1 && !string.IsNullOrWhiteSpace(objName) ? $"{objName} — {etage.Name}" : etage.Name;

            var ratio = Math.Clamp((float)etage.PlanWidthPx / etage.PlanHeightPx, 0.35f, 3.5f);
            var svgW = 1000f * ratio;
            const float svgH = 1000f;

            col.Item().PaddingTop(6).EnsureSpace(260).Column(ec =>
            {
                ec.Item().PaddingBottom(2).Text($"{titel} ({etagenMarker.Count} Marker)").FontSize(9).Bold();
                ec.Item().Height(230).Border(1).BorderColor(BerichtLinie).Padding(2)
                    .AlignCenter().AlignMiddle().AspectRatio(ratio, AspectRatioOption.FitArea).Layers(layers =>
                    {
                        layers.PrimaryLayer().Image(planBytes).FitArea();
                        layers.Layer().Svg(BuildGebaeudePlanOverlaySvg(svgW, svgH, etagenMarker));
                    });
            });
        }

        if (marker.Count > 0)
        {
            var sortiert = marker
                .OrderBy(m => objektIndex.GetValueOrDefault(m.ObjektId, int.MaxValue))
                .ThenBy(m => etageSort.GetValueOrDefault(m.EtageId, 0))
                .ThenBy(m => (int)m.Typ)
                .ThenBy(m => m.CreatedAt)
                .ToList();

            col.Item().PaddingTop(8).Element(c => ComposeGebaeudeRaeumungsTabelle(c, sortiert, objektNamen, etageNamen));
        }
    }

    /// <summary>
    /// Einbindung der Gebäudesuche in den laufenden Einsatzbericht (<see cref="CreateEinsatzDocument"/>).
    /// </summary>
    private void ComposeActiveGebaeudeSection(IContainer container, EinsatzData einsatzData)
    {
        var etagen = einsatzData.GebaeudeEtagen ?? new List<GebaeudeEtage>();
        var marker = einsatzData.GebaeudeMarker ?? new List<GebaeudeMarker>();
        if (etagen.Count == 0 && marker.Count == 0)
            return;

        var objekte = (einsatzData.GebaeudeObjekte ?? new List<GebaeudeObjekt>())
            .OrderBy(o => o.SortOrder)
            .ToList();
        var objektIndex = objekte.Select((o, idx) => (o.Id, idx)).ToDictionary(x => x.Id, x => x.idx);
        var objektNamen = objekte.ToDictionary(o => o.Id, o => o.Name);
        var etageSort = etagen.ToDictionary(e => e.Id, e => e.SortIndex);
        var etageNamen = etagen.ToDictionary(e => e.Id, e => e.Name);

        container.Column(col =>
        {
            col.Item().Element(c => ComposeSectionHeader(c, $"Gebäudesuche ({etagen.Count} Etagen, {marker.Count} Marker)"));
            col.Item().PaddingTop(8).Element(c => ComposeGebaeudeSummenLeiste(c, GebaeudeStatistik.BerechneGesamt(marker)));

            if (marker.Count > 0)
            {
                var sortiert = marker
                    .OrderBy(m => objektIndex.GetValueOrDefault(m.ObjektId, int.MaxValue))
                    .ThenBy(m => etageSort.GetValueOrDefault(m.EtageId, 0))
                    .ThenBy(m => (int)m.Typ)
                    .ThenBy(m => m.CreatedAt)
                    .ToList();

                col.Item().PaddingTop(8).Element(c => ComposeGebaeudeRaeumungsTabelle(c, sortiert, objektNamen, etageNamen));
            }
        });
    }

    internal static string BuildGebaeudePlanOverlaySvg(float width, float height, IEnumerable<GebaeudeMarker> markers)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append(string.Format(inv, "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {0:F1} {1:F1}\">", width, height));

        // Symbolgröße relativ zur kürzeren Planseite (gut lesbar auf A4)
        var r = Math.Clamp(Math.Min(width, height) * 0.022f, 12f, 24f);

        foreach (var m in markers)
        {
            var cx = (float)(Math.Clamp(m.XPercent, 0, 100) / 100.0 * width);
            var cy = (float)(Math.Clamp(m.YPercent, 0, 100) / 100.0 * height);

            AppendSvgStamp(sb, m.Typ, m.IstGefahrGeloest, m.PersonenAnzahl, cx, cy, r);

            if (!string.IsNullOrWhiteSpace(m.DisplayId))
            {
                var label = XmlEsc(m.DisplayId);
                var boxW = Math.Max(r * 2.1f, m.DisplayId.Length * (r * 0.58f) + 8f);
                var boxH = r * 0.95f;
                var boxX = Math.Clamp(cx - boxW / 2f, 2f, Math.Max(2f, width - boxW - 2f));
                var boxY = cy + r + 3f;
                if (boxY + boxH > height - 2f)
                    boxY = Math.Max(2f, cy - r - boxH - 3f);

                sb.Append(string.Format(
                    inv,
                    "<rect x=\"{0:F1}\" y=\"{1:F1}\" width=\"{2:F1}\" height=\"{3:F1}\" rx=\"3\" fill=\"#FFFFFF\" stroke=\"#1C2430\" stroke-width=\"1.2\"/>",
                    boxX, boxY, boxW, boxH));
                sb.Append(string.Format(
                    inv,
                    "<text x=\"{0:F1}\" y=\"{1:F1}\" text-anchor=\"middle\" fill=\"#1C2430\" font-size=\"{2:F1}\" font-weight=\"bold\" font-family=\"sans-serif\">{3}</text>",
                    boxX + boxW / 2f, boxY + boxH * 0.76f, r * 0.68f, label));
            }
        }

        sb.Append("</svg>");
        return sb.ToString();
    }

    private static string BuildSingleStampLegendSvg(GebaeudeMarkerTyp typ)
    {
        var sb = new StringBuilder();
        sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 36 36\">");
        AppendSvgStamp(sb, typ, solved: false, personenAnzahl: 1, cx: 18f, cy: 18f, r: 14f);
        sb.Append("</svg>");
        return sb.ToString();
    }

    private static void AppendSvgStamp(StringBuilder sb, GebaeudeMarkerTyp typ, bool solved, int personenAnzahl, float cx, float cy, float r)
    {
        var inv = CultureInfo.InvariantCulture;
        var strokeW = Math.Max(1.8f, r * 0.16f);

        switch (typ)
        {
            case GebaeudeMarkerTyp.InAbsuche:
                sb.Append(string.Format(inv,
                    "<rect x=\"{0:F1}\" y=\"{1:F1}\" width=\"{2:F1}\" height=\"{2:F1}\" rx=\"{3:F1}\" fill=\"#D97706\" stroke=\"#FFFFFF\" stroke-width=\"{4:F1}\"/>" +
                    "<line x1=\"{5:F1}\" y1=\"{6:F1}\" x2=\"{7:F1}\" y2=\"{8:F1}\" stroke=\"#FFFFFF\" stroke-width=\"{9:F1}\" stroke-linecap=\"round\"/>",
                    cx - r, cy - r, r * 2, r * 0.35f, strokeW,
                    cx - r * 0.45f, cy + r * 0.52f, cx + r * 0.45f, cy - r * 0.52f, r * 0.28f));
                break;

            case GebaeudeMarkerTyp.AbgesuchtFrei:
                sb.Append(string.Format(inv,
                    "<rect x=\"{0:F1}\" y=\"{1:F1}\" width=\"{2:F1}\" height=\"{2:F1}\" rx=\"{3:F1}\" fill=\"#1E8E3E\" stroke=\"#FFFFFF\" stroke-width=\"{4:F1}\"/>" +
                    "<line x1=\"{5:F1}\" y1=\"{6:F1}\" x2=\"{7:F1}\" y2=\"{8:F1}\" stroke=\"#FFFFFF\" stroke-width=\"{9:F1}\" stroke-linecap=\"round\"/>" +
                    "<line x1=\"{7:F1}\" y1=\"{6:F1}\" x2=\"{5:F1}\" y2=\"{8:F1}\" stroke=\"#FFFFFF\" stroke-width=\"{9:F1}\" stroke-linecap=\"round\"/>",
                    cx - r, cy - r, r * 2, r * 0.35f, strokeW,
                    cx - r * 0.45f, cy - r * 0.45f, cx + r * 0.45f, cy + r * 0.45f, r * 0.26f));
                break;

            case GebaeudeMarkerTyp.Gesperrt:
            {
                var d = r * 0.42f;
                sb.Append(string.Format(inv,
                    "<polygon points=\"{0:F1},{1:F1} {2:F1},{1:F1} {3:F1},{4:F1} {3:F1},{5:F1} {2:F1},{6:F1} {0:F1},{6:F1} {7:F1},{5:F1} {7:F1},{4:F1}\" fill=\"#C92A2A\" stroke=\"#FFFFFF\" stroke-width=\"{8:F1}\"/>" +
                    "<line x1=\"{9:F1}\" y1=\"{10:F1}\" x2=\"{11:F1}\" y2=\"{12:F1}\" stroke=\"#FFFFFF\" stroke-width=\"{13:F1}\" stroke-linecap=\"round\"/>" +
                    "<line x1=\"{11:F1}\" y1=\"{10:F1}\" x2=\"{9:F1}\" y2=\"{12:F1}\" stroke=\"#FFFFFF\" stroke-width=\"{13:F1}\" stroke-linecap=\"round\"/>",
                    cx - d, cy - r, cx + d, cx + r, cy - d, cy + d, cy + r, cx - r, strokeW,
                    cx - r * 0.42f, cy - r * 0.42f, cx + r * 0.42f, cy + r * 0.42f, r * 0.26f));
                break;
            }

            case GebaeudeMarkerTyp.NachsucheErforderlich:
                sb.Append(string.Format(inv,
                    "<polygon points=\"{0:F1},{1:F1} {2:F1},{3:F1} {0:F1},{4:F1} {5:F1},{3:F1}\" fill=\"#E67700\" stroke=\"#FFFFFF\" stroke-width=\"{6:F1}\"/>" +
                    "<text x=\"{0:F1}\" y=\"{7:F1}\" text-anchor=\"middle\" fill=\"#FFFFFF\" font-size=\"{8:F1}\" font-weight=\"bold\" font-family=\"sans-serif\">?</text>",
                    cx, cy - r * 1.1f, cx + r * 1.1f, cy, cy + r * 1.1f, cx - r * 1.1f, strokeW,
                    cy + r * 0.38f, r * 1.1f));
                break;

            case GebaeudeMarkerTyp.Lebendfund:
            {
                var txt = personenAnzahl > 1 ? $"L{personenAnzahl}" : "L";
                sb.Append(string.Format(inv,
                    "<circle cx=\"{0:F1}\" cy=\"{1:F1}\" r=\"{2:F1}\" fill=\"#0CA678\" stroke=\"#FFFFFF\" stroke-width=\"{3:F1}\"/>" +
                    "<text x=\"{0:F1}\" y=\"{4:F1}\" text-anchor=\"middle\" fill=\"#FFFFFF\" font-size=\"{5:F1}\" font-weight=\"bold\" font-family=\"sans-serif\">{6}</text>",
                    cx, cy, r, strokeW, cy + r * 0.36f, txt.Length > 1 ? r * 0.85f : r * 1.05f, XmlEsc(txt)));
                break;
            }

            case GebaeudeMarkerTyp.Totfund:
            {
                var txt = personenAnzahl > 1 ? $"D{personenAnzahl}" : "D";
                sb.Append(string.Format(inv,
                    "<circle cx=\"{0:F1}\" cy=\"{1:F1}\" r=\"{2:F1}\" fill=\"#181B20\" stroke=\"#FFFFFF\" stroke-width=\"{3:F1}\"/>" +
                    "<text x=\"{0:F1}\" y=\"{4:F1}\" text-anchor=\"middle\" fill=\"#FFFFFF\" font-size=\"{5:F1}\" font-weight=\"bold\" font-family=\"sans-serif\">{6}</text>",
                    cx, cy, r, strokeW, cy + r * 0.36f, txt.Length > 1 ? r * 0.85f : r * 1.05f, XmlEsc(txt)));
                break;
            }

            case GebaeudeMarkerTyp.SpurGegenstand:
                sb.Append(string.Format(inv,
                    "<circle cx=\"{0:F1}\" cy=\"{1:F1}\" r=\"{2:F1}\" fill=\"#1C7ED6\" stroke=\"#FFFFFF\" stroke-width=\"{3:F1}\"/>" +
                    "<text x=\"{0:F1}\" y=\"{4:F1}\" text-anchor=\"middle\" fill=\"#FFFFFF\" font-size=\"{5:F1}\" font-weight=\"bold\" font-family=\"sans-serif\">SP</text>",
                    cx, cy, r, strokeW, cy + r * 0.34f, r * 0.85f));
                break;

            case GebaeudeMarkerTyp.K9Anzeige:
                sb.Append(string.Format(inv,
                    "<circle cx=\"{0:F1}\" cy=\"{1:F1}\" r=\"{2:F1}\" fill=\"#7048E8\" stroke=\"#FFFFFF\" stroke-width=\"{3:F1}\"/>" +
                    "<text x=\"{0:F1}\" y=\"{4:F1}\" text-anchor=\"middle\" fill=\"#FFFFFF\" font-size=\"{5:F1}\" font-weight=\"bold\" font-family=\"sans-serif\">K9</text>",
                    cx, cy, r, strokeW, cy + r * 0.34f, r * 0.85f));
                break;

            case GebaeudeMarkerTyp.WitterungLuftzug:
                sb.Append(string.Format(inv,
                    "<circle cx=\"{0:F1}\" cy=\"{1:F1}\" r=\"{2:F1}\" fill=\"#0C8599\" stroke=\"#FFFFFF\" stroke-width=\"{3:F1}\"/>" +
                    "<text x=\"{0:F1}\" y=\"{4:F1}\" text-anchor=\"middle\" fill=\"#FFFFFF\" font-size=\"{5:F1}\" font-weight=\"bold\" font-family=\"sans-serif\">W</text>",
                    cx, cy, r, strokeW, cy + r * 0.34f, r * 0.92f));
                break;

            case GebaeudeMarkerTyp.AkuteGefahr:
                sb.Append(string.Format(inv,
                    "<polygon points=\"{0:F1},{1:F1} {2:F1},{3:F1} {4:F1},{3:F1}\" fill=\"{5}\" stroke=\"#FFFFFF\" stroke-width=\"{6:F1}\"/>" +
                    "<text x=\"{0:F1}\" y=\"{7:F1}\" text-anchor=\"middle\" fill=\"#FFFFFF\" font-size=\"{8:F1}\" font-weight=\"bold\" font-family=\"sans-serif\">{9}</text>",
                    cx, cy - r * 1.05f, cx + r * 1.1f, cy + r * 0.95f, cx - r * 1.1f,
                    solved ? "#5C6470" : "#E03131",
                    strokeW, cy + r * 0.72f, r * 1.05f, solved ? "OK" : "!"));
                break;
        }
    }

    private static string XmlEsc(string? raw) => SecurityElement.Escape(raw ?? string.Empty) ?? string.Empty;

    private static byte[]? TryReadGebaeudeFileBytes(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            return null;

        try
        {
            var dataDir = Path.GetFullPath(AppPathResolver.GetDataDirectory());
            var gebaeudeRoot = Path.GetFullPath(AppPathResolver.GetGebaeudeDirectory());
            if (!gebaeudeRoot.EndsWith(Path.DirectorySeparatorChar))
                gebaeudeRoot += Path.DirectorySeparatorChar;

            var normalized = relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
            var fullPath = Path.GetFullPath(Path.Combine(dataDir, normalized));
            if (!fullPath.StartsWith(gebaeudeRoot, StringComparison.Ordinal) || !File.Exists(fullPath))
                return null;

            return File.ReadAllBytes(fullPath);
        }
        catch
        {
            return null;
        }
    }
}
