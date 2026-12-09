using System;
using System.Collections.Generic;
using System.Linq;
using Einsatzueberwachung.Domain.Interfaces;
using Einsatzueberwachung.Domain.Models.Enums;
using Einsatzueberwachung.Domain.Services;

namespace Einsatzueberwachung.Domain.Models;

/// <summary>
/// Ein Gebäude, Gebäudeteil oder Baukörper innerhalb eines Einsatzes (z. B. „Hauptgebäude“, „Halle Nord“).
/// </summary>
public class GebaeudeObjekt
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Hauptgebäude";
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = Ortszeit.Jetzt;
}

/// <summary>
/// Eine vertikale Ebene innerhalb eines <see cref="GebaeudeObjekt"/>.
/// <see cref="SortIndex"/> ordnet logisch von unten nach oben (z. B. -2 = 2. UG, 0 = EG, 1 = 1. OG, 10 = Dach).
/// </summary>
public class GebaeudeEtage
{
    public static readonly (string Name, int SortIndex)[] StandardVorlagen =
    [
        ("2. Untergeschoss", -2),
        ("1. Untergeschoss", -1),
        ("Erdgeschoss", 0),
        ("1. Obergeschoss", 1),
        ("2. Obergeschoss", 2),
        ("3. Obergeschoss", 3),
        ("Dachgeschoss", 4),
        ("Dachfläche", 5)
    ];

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ObjektId { get; set; }
    public string Name { get; set; } = "Erdgeschoss";
    /// <summary>Logischer Höhenindex von unten nach oben (kleiner = tiefer).</summary>
    public int SortIndex { get; set; }
    public string? PlanImageRelativePath { get; set; }
    public int PlanWidthPx { get; set; }
    public int PlanHeightPx { get; set; }
    public string? OriginalFileName { get; set; }
    public DateTime? PlanUploadedAt { get; set; }
    public DateTime CreatedAt { get; set; } = Ortszeit.Jetzt;

    public bool HatPlan => !string.IsNullOrWhiteSpace(PlanImageRelativePath) && PlanWidthPx > 0 && PlanHeightPx > 0;
}

/// <summary>
/// Taktischer Stempel / Marker auf einer <see cref="GebaeudeEtage"/>.
/// Positionen werden relativ in Prozent (0..100) zur Breite und Höhe des Etagenplans gespeichert.
/// </summary>
public class GebaeudeMarker
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string DisplayId { get; set; } = string.Empty;
    public Guid ObjektId { get; set; }
    public Guid EtageId { get; set; }
    public GebaeudeMarkerTyp Typ { get; set; } = GebaeudeMarkerTyp.InAbsuche;

    /// <summary>Horizontale Position in Prozent der Bildbreite (0 = links, 100 = rechts).</summary>
    public double XPercent { get; set; }
    /// <summary>Vertikale Position in Prozent der Bildhöhe (0 = oben, 100 = unten).</summary>
    public double YPercent { get; set; }

    public string? AssignedTeamId { get; set; }
    public string? AssignedTeamName { get; set; }
    public string? RaumBezeichnung { get; set; }
    public string? Bemerkung { get; set; }

    /// <summary>Pflichtangabe bei <see cref="GebaeudeMarkerTyp.Gesperrt"/>.</summary>
    public string? Sperrgrund { get; set; }

    /// <summary>Anzahl gefundener Personen bei <see cref="GebaeudeMarkerTyp.Lebendfund"/> / <see cref="GebaeudeMarkerTyp.Totfund"/> (Standard: 1).</summary>
    public int PersonenAnzahl { get; set; } = 1;
    public GebaeudePersonenZustand? PersonenZustand { get; set; }
    /// <summary>Name, Beschreibung oder Auffindesituation.</summary>
    public string? PersonenBeschreibung { get; set; }
    /// <summary>Verknüpfte strukturierte Vermissten-Datensätze dieses Fundmarkers.</summary>
    public List<Guid> VermissteIds { get; set; } = new();
    public DateTime? SichtungsZeitpunkt { get; set; }

    /// <summary>Spezifisches Hundeverhalten bei <see cref="GebaeudeMarkerTyp.K9Anzeige"/> (z. B. Verbellen, Scharren, Bringseln).</summary>
    public string? AnzeigeVerhalten { get; set; }

    /// <summary>Bei <see cref="GebaeudeMarkerTyp.AkuteGefahr"/>: ob die Gefahrenstelle entschärft/gesichert wurde.</summary>
    public bool IstGefahrGeloest { get; set; }

    public DateTime CreatedAt { get; set; } = Ortszeit.Jetzt;
    public string CreatedBy { get; set; } = "Einsatzleitung";
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    public List<GebaeudeMarkerFoto> Fotos { get; set; } = new();

    public GebaeudeMarker Clone()
    {
        var copy = (GebaeudeMarker)MemberwiseClone();
        copy.Fotos = Fotos.Select(f => f.Clone()).ToList();
        copy.VermissteIds = VermissteIds?.ToList() ?? new List<Guid>();
        return copy;
    }
}

