using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Einsatzueberwachung.Domain.Services
{
    /// <summary>
    /// Prueft vor dem Anwenden eines Updates, ob die .NET-Laufzeit, die das neue Paket braucht, auf dem Server installiert ist.
    /// Ohne diese Pruefung startet der Dienst nach dem Update nicht, und das Update-Skript stellt nur still den alten Stand wieder her.
    /// </summary>
    public static class UpdateLaufzeitPruefung
    {
        private const string RuntimeConfig = "Einsatzueberwachung.Server.runtimeconfig.json";

        /// <summary>Fehlertext fuer die Einstellungen, oder null, wenn alles vorhanden ist oder sich nichts pruefen laesst.</summary>
        public static string? FehlendeLaufzeit(string paketVerzeichnis, string? sharedVerzeichnis = null)
        {
            var config = Directory.EnumerateFiles(paketVerzeichnis, RuntimeConfig, SearchOption.AllDirectories).FirstOrDefault();
            if (config is null) return null;

            sharedVerzeichnis ??= SharedVerzeichnis();
            if (sharedVerzeichnis is null || !Directory.Exists(sharedVerzeichnis)) return null;

            foreach (var (name, benoetigt) in Frameworks(File.ReadAllText(config)))
            {
                if (!Vorhanden(Path.Combine(sharedVerzeichnis, name), benoetigt))
                {
                    // aspnetcore-runtime bringt die Basislaufzeit mit
                    var paket = $"aspnetcore-runtime-{benoetigt.Major}.0";
                    return $"Dieses Update braucht .NET {benoetigt.Major} ({name} {benoetigt.Major}.{benoetigt.Minor} oder neuer), auf dem Server ist es nicht installiert. " +
                        $"Bitte zuerst auf dem Server installieren (sudo apt-get install -y {paket}), Anleitung in den Versionshinweisen. Es wurde nichts geändert.";
                }
            }
            return null;
        }

        internal static IEnumerable<(string Name, Version Version)> Frameworks(string json)
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("runtimeOptions", out var optionen)) yield break;

            var liste = new List<JsonElement>();
            if (optionen.TryGetProperty("frameworks", out var mehrere) && mehrere.ValueKind == JsonValueKind.Array) liste.AddRange(mehrere.EnumerateArray());
            if (optionen.TryGetProperty("framework", out var eins) && eins.ValueKind == JsonValueKind.Object) liste.Add(eins);

            foreach (var f in liste)
            {
                var name = f.TryGetProperty("name", out var n) ? n.GetString() : null;
                var text = f.TryGetProperty("version", out var v) ? v.GetString() : null;
                if (!string.IsNullOrWhiteSpace(name) && Version.TryParse(text, out var version)) yield return (name!, version);
            }
        }

        // Standard-Roll-forward: gleiche Hauptversion, Nebenversion gleich oder hoeher
        private static bool Vorhanden(string frameworkVerzeichnis, Version benoetigt) =>
            Directory.Exists(frameworkVerzeichnis) && Directory.EnumerateDirectories(frameworkVerzeichnis)
                .Select(d => Version.TryParse(Path.GetFileName(d).Split('-')[0], out var v) ? v : null)
                .Any(v => v is not null && v.Major == benoetigt.Major && v.Minor >= benoetigt.Minor);

        // .../shared/Microsoft.NETCore.App/9.0.x/System.Private.CoreLib.dll -> .../shared
        private static string? SharedVerzeichnis()
        {
            var coreLib = typeof(object).Assembly.Location;
            if (string.IsNullOrEmpty(coreLib)) return null;
            return Directory.GetParent(coreLib)?.Parent?.Parent?.FullName;
        }
    }
}
