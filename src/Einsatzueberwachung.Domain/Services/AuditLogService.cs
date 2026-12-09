using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Einsatzueberwachung.Domain.Interfaces;

namespace Einsatzueberwachung.Domain.Services
{
    public class AuditLogService : IAuditLogService
    {
        private readonly IEinsatzService _einsatzService;
        private readonly object _lock = new();

        public AuditLogService(IEinsatzService einsatzService)
        {
            _einsatzService = einsatzService;
        }

        public event Action? Changed;

        public IReadOnlyList<AuditLogEntry> Entries
        {
            get
            {
                lock (_lock)
                {
                    return GetCurrentEntriesUnsafe().ToList().AsReadOnly();
                }
            }
        }

        public void Log(string aktion, string details, string? teamName = null)
        {
            var kategorie = aktion.StartsWith("Gebäude")
                ? AuditLogKategorie.Gebaeude
                : aktion.StartsWith("Team") || aktion.StartsWith("Timer")
                    ? AuditLogKategorie.Team
                    : aktion.StartsWith("Einsatz")
                        ? AuditLogKategorie.Einsatz
                        : aktion.StartsWith("Notiz") || aktion.StartsWith("Funk")
                            ? AuditLogKategorie.Notiz
                            : AuditLogKategorie.System;

            var entry = new AuditLogEntry
            {
                Timestamp = Ortszeit.Jetzt,
                Aktion = aktion,
                Details = details,
                TeamName = teamName,
                Kategorie = kategorie
            };

            Log(entry);
        }

        public void Log(AuditLogEntry entry)
        {
            ArgumentNullException.ThrowIfNull(entry);

            lock (_lock)
            {
                var entries = GetCurrentEntriesUnsafe();
                if (entries.Any(existing => existing.Id == entry.Id))
                    return;

                var updated = entries.ToList();
                updated.Add(new AuditLogEntry
                {
                    Id = entry.Id,
                    Timestamp = entry.Timestamp,
                    Aktion = entry.Aktion,
                    Details = entry.Details,
                    TeamName = entry.TeamName,
                    Kategorie = entry.Kategorie
                });
                _einsatzService.CurrentEinsatz.AuditLogEntries = updated;
            }

            Changed?.Invoke();
        }

        public void Clear()
        {
            lock (_lock)
            {
                var entries = GetCurrentEntriesUnsafe();
                var entriesToClear = entries
                    .Where(entry => entry.Kategorie != AuditLogKategorie.Gebaeude)
                    .ToList();
                if (entriesToClear.Count == 0)
                    return;

                _einsatzService.CurrentEinsatz.AuditLogEntries = entries
                    .Where(entry => entry.Kategorie == AuditLogKategorie.Gebaeude)
                    .ToList();
            }

            Changed?.Invoke();
        }

        public Task<List<AuditLogEntry>> GetEntriesAsync(int maxCount = 500)
        {
            lock (_lock)
            {
                var result = GetCurrentEntriesUnsafe()
                    .OrderByDescending(e => e.Timestamp)
                    .Take(maxCount)
                    .ToList();
                return Task.FromResult(result);
            }
        }

        private List<AuditLogEntry> GetCurrentEntriesUnsafe()
            => _einsatzService.CurrentEinsatz.AuditLogEntries ??= new List<AuditLogEntry>();
    }
}
