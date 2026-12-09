using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Einsatzueberwachung.Domain.Interfaces;
using Einsatzueberwachung.Domain.Models;

namespace Einsatzueberwachung.Domain.Services
{
    /// <summary>
    /// Loeschfristen je Staffel (#151): Jede Datenart im Archiv wird nach einer einstellbaren Zahl von Tagen ab Einsatzende
    /// geloescht. Ohne Frist (null) wird nie automatisch geloescht. Uebungen koennen eine eigene, gemeinsame Frist haben.
    /// </summary>
    public static class Loeschfristen
    {
        public const string Laufwege = "laufwege";
        public const string Notizen = "notizen";
        public const string Vermisste = "vermisste";

        public static readonly IReadOnlyList<string> Arten = [Laufwege, Notizen, Vermisste];

        public const int MaxTage = 3650;

        public static string Anzeige(string art) => art switch
        {
            Laufwege => "Laufwege",
            Notizen => "Notizen, Statusmeldungen, Funk und Kartenpunkte",
            _ => "Angaben zur vermissten Person"
        };

        /// <summary>Frist in Tagen fuer diese Art; bei Uebungen gilt die Uebungsfrist, wenn gesetzt</summary>
        public static int? Frist(AppSettings s, string art, bool uebung)
        {
            if (uebung && s.LoeschfristUebungenTage is { } tage) return tage;
            return art switch
            {
                Laufwege => s.LoeschfristLaufwegeTage,
                Notizen => s.LoeschfristNotizenTage,
                _ => s.LoeschfristVermissteTage
            };
        }

        public static DateTime Bezug(ArchivedEinsatz a) => a.EinsatzEnde ?? a.EinsatzDatum;

        /// <summary>Arten, deren Frist abgelaufen ist und die noch nicht geloescht wurden</summary>
        public static List<string> Faellig(ArchivedEinsatz a, AppSettings s, DateTime jetzt) =>
            Arten.Where(art => a.Geloescht?.ContainsKey(art) != true
                && Frist(s, art, !a.IstEinsatz) is { } tage
                && Bezug(a).AddDays(tage) <= jetzt).ToList();

        /// <summary>Daten der Arten aus dem archivierten Einsatz entfernen und vermerken, wann</summary>
        public static void Anwenden(ArchivedEinsatz a, IEnumerable<string> arten, DateTime jetzt)
        {
            a.Geloescht ??= new Dictionary<string, DateTime>(StringComparer.Ordinal);
            a.AuditLogEntries ??= new List<AuditLogEntry>();
            foreach (var art in arten)
            {
                switch (art)
                {
                    case Laufwege:
                        a.TrackSnapshots = [];
                        foreach (var suche in a.CompletedSearches ?? []) suche.Tracks = [];
                        foreach (var team in a.Teams ?? []) team.TrackSnapshots = [];
                        break;
                    case Notizen:
                        LoescheGebaeudeMedienAufPlatte(a);
                        a.GlobalNotesEntries = [];
                        a.MapMarkers = [];
                        a.GebaeudeMarker = [];
                        foreach (var etage in a.GebaeudeEtagen ?? [])
                        {
                            etage.PlanImageRelativePath = null;
                            etage.PlanWidthPx = 0;
                            etage.PlanHeightPx = 0;
                            etage.OriginalFileName = null;
                            etage.PlanUploadedAt = null;
                        }
                        a.AuditLogEntries.RemoveAll(entry =>
                            entry.Kategorie is AuditLogKategorie.Notiz or AuditLogKategorie.Gebaeude);
                        break;
                    case Vermisste:
                        a.Vermisste = [];
                        BereinigeGebaeudePersonendaten(a);
                        break;
                }
                a.Geloescht[art] = jetzt;
            }
        }

        private static readonly Regex AuditPersonenInfoRegex = new(
            @"(?: · )?(?:Personen-Info|Info): .*?(?= · (?:Verhalten|Status|Notiz|Pos \()|$)",
            RegexOptions.Compiled);

