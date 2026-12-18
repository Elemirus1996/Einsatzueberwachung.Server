using Einsatzueberwachung.Domain.Interfaces;
using Einsatzueberwachung.Domain.Models;
using Einsatzueberwachung.Domain.Models.Divera;
using Einsatzueberwachung.Domain.Services;
using Einsatzueberwachung.Server.Security;
using Einsatzueberwachung.Server.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Einsatzueberwachung.Server.Components.Pages;

public partial class Einstellungen
{
    private async Task MarkBackupCreatedAsync()
    {
        _appSettings.LastBackupAt = TimeService.Now;
        await SettingsService.SaveAppSettingsAsync(_appSettings);
    }

    private async Task ResetDataAsync()
    {
        await MasterDataService.SaveSessionDataAsync(new SessionData());
        await SettingsService.SaveStaffelSettingsAsync(new StaffelSettings());
        await SettingsService.SaveAppSettingsAsync(new AppSettings());

        _staffelSettings = await SettingsService.GetStaffelSettingsAsync();
        _appSettings = await SettingsService.GetAppSettingsAsync();
        EnsureQuickNoteTemplatesInitialized(_appSettings);
        _quickNoteTemplatesText = string.Join(Environment.NewLine, _appSettings.QuickNoteTemplates);
        _quickNoteList = new List<string>(_appSettings.QuickNoteTemplates);
        _sessionImportJson = string.Empty;
        SetMaintenanceStatus("Daten wurden auf Standard zurückgesetzt.", false);
    }

    private async Task ConfirmResetDataAsync()
    {
        var confirmed = await JS.InvokeAsync<bool>("confirm", "Sollen die Einsatzdaten und Einstellungen wirklich auf Standard zurückgesetzt werden?");
        if (!confirmed)
        {
            return;
        }

        await ResetDataAsync();
    }

    private async Task ImportSessionJsonAsync()
    {
        if (string.IsNullOrWhiteSpace(_sessionImportJson))
        {
            SetMaintenanceStatus("Bitte zuerst SessionData-JSON einfügen.", true);
            return;
        }

        try
        {
            var imported = JsonSerializer.Deserialize<SessionData>(_sessionImportJson, _jsonOptions);
            if (imported is null)
            {
                SetMaintenanceStatus("Import fehlgeschlagen: JSON konnte nicht gelesen werden.", true);
                return;
            }

            await MasterDataService.SaveSessionDataAsync(imported);
            SetMaintenanceStatus("SessionData wurde importiert.", false);
        }
        catch (Exception ex)
        {
            SetMaintenanceStatus($"Import fehlgeschlagen: {ex.Message}", true);
        }
    }

    private async Task ImportSessionFileAsync(InputFileChangeEventArgs args)
    {
        var file = args.File;
        if (file is null)
        {
            SetMaintenanceStatus("Keine Datei ausgewählt.", true);
            return;
        }

        try
        {
            await using var stream = file.OpenReadStream(maxAllowedSize: 5 * 1024 * 1024);
            using var reader = new StreamReader(stream);
            _sessionImportJson = await reader.ReadToEndAsync();
            await ImportSessionJsonAsync();
        }
        catch (Exception ex)
        {
            SetMaintenanceStatus($"Datei-Import fehlgeschlagen: {ex.Message}", true);
        }
    }

    private async Task ImportAppSettingsFileAsync(InputFileChangeEventArgs args)
    {
        try
        {
            var imported = await ReadJsonFromInputFileAsync<AppSettings>(args, 2 * 1024 * 1024);
            if (imported is null)
            {
                SetMaintenanceStatus("AppSettings-Import fehlgeschlagen: Datei war leer oder ungültig.", true);
                return;
            }

            SettingsSecrets.KeepExistingSecrets(imported, await SettingsService.GetAppSettingsAsync());
            await SettingsService.SaveAppSettingsAsync(imported);
            _appSettings = await SettingsService.GetAppSettingsAsync();
            EnsureQuickNoteTemplatesInitialized(_appSettings);
            _quickNoteTemplatesText = string.Join(Environment.NewLine, _appSettings.QuickNoteTemplates);
            _quickNoteList = new List<string>(_appSettings.QuickNoteTemplates);
            SetMaintenanceStatus("AppSettings wurden importiert.", false);
        }
        catch (Exception ex)
        {
            SetMaintenanceStatus($"AppSettings-Import fehlgeschlagen: {ex.Message}", true);
        }
    }