/// <summary>
/// Vor-Ort-Foto einer Einsatzkraft zu einem <see cref="GebaeudeMarker"/>.
/// </summary>
public class GebaeudeMarkerFoto
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ImageRelativePath { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string? Caption { get; set; }
    public int WidthPx { get; set; }
    public int HeightPx { get; set; }
    public DateTime UploadedAt { get; set; } = Ortszeit.Jetzt;
    public string UploadedBy { get; set; } = "Einsatzleitung";

    public GebaeudeMarkerFoto Clone() => (GebaeudeMarkerFoto)MemberwiseClone();
}

/// <summary>
/// Unveränderbarer Protokolleintrag des Gebäude-Audit-Trails (Abschnitt 6.1).
/// </summary>
public class GebaeudeAuditEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime Timestamp { get; set; } = Ortszeit.Jetzt;
    public string Bediener { get; set; } = "Einsatzleitung";
    public Guid? ObjektId { get; set; }
    public string ObjektName { get; set; } = string.Empty;
    public Guid? EtageId { get; set; }
    public string EtageName { get; set; } = string.Empty;
    public string? MarkerDisplayId { get; set; }
    public string Aktion { get; set; } = string.Empty;
    public string? AlterZustand { get; set; }
    public string? NeuerZustand { get; set; }
}

public static class GebaeudeAuditMigration
{
    private static readonly System.Text.RegularExpressions.Regex PersonenInfoRegex = new(
        @"(?: · )?(?:Personen-Info|Info): .*?(?= · (?:Verhalten|Status|Notiz|Pos \()|$)",
        System.Text.RegularExpressions.RegexOptions.Compiled);

    public static AuditLogEntry ToAuditLogEntry(GebaeudeAuditEntry legacyEntry)
    {
        ArgumentNullException.ThrowIfNull(legacyEntry);

        var ort = string.IsNullOrWhiteSpace(legacyEntry.EtageName)
            ? legacyEntry.ObjektName
            : $"{legacyEntry.ObjektName} / {legacyEntry.EtageName}";
        var aktion = string.IsNullOrWhiteSpace(legacyEntry.MarkerDisplayId)
            ? legacyEntry.Aktion
            : $"{legacyEntry.MarkerDisplayId}: {legacyEntry.Aktion}";
        var details = string.IsNullOrWhiteSpace(ort) ? aktion : $"[{ort}] {aktion}";

        var vorher = ScrubPersonenInfo(legacyEntry.AlterZustand);
        var nachher = ScrubPersonenInfo(legacyEntry.NeuerZustand);
        if (!string.IsNullOrWhiteSpace(vorher))
            details += $" | Vorher: {vorher}";
        if (!string.IsNullOrWhiteSpace(nachher))
            details += $" | Nachher: {nachher}";

        return new AuditLogEntry
        {
            Id = legacyEntry.Id == Guid.Empty ? Guid.NewGuid().ToString() : legacyEntry.Id.ToString(),
            Timestamp = legacyEntry.Timestamp,
            Aktion = "Gebäude-Lagekarte",
            Details = details,
            TeamName = legacyEntry.Bediener,
            Kategorie = AuditLogKategorie.Gebaeude
        };
    }