        private static readonly Regex NotePersonenInfoRegex = new(
            @" · Personen-Info: .*$",
            RegexOptions.Compiled);

        private static void BereinigeGebaeudePersonendaten(ArchivedEinsatz a)
        {
            a.GebaeudeMarker ??= new List<GebaeudeMarker>();
            a.AuditLogEntries ??= new List<AuditLogEntry>();
            var bekannteBeschreibungen = (a.GebaeudeMarker ?? [])
                .Select(m => m.PersonenBeschreibung?.Trim())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s!)
                .Distinct(StringComparer.Ordinal)
                .OrderByDescending(s => s.Length)
                .ToList();

            foreach (var gm in a.GebaeudeMarker ?? [])
            {
                gm.PersonenBeschreibung = null;
                gm.VermissteIds = [];
            }

            static string ScrubState(string? text, List<string> literals)
            {
                if (string.IsNullOrWhiteSpace(text))
                    return text ?? string.Empty;

                var cleaned = AuditPersonenInfoRegex.Replace(text, string.Empty);
                foreach (var lit in literals)
                {
                    cleaned = cleaned.Replace($" · Info: {lit}", string.Empty, StringComparison.Ordinal)
                                     .Replace($" · Personen-Info: {lit}", string.Empty, StringComparison.Ordinal)
                                     .Replace(lit, "[gelöscht]", StringComparison.Ordinal);
                }
                return cleaned.Trim();
            }

            foreach (var entry in a.AuditLogEntries.Where(entry => entry.Kategorie == AuditLogKategorie.Gebaeude))
            {
                entry.Details = ScrubState(entry.Details, bekannteBeschreibungen);
            }

            foreach (var note in a.GlobalNotesEntries ?? [])
            {
                if (string.IsNullOrWhiteSpace(note.Text))
                    continue;

                var cleaned = NotePersonenInfoRegex.Replace(note.Text, string.Empty);
                if (cleaned.StartsWith("[Gebäude · ", StringComparison.Ordinal))
                {
                    foreach (var lit in bekannteBeschreibungen)
                    {
                        cleaned = cleaned.Replace($", {lit})", ")", StringComparison.Ordinal)
                                         .Replace(lit, "[gelöscht]", StringComparison.Ordinal);
                    }
                }
                note.Text = cleaned;
            }
        }

        private static void LoescheGebaeudeMedienAufPlatte(ArchivedEinsatz a)
        {
            var dataDir = Path.GetFullPath(AppPathResolver.GetDataDirectory());
            var gebaeudeRoot = Path.GetFullPath(AppPathResolver.GetGebaeudeDirectory());
            if (!gebaeudeRoot.EndsWith(Path.DirectorySeparatorChar))
                gebaeudeRoot += Path.DirectorySeparatorChar;

            var relativePaths = (a.GebaeudeEtagen ?? [])
                .Select(etage => etage.PlanImageRelativePath)
                .Concat((a.GebaeudeMarker ?? [])
                    .SelectMany(marker => marker.Fotos ?? [])
                    .Select(foto => foto.ImageRelativePath));

            foreach (var relPath in relativePaths)
            {
                if (string.IsNullOrWhiteSpace(relPath)) continue;
                var norm = relPath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                var full = Path.GetFullPath(Path.Combine(dataDir, norm));
                if (full.StartsWith(gebaeudeRoot, StringComparison.Ordinal) && File.Exists(full))
                    File.Delete(full);
            }
        }

        /// <summary>Text fuer die Datenschutzerklaerung ({frist.laufwege} usw.)</summary>
        public static string Text(int? tage) => tage is { } t
            ? $"{t} Tage nach Ende des Einsatzes, danach automatisch gelöscht"
            : "bis zur Löschung durch die Staffel (keine automatische Löschfrist)";
    }
}
