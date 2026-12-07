namespace Einsatzueberwachung.Domain.Models.Enums;

/// <summary>
/// Taktische Stempeltypen für die Gebäude-Lagekarte und Gebäudesuche (#108).
/// </summary>
public enum GebaeudeMarkerTyp
{
    // 3.1 Clearance-Stempel (Raum- und Bereichsstatus)
    InAbsuche = 1,
    AbgesuchtFrei = 2,
    Gesperrt = 3,
    NachsucheErforderlich = 4,

    // 3.2 Personen- und Fundmarker
    Lebendfund = 10,
    Totfund = 11,
    SpurGegenstand = 12,

    // 3.3 Kynologische Marker
    K9Anzeige = 20,
    WitterungLuftzug = 21,

    // 3.4 Gefahren- und Hindernismarker
    AkuteGefahr = 30
}

public enum GebaeudeMarkerKategorie
{
    Clearance = 1,
    Fund = 2,
    Kynologie = 3,
    Gefahr = 4
}

public enum GebaeudePersonenZustand
{
    Ansprechbar = 1,
    Bewusstlos = 2,
    Eingeklemmt = 3,
    Sonstiges = 4
}

public enum GebaeudeLayerFilter
{
    Alle = 0,
    NurClearance = 1,
    NurFundeUndSpuren = 2,
    NurGefahren = 3
}

public static class GebaeudeEnumExtensions
{
    public static readonly GebaeudeMarkerTyp[] AlleMarkerTypen =
    [
        GebaeudeMarkerTyp.InAbsuche,
        GebaeudeMarkerTyp.AbgesuchtFrei,
        GebaeudeMarkerTyp.Gesperrt,
        GebaeudeMarkerTyp.NachsucheErforderlich,
        GebaeudeMarkerTyp.Lebendfund,
        GebaeudeMarkerTyp.Totfund,
        GebaeudeMarkerTyp.SpurGegenstand,
        GebaeudeMarkerTyp.K9Anzeige,
        GebaeudeMarkerTyp.WitterungLuftzug,
        GebaeudeMarkerTyp.AkuteGefahr
    ];

    public static string GetDisplayName(this GebaeudeMarkerTyp typ) => typ switch
    {
        GebaeudeMarkerTyp.InAbsuche => "In Absuche",
        GebaeudeMarkerTyp.AbgesuchtFrei => "Abgesucht / Frei",
        GebaeudeMarkerTyp.Gesperrt => "Nicht begehbar / Gesperrt",
        GebaeudeMarkerTyp.NachsucheErforderlich => "Nachsuche erforderlich",
        GebaeudeMarkerTyp.Lebendfund => "Lebendfund",
        GebaeudeMarkerTyp.Totfund => "Totfund",
        GebaeudeMarkerTyp.SpurGegenstand => "Spuren / Gegenstände",
        GebaeudeMarkerTyp.K9Anzeige => "K9-Anzeige",
        GebaeudeMarkerTyp.WitterungLuftzug => "Witterung / Luftzug",
        GebaeudeMarkerTyp.AkuteGefahr => "Akute Gefahr",
        _ => typ.ToString()
    };

    /// <summary>Taktisches Kurzzeichen auf dem Stempel (zweiter Kanal neben Farbe).</summary>
    public static string GetKurzSymbol(this GebaeudeMarkerTyp typ) => typ switch
    {
        GebaeudeMarkerTyp.InAbsuche => "/",
        GebaeudeMarkerTyp.AbgesuchtFrei => "X",
        GebaeudeMarkerTyp.Gesperrt => "X!",
        GebaeudeMarkerTyp.NachsucheErforderlich => "?",
        GebaeudeMarkerTyp.Lebendfund => "L",
        GebaeudeMarkerTyp.Totfund => "D",
        GebaeudeMarkerTyp.SpurGegenstand => "SP",
        GebaeudeMarkerTyp.K9Anzeige => "K9",
        GebaeudeMarkerTyp.WitterungLuftzug => "W",
        GebaeudeMarkerTyp.AkuteGefahr => "!",
        _ => "•"
    };

    /// <summary>Präfix für die fortlaufende Marker-ID (z. B. L-1, D-1, X-12).</summary>
    public static string GetIdPraefix(this GebaeudeMarkerTyp typ) => typ switch
    {
        GebaeudeMarkerTyp.InAbsuche => "A",
        GebaeudeMarkerTyp.AbgesuchtFrei => "X",
        GebaeudeMarkerTyp.Gesperrt => "S",
        GebaeudeMarkerTyp.NachsucheErforderlich => "N",
        GebaeudeMarkerTyp.Lebendfund => "L",
        GebaeudeMarkerTyp.Totfund => "D",
        GebaeudeMarkerTyp.SpurGegenstand => "SP",
        GebaeudeMarkerTyp.K9Anzeige => "K9",
        GebaeudeMarkerTyp.WitterungLuftzug => "W",
        GebaeudeMarkerTyp.AkuteGefahr => "G",
        _ => "M"
    };

    public static GebaeudeMarkerKategorie GetKategorie(this GebaeudeMarkerTyp typ) => typ switch
    {
        GebaeudeMarkerTyp.InAbsuche or GebaeudeMarkerTyp.AbgesuchtFrei or GebaeudeMarkerTyp.Gesperrt or GebaeudeMarkerTyp.NachsucheErforderlich
            => GebaeudeMarkerKategorie.Clearance,
        GebaeudeMarkerTyp.Lebendfund or GebaeudeMarkerTyp.Totfund or GebaeudeMarkerTyp.SpurGegenstand
            => GebaeudeMarkerKategorie.Fund,
        GebaeudeMarkerTyp.K9Anzeige or GebaeudeMarkerTyp.WitterungLuftzug
            => GebaeudeMarkerKategorie.Kynologie,
        GebaeudeMarkerTyp.AkuteGefahr
            => GebaeudeMarkerKategorie.Gefahr,
        _ => GebaeudeMarkerKategorie.Clearance
    };