    public static string ScrubPersonenInfo(string? state)
        => string.IsNullOrWhiteSpace(state) ? string.Empty : PersonenInfoRegex.Replace(state, string.Empty).Trim();
}

/// <summary>
/// Komprimierte Status-Badges einer Etage für die vertikale Ebenen-Schnellwahlleiste (Abschnitt 2.3).
/// </summary>
public sealed record GebaeudeEtagenBadges(
    int InAbsuche,
    int AbgesuchtFrei,
    int Gesperrt,
    int Nachsuche,
    int AktiveGefahren,
    int Fundstellen,
    int K9Hinweise,
    int GesamtMarker)
{
    public bool HatAktiveGefahr => AktiveGefahren > 0;
    public bool HatFundstelle => Fundstellen > 0;
}

/// <summary>
/// Summierte Kopfzeilen-Zähler über alle Etagen hinweg (Abschnitt 5.1).
/// </summary>
public sealed record GebaeudeLageStatistik(
    int BereicheGesamt,
    int InAbsuche,
    int AbgesuchtFrei,
    int Gesperrt,
    int NachsucheErforderlich,
    int LebendfundPersonen,
    int LebendfundMarker,
    int TotfundPersonen,
    int TotfundMarker,
    int SpurenMarker,
    int K9Anzeigen,
    int WitterungsHinweise,
    int AktiveGefahren,
    int GeloesteGefahren,
    int MarkerGesamt);

public static class GebaeudeStatistik
{
    public static GebaeudeLageStatistik BerechneGesamt(IEnumerable<GebaeudeMarker>? markerListe)
    {
        var list = (markerListe ?? Array.Empty<GebaeudeMarker>()).ToList();

        int inAbsuche = 0, abgesucht = 0, gesperrt = 0, nachsuche = 0;
        int lebendPersonen = 0, lebendMarker = 0;
        int totPersonen = 0, totMarker = 0;
        int spuren = 0, k9 = 0, witterung = 0;
        int aktiveGefahren = 0, geloesteGefahren = 0;

        foreach (var m in list)
        {
            switch (m.Typ)
            {
                case GebaeudeMarkerTyp.InAbsuche:
                    inAbsuche++;
                    break;
                case GebaeudeMarkerTyp.AbgesuchtFrei:
                    abgesucht++;
                    break;
                case GebaeudeMarkerTyp.Gesperrt:
                    gesperrt++;
                    break;
                case GebaeudeMarkerTyp.NachsucheErforderlich:
                    nachsuche++;
                    break;
                case GebaeudeMarkerTyp.Lebendfund:
                    lebendMarker++;
                    lebendPersonen += Math.Max(1, m.PersonenAnzahl);
                    break;
                case GebaeudeMarkerTyp.Totfund:
                    totMarker++;
                    totPersonen += Math.Max(1, m.PersonenAnzahl);
                    break;
                case GebaeudeMarkerTyp.SpurGegenstand:
                    spuren++;
                    break;
                case GebaeudeMarkerTyp.K9Anzeige:
                    k9++;
                    break;
                case GebaeudeMarkerTyp.WitterungLuftzug:
                    witterung++;
                    break;
                case GebaeudeMarkerTyp.AkuteGefahr:
                    if (m.IstGefahrGeloest) geloesteGefahren++;
                    else aktiveGefahren++;
                    break;
            }
        }

        var bereicheGesamt = inAbsuche + abgesucht + gesperrt + nachsuche;
        return new GebaeudeLageStatistik(
            BereicheGesamt: bereicheGesamt,
            InAbsuche: inAbsuche,
            AbgesuchtFrei: abgesucht,
            Gesperrt: gesperrt,
            NachsucheErforderlich: nachsuche,
            LebendfundPersonen: lebendPersonen,
            LebendfundMarker: lebendMarker,
            TotfundPersonen: totPersonen,
            TotfundMarker: totMarker,
            SpurenMarker: spuren,
            K9Anzeigen: k9,
            WitterungsHinweise: witterung,
            AktiveGefahren: aktiveGefahren,
            GeloesteGefahren: geloesteGefahren,
            MarkerGesamt: list.Count);
    }