    private async Task ImportStaffelSettingsFileAsync(InputFileChangeEventArgs args)
    {
        try
        {
            var imported = await ReadJsonFromInputFileAsync<StaffelSettings>(args, 2 * 1024 * 1024);
            if (imported is null)
            {
                SetMaintenanceStatus("StaffelSettings-Import fehlgeschlagen: Datei war leer oder ungültig.", true);
                return;
            }

            await SettingsService.SaveStaffelSettingsAsync(imported);
            _staffelSettings = await SettingsService.GetStaffelSettingsAsync();
            SetMaintenanceStatus("StaffelSettings wurden importiert.", false);
        }
        catch (Exception ex)
        {
            SetMaintenanceStatus($"StaffelSettings-Import fehlgeschlagen: {ex.Message}", true);
        }
    }

    private async Task ImportStammdatenExcelAsync(InputFileChangeEventArgs args)
    {
        var file = args.File;
        if (file is null)
        {
            _stammdatenImportStatus = "Keine Datei ausgewählt.";
            _stammdatenImportError = true;
            return;
        }

        if (!file.Name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            _stammdatenImportStatus = "Bitte eine .xlsx-Datei auswählen.";
            _stammdatenImportError = true;
            return;
        }

        _isImportingStammdaten = true;
        _stammdatenImportError = false;
        _stammdatenImportStatus = "Import läuft …";

        try
        {
            await using var stream = file.OpenReadStream(maxAllowedSize: 10 * 1024 * 1024);
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory);

            var importResult = await ExcelExportService.ImportStammdatenAsync(memory.ToArray());
            if (!importResult.Success)
            {
                _stammdatenImportStatus = importResult.Message;
                _stammdatenImportError = true;
                return;
            }

            var warningInfo = importResult.Warnings.Count > 0
                ? $" Warnungen: {importResult.Warnings.Count}."
                : string.Empty;

            _stammdatenImportStatus = $"Import abgeschlossen: {importResult.TotalImported} importiert, {importResult.TotalSkipped} übersprungen.{warningInfo}";
            _stammdatenImportError = false;
        }
        catch (Exception ex)
        {
            _stammdatenImportStatus = $"Fehler beim Import: {ex.Message}";
            _stammdatenImportError = true;
        }
        finally
        {
            _isImportingStammdaten = false;
        }
    }

    private static async Task<T?> ReadJsonFromInputFileAsync<T>(InputFileChangeEventArgs args, long maxSize)
    {
        var file = args.File;
        if (file is null)
        {
            return default;
        }

        await using var stream = file.OpenReadStream(maxAllowedSize: maxSize);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var content = await reader.ReadToEndAsync();
        if (string.IsNullOrWhiteSpace(content))
        {
            return default;
        }

        return JsonSerializer.Deserialize<T>(content, _jsonOptions);
    }

    private async Task ConfirmRestoreBackupZipAsync(InputFileChangeEventArgs args)
    {
        var confirmed = await JS.InvokeAsync<bool>("confirm", "Soll die ausgewählte Backup-Datei wirklich eingespielt werden?");
        if (!confirmed)
        {
            return;
        }

        await RestoreBackupZipAsync(args);
    }

    private async Task RestoreBackupZipAsync(InputFileChangeEventArgs args)
    {
        var file = args.File;
        if (file is null)
        {
            SetMaintenanceStatus("Keine Backup-Datei ausgewählt.", true);
            return;
        }

        try
        {
            await using var uploadStream = file.OpenReadStream(maxAllowedSize: 50 * 1024 * 1024);
            using var memory = new MemoryStream();
            await uploadStream.CopyToAsync(memory);
            memory.Position = 0;

            using var archive = new ZipArchive(memory, ZipArchiveMode.Read, leaveOpen: false);

            var importedCount = 0;

            var sessionEntry = FindZipEntry(archive, "SessionData.json");
            if (sessionEntry is not null)
            {
                var session = await ReadZipJsonAsync<SessionData>(sessionEntry);
                if (session is not null)
                {
                    await MasterDataService.SaveSessionDataAsync(session);
                    importedCount++;
                }
            }

            var appEntry = FindZipEntry(archive, "AppSettings.json");
            if (appEntry is not null)
            {
                var appSettings = await ReadZipJsonAsync<AppSettings>(appEntry);
                if (appSettings is not null)
                {
                    SettingsSecrets.KeepExistingSecrets(appSettings, await SettingsService.GetAppSettingsAsync());
                    await SettingsService.SaveAppSettingsAsync(appSettings);
                    importedCount++;
                }
            }

            var staffelEntry = FindZipEntry(archive, "StaffelSettings.json");
            if (staffelEntry is not null)
            {
                var staffelSettings = await ReadZipJsonAsync<StaffelSettings>(staffelEntry);
                if (staffelSettings is not null)
                {
                    await SettingsService.SaveStaffelSettingsAsync(staffelSettings);
                    importedCount++;
                }
            }

            var archiveEntry = FindZipEntry(archive, "einsatz_archiv.json") ?? FindZipEntry(archive, "archiv-export.json");
            if (archiveEntry is not null)
            {
                var archiveBytes = await ReadZipBytesAsync(archiveEntry);
                var importedArchiveCount = await ArchivService.ImportFromJsonAsync(archiveBytes);
                if (importedArchiveCount > 0)
                {
                    importedCount++;
                }
            }

            _staffelSettings = await SettingsService.GetStaffelSettingsAsync();
            _appSettings = await SettingsService.GetAppSettingsAsync();
            EnsureQuickNoteTemplatesInitialized(_appSettings);
            _quickNoteTemplatesText = string.Join(Environment.NewLine, _appSettings.QuickNoteTemplates);
            _quickNoteList = new List<string>(_appSettings.QuickNoteTemplates);

            if (importedCount == 0)
            {
                SetMaintenanceStatus("Keine passenden Einstellungsdateien in der ZIP gefunden.", true);
                return;
            }

            SetMaintenanceStatus($"Backup erfolgreich eingespielt ({importedCount} Datei(en)).", false);
        }
        catch (Exception ex)
        {
            SetMaintenanceStatus($"Backup-Wiederherstellung fehlgeschlagen: {ex.Message}", true);
        }
    }

    private static ZipArchiveEntry? FindZipEntry(ZipArchive archive, string fileName)
    {
        return archive.Entries.FirstOrDefault(entry =>
            string.Equals(Path.GetFileName(entry.FullName), fileName, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<T?> ReadZipJsonAsync<T>(ZipArchiveEntry entry)
    {
        await using var stream = entry.Open();
        using var reader = new StreamReader(stream);
        var content = await reader.ReadToEndAsync();
        if (string.IsNullOrWhiteSpace(content))
        {
            return default;
        }

        return JsonSerializer.Deserialize<T>(content, _jsonOptions);
    }

    private static async Task<byte[]> ReadZipBytesAsync(ZipArchiveEntry entry)
    {
        await using var stream = entry.Open();
        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory);
        return memory.ToArray();
    }

    private void SetMaintenanceStatus(string message, bool isError)
    {
        _maintenanceStatus = message;
        _maintenanceError = isError;
    }


}
