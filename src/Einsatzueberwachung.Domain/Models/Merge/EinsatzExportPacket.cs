// EinsatzExportPacket — Root-Objekt der .einsatz-export.json Datei

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Einsatzueberwachung.Domain.Interfaces;

namespace Einsatzueberwachung.Domain.Models.Merge
{
    /// <summary>
    /// Das Stammobjekt einer exportierten Einsatz-Datei.
    /// Enthält alle Stamm- und Einsatzdaten, die zusammengeführt werden sollen.
    /// </summary>
    public class EinsatzExportPacket
    {
        /// <summary>Schema-Version für Vorwärtskompatibilität (aktuell "1.0").</summary>
        public string SchemaVersion { get; set; } = "1.0";

        /// <summary>
        /// Optionaler Label-Name für dieses Export-Paket (z. B. "Staffel Nord", "Unterabschnitt Mitte").
        /// Wird beim Import vom Benutzer vergeben. Leer wenn kein Name gesetzt wurde.
        /// </summary>
        public string Label { get; set; } = string.Empty;

        /// <summary>Zeitpunkt des Exports (UTC).</summary>
        public DateTime ExportedAt { get; set; } = DateTime.UtcNow;

        /// <summary>EinsatzNummer des Einsatzes, aus dem exportiert wurde.</summary>
        public string EinsatzNummer { get; set; } = string.Empty;

        // === Stammdaten ===
        public List<PersonalEntry> Personal { get; set; } = new();
        public List<DogEntry> Dogs { get; set; } = new();
        public List<DroneEntry> Drones { get; set; } = new();

        // === Einsatzdaten ===
        public List<Team> Teams { get; set; } = new();
        public List<GlobalNotesEntry> Notes { get; set; } = new();
        public List<SearchArea> SearchAreas { get; set; } = new();
        public List<MapMarker> MapMarkers { get; set; } = new();
        public List<TeamTrackSnapshot> TrackSnapshots { get; set; } = new();
        public EinsatzKontaktDaten? Einsatzkontakte { get; set; }
        public List<VermisstenInfo> Vermisste { get; set; } = new();
        public List<AuditLogEntry> AuditLogEntries { get; set; } = new();

        // === Gebäude-Lagekarte & Clearance-Tracking (#108) ===
        public List<GebaeudeObjekt> GebaeudeObjekte { get; set; } = new();
        public List<GebaeudeEtage> GebaeudeEtagen { get; set; } = new();
        public List<GebaeudeMarker> GebaeudeMarker { get; set; } = new();
        public List<GebaeudeExportMedium> GebaeudeMedien { get; set; } = new();

        [JsonPropertyName("GebaeudeProtokoll")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<GebaeudeAuditEntry>? LegacyGebaeudeProtokoll
        {
            get => null;
            set
            {
                if (value is null)
                    return;

                var existingIds = AuditLogEntries.Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal);
                foreach (var legacyEntry in value)
                {
                    var migrated = GebaeudeAuditMigration.ToAuditLogEntry(legacyEntry);
                    if (existingIds.Add(migrated.Id))
                        AuditLogEntries.Add(migrated);
                }
            }
        }
    }

    /// <summary>
    /// Eingebettete Bilddatei (Lageplan oder Marker-Foto) für den portablen .einsatz-export.json-Austausch.
    /// </summary>
    public class GebaeudeExportMedium
    {
        public string RelativePath { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string ContentBase64 { get; set; } = string.Empty;
    }
}
