using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Einsatzueberwachung.LiveTracking;

internal static class GarminGpxFileWriter
{
    private const int GarminFileNameLength = 20;

    public static string Write(GarminDetectedDevice device, string fileName, byte[] content)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(content);

        if (!device.ModeLabel.Contains("Massenspeicher", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Das Garmin-Gerät ist kein Massenspeichergerät.");
        if (string.IsNullOrWhiteSpace(device.ExplorerPath) ||
            !Path.IsPathRooted(device.ExplorerPath) ||
            !Directory.Exists(device.ExplorerPath))
        {
            throw new DirectoryNotFoundException("Das Garmin-Laufwerk ist nicht verfügbar.");
        }
        if (content.Length == 0)
            throw new ArgumentException("Die GPX-Datei ist leer.", nameof(content));

        string safeFileName = NormalizeFileName(fileName);
        string volumeRoot = Path.GetFullPath(device.ExplorerPath);
        string gpxDirectory = Path.GetFullPath(Path.Combine(volumeRoot, "Garmin", "GPX"));
        string volumePrefix = Path.EndsInDirectorySeparator(volumeRoot)
            ? volumeRoot
            : volumeRoot + Path.DirectorySeparatorChar;
        if (!gpxDirectory.StartsWith(volumePrefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Der GPX-Zielordner liegt außerhalb des Garmin-Laufwerks.");

        Directory.CreateDirectory(gpxDirectory);
        string temporaryPath = Path.Combine(gpxDirectory, $".gpx-transfer-{Guid.NewGuid():N}.tmp");

        try
        {
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(content);
                stream.Flush(flushToDisk: true);
            }

            string stem = Path.GetFileNameWithoutExtension(safeFileName);
            for (int attempt = 0; attempt < 100; attempt++)
            {
                string candidate = BuildCandidateName(stem, attempt);
                string targetPath = Path.Combine(gpxDirectory, candidate);
                try
                {
                    File.Move(temporaryPath, targetPath);
                    return candidate;
                }
                catch (IOException) when (File.Exists(targetPath))
                {
                    if (HasSameContent(targetPath, content))
                        return candidate;
                }
            }

            throw new IOException("Im Garmin-GPX-Ordner konnte kein freier Dateiname gefunden werden.");
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private static string NormalizeFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) ||
            fileName.Any(character => character is '/' or '\\' or ':' ||
                Path.GetInvalidFileNameChars().Contains(character)) ||
            !fileName.EndsWith(".gpx", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Der Dateiname muss eine einzelne GPX-Datei sein.", nameof(fileName));
        }

        string stem = Path.GetFileNameWithoutExtension(fileName);
        var safeStem = new StringBuilder(stem.Length);
        foreach (Rune rune in stem.EnumerateRunes())
        {
            safeStem.Append(Rune.IsLetterOrDigit(rune) || rune.Value is '-' or '_' or '.'
                ? rune.ToString()
                : "_");
        }

        string normalizedStem = safeStem.ToString().Trim('.', '_');
        if (normalizedStem.Length == 0)
            throw new ArgumentException("Der Dateiname enthält keinen gültigen Namen.", nameof(fileName));

        return $"{TakeRunes(normalizedStem, GarminFileNameLength)}.gpx";
    }

    private static string BuildCandidateName(string stem, int attempt)
    {
        string suffix = attempt == 0 ? string.Empty : $"_{attempt}";
        string truncatedStem = TakeRunes(stem, GarminFileNameLength - suffix.Length);
        return $"{truncatedStem}{suffix}.gpx";
    }

    private static string TakeRunes(string value, int count)
    {
        var result = new StringBuilder();
        int taken = 0;
        foreach (Rune rune in value.EnumerateRunes())
        {
            if (taken++ >= count)
                break;

            result.Append(rune.ToString());
        }

        return result.ToString();
    }

    private static bool HasSameContent(string path, byte[] content)
    {
        var existing = new FileInfo(path);
        if (!existing.Exists || existing.Length != content.LongLength)
            return false;

        byte[] existingContent = File.ReadAllBytes(path);
        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(existingContent),
            SHA256.HashData(content));
    }
}