    public static string GetBootstrapIcon(this GebaeudeMarkerTyp typ) => typ switch
    {
        GebaeudeMarkerTyp.InAbsuche => "bi-slash-lg",
        GebaeudeMarkerTyp.AbgesuchtFrei => "bi-check2-circle",
        GebaeudeMarkerTyp.Gesperrt => "bi-x-octagon-fill",
        GebaeudeMarkerTyp.NachsucheErforderlich => "bi-question-diamond-fill",
        GebaeudeMarkerTyp.Lebendfund => "bi-person-heart",
        GebaeudeMarkerTyp.Totfund => "bi-person-x-fill",
        GebaeudeMarkerTyp.SpurGegenstand => "bi-search",
        GebaeudeMarkerTyp.K9Anzeige => "bi-bell-fill",
        GebaeudeMarkerTyp.WitterungLuftzug => "bi-wind",
        GebaeudeMarkerTyp.AkuteGefahr => "bi-exclamation-triangle-fill",
        _ => "bi-geo-alt-fill"
    };

    public static string GetBeschreibung(this GebaeudeMarkerTyp typ) => typ switch
    {
        GebaeudeMarkerTyp.InAbsuche => "Suchtrupp befindet sich aktuell in diesem Raum oder Abschnitt.",
        GebaeudeMarkerTyp.AbgesuchtFrei => "Raum lückenlos durchsucht, keine Feststellung.",
        GebaeudeMarkerTyp.Gesperrt => "Raum nicht betretbar oder nicht vollständig absuchbar (Sperrgrund erforderlich).",
        GebaeudeMarkerTyp.NachsucheErforderlich => "Verdachtsmomente vorhanden, vor Ort noch nicht abschließend klärbar.",
        GebaeudeMarkerTyp.Lebendfund => "Auffindung mindestens einer lebenden Person.",
        GebaeudeMarkerTyp.Totfund => "Auffindung mindestens einer verstorbenen Person.",
        GebaeudeMarkerTyp.SpurGegenstand => "Fund persönlicher Gegenstände oder biologischer Spuren.",
        GebaeudeMarkerTyp.K9Anzeige => "Klares Anzeigeverhalten des Hundes, noch nicht optisch verifiziert.",
        GebaeudeMarkerTyp.WitterungLuftzug => "Zugluft aus Hohlräumen/Schächten mit möglichem Geruchstransport.",
        GebaeudeMarkerTyp.AkuteGefahr => "Lokale Gefahrenstelle (Schacht, Strom, Gas, Einsturzgefahr).",
        _ => string.Empty
    };

    /// <summary>
    /// Taktisch kritische Ereignisse, die zusätzlich zum Gebäude-Protokoll auch als Eintrag
    /// im Live-Notizpanel des Einsatzmonitors erscheinen.
    /// </summary>
    public static bool IstMonitorSchluesselereignis(this GebaeudeMarkerTyp typ) => typ is
        GebaeudeMarkerTyp.Lebendfund or
        GebaeudeMarkerTyp.Totfund or
        GebaeudeMarkerTyp.AkuteGefahr or
        GebaeudeMarkerTyp.Gesperrt or
        GebaeudeMarkerTyp.K9Anzeige;

    public static bool MatchesFilter(this GebaeudeMarkerTyp typ, GebaeudeLayerFilter filter) => filter switch
    {
        GebaeudeLayerFilter.Alle => true,
        GebaeudeLayerFilter.NurClearance => typ.GetKategorie() == GebaeudeMarkerKategorie.Clearance,
        GebaeudeLayerFilter.NurFundeUndSpuren => typ.GetKategorie() is GebaeudeMarkerKategorie.Fund or GebaeudeMarkerKategorie.Kynologie,
        GebaeudeLayerFilter.NurGefahren => typ.GetKategorie() == GebaeudeMarkerKategorie.Gefahr,
        _ => true
    };

    public static string GetDisplayName(this GebaeudeMarkerKategorie kategorie) => kategorie switch
    {
        GebaeudeMarkerKategorie.Clearance => "Clearance",
        GebaeudeMarkerKategorie.Fund => "Funde & Spuren",
        GebaeudeMarkerKategorie.Kynologie => "Kynologie",
        GebaeudeMarkerKategorie.Gefahr => "Gefahren",
        _ => kategorie.ToString()
    };

    public static string GetDisplayName(this GebaeudePersonenZustand zustand) => zustand switch
    {
        GebaeudePersonenZustand.Ansprechbar => "Ansprechbar",
        GebaeudePersonenZustand.Bewusstlos => "Bewusstlos",
        GebaeudePersonenZustand.Eingeklemmt => "Eingeklemmt",
        GebaeudePersonenZustand.Sonstiges => "Sonstiges",
        _ => zustand.ToString()
    };

    public static string GetDisplayName(this GebaeudeLayerFilter filter) => filter switch
    {
        GebaeudeLayerFilter.Alle => "Alle Marker",
        GebaeudeLayerFilter.NurClearance => "Nur Clearance (/ und X)",
        GebaeudeLayerFilter.NurFundeUndSpuren => "Nur Funde, Spuren & K9",
        GebaeudeLayerFilter.NurGefahren => "Nur Gefahren (!)",
        _ => filter.ToString()
    };
}