    public static GebaeudeEtagenBadges BerechneEtagenBadges(IEnumerable<GebaeudeMarker>? markerListe, Guid etageId)
    {
        var list = (markerListe ?? Array.Empty<GebaeudeMarker>()).Where(m => m.EtageId == etageId).ToList();
        return new GebaeudeEtagenBadges(
            InAbsuche: list.Count(m => m.Typ == GebaeudeMarkerTyp.InAbsuche),
            AbgesuchtFrei: list.Count(m => m.Typ == GebaeudeMarkerTyp.AbgesuchtFrei),
            Gesperrt: list.Count(m => m.Typ == GebaeudeMarkerTyp.Gesperrt),
            Nachsuche: list.Count(m => m.Typ == GebaeudeMarkerTyp.NachsucheErforderlich),
            AktiveGefahren: list.Count(m => m.Typ == GebaeudeMarkerTyp.AkuteGefahr && !m.IstGefahrGeloest),
            Fundstellen: list.Count(m => m.Typ is GebaeudeMarkerTyp.Lebendfund or GebaeudeMarkerTyp.Totfund or GebaeudeMarkerTyp.SpurGegenstand),
            K9Hinweise: list.Count(m => m.Typ is GebaeudeMarkerTyp.K9Anzeige or GebaeudeMarkerTyp.WitterungLuftzug),
            GesamtMarker: list.Count);
    }

    public static double ClampPercent(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return 50.0;
        return Math.Clamp(Math.Round(value, 4), 0.0, 100.0);
    }

    /// <summary>
    /// Transformiert relative Bildkoordinaten (0..100 %) bei einer Drehung in 90-Grad-Schritten im Uhrzeigersinn.
    /// <paramref name="quarterTurnsClockwise"/>: 1 = 90° rechts, 2 = 180°, 3 = 270° (90° links).
    /// </summary>
    public static (double XPercent, double YPercent) RotatePercentCoordinates(double xPercent, double yPercent, int quarterTurnsClockwise)
    {
        var turns = ((quarterTurnsClockwise % 4) + 4) % 4;
        var (nx, ny) = turns switch
        {
            1 => (100.0 - yPercent, xPercent),
            2 => (100.0 - xPercent, 100.0 - yPercent),
            3 => (yPercent, 100.0 - xPercent),
            _ => (xPercent, yPercent)
        };
        return (ClampPercent(nx), ClampPercent(ny));
    }

    /// <summary>
    /// Transformiert relative Bildkoordinaten (0..100 %) auf einen zugeschnittenen Teilbereich
    /// (angegeben in Prozent des Ursprungsbildes). Koordinaten am Rand werden auf [0, 100] begrenzt.
    /// </summary>
    public static (double XPercent, double YPercent) CropPercentCoordinates(
        double xPercent,
        double yPercent,
        double cropLeftPercent,
        double cropTopPercent,
        double cropWidthPercent,
        double cropHeightPercent)
    {
        if (cropWidthPercent <= 0.01 || cropHeightPercent <= 0.01)
            return (ClampPercent(xPercent), ClampPercent(yPercent));

        var nx = ((xPercent - cropLeftPercent) / cropWidthPercent) * 100.0;
        var ny = ((yPercent - cropTopPercent) / cropHeightPercent) * 100.0;
        return (ClampPercent(nx), ClampPercent(ny));
    }
}
