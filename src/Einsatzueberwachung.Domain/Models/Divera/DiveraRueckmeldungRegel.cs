using Einsatzueberwachung.Domain.Models.Enums;

namespace Einsatzueberwachung.Domain.Models.Divera
{
    /// <summary>Einstellung der Staffel für einen DIVERA-Rückmeldestatus: zählt er als Zusage, mit welchem Status wird eingecheckt</summary>
    public class DiveraRueckmeldungRegel
    {
        public int StatusId { get; set; }
        /// <summary>Name und Farbe wie zuletzt aus DIVERA geladen, nur zur Anzeige</summary>
        public string Name { get; set; } = string.Empty;
        public string Farbe { get; set; } = string.Empty;
        public bool ZaehltAlsZusage { get; set; }
        /// <summary>Nur AufAnfahrt oder Verfuegbar (Im Verfügungsraum) sind beim Check-in erlaubt</summary>
        public ResourceStatus CheckInStatus { get; set; } = ResourceStatus.AufAnfahrt;
    }

    /// <summary>Bewertet DIVERA-Rückmeldungen nach den Regeln der Staffel; ohne Regel gilt die eingebaute Erkennung</summary>
    public static class DiveraRueckmeldungen
    {
        public static bool IstZusage(DiveraUcrEntry antwort, IReadOnlyList<DiveraRueckmeldungRegel>? regeln) =>
            Regel(antwort.Status, regeln)?.ZaehltAlsZusage ?? antwort.IsPositive;

        public static ResourceStatus CheckInStatus(int statusId, IReadOnlyList<DiveraRueckmeldungRegel>? regeln) =>
            Regel(statusId, regeln)?.CheckInStatus is ResourceStatus.Verfuegbar
                ? ResourceStatus.Verfuegbar
                : ResourceStatus.AufAnfahrt;

        /// <summary>Gespeicherte Regeln mit der aktuellen Statusliste aus DIVERA zusammenführen. Bestehende Einstellungen bleiben,
        /// Name und Farbe werden aktualisiert, neue Status bekommen die Vorbelegung der eingebauten Erkennung.</summary>
        public static List<DiveraRueckmeldungRegel> Zusammenfuehren(
            IReadOnlyList<DiveraRueckmeldungRegel>? gespeichert,
            IEnumerable<DiveraStatusDefinition> ausDivera)
        {
            var bisher = (gespeichert ?? []).GroupBy(r => r.StatusId).ToDictionary(g => g.Key, g => g.First());
            var ergebnis = new List<DiveraRueckmeldungRegel>();
            foreach (var def in ausDivera.GroupBy(d => d.Id).Select(g => g.First()))
            {
                if (bisher.Remove(def.Id, out var regel))
                {
                    regel.Name = def.Name;
                    regel.Farbe = def.Color;
                }
                else
                {
                    regel = new DiveraRueckmeldungRegel
                    {
                        StatusId = def.Id,
                        Name = def.Name,
                        Farbe = def.Color,
                        ZaehltAlsZusage = new DiveraUcrEntry { Status = def.Id, StatusColor = def.Color }.IsPositive
                    };
                }
                ergebnis.Add(regel);
            }
            ergebnis.AddRange(bisher.Values); // nicht mehr in DIVERA: Einstellung behalten
            return ergebnis;
        }

        private static DiveraRueckmeldungRegel? Regel(int statusId, IReadOnlyList<DiveraRueckmeldungRegel>? regeln) =>
            regeln?.FirstOrDefault(r => r.StatusId == statusId);
    }
}
