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
    private async Task UploadStaffelLogoAsync(InputFileChangeEventArgs args)
    {
        var file = args.File;
        if (file is null)
        {
            SetLogoStatus("Keine Datei ausgewählt.", true);
            return;
        }

        var extension = Path.GetExtension(file.Name)?.ToLowerInvariant() ?? string.Empty;
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".webp", ".svg"
        };

        if (!allowed.Contains(extension))
        {
            SetLogoStatus("Ungültiges Format. Erlaubt sind PNG, JPG, JPEG, WEBP oder SVG.", true);
            return;
        }

        try
        {
            var logoDirectory = Path.Combine(AppPathResolver.GetDataDirectory(), "logos");
            Directory.CreateDirectory(logoDirectory);

            var targetPath = Path.Combine(logoDirectory, $"staffel-logo{extension}");
            await using var source = file.OpenReadStream(maxAllowedSize: 5 * 1024 * 1024);
            await using var target = File.Create(targetPath);
            await source.CopyToAsync(target);

            _staffelSettings.StaffelLogoPfad = targetPath;
            await SettingsService.SaveStaffelSettingsAsync(_staffelSettings);

            SetLogoStatus("Logo wurde hochgeladen und gespeichert.", false);
            _status = "Einstellungen gespeichert.";
        }
        catch (Exception ex)
        {
            SetLogoStatus($"Logo-Upload fehlgeschlagen: {ex.Message}", true);
        }
    }

    private async Task ClearStaffelLogoAsync()
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(_staffelSettings.StaffelLogoPfad) && File.Exists(_staffelSettings.StaffelLogoPfad))
            {
                File.Delete(_staffelSettings.StaffelLogoPfad);
            }

            _staffelSettings.StaffelLogoPfad = string.Empty;
            await SettingsService.SaveStaffelSettingsAsync(_staffelSettings);
            SetLogoStatus("Logo wurde entfernt.", false);
        }
        catch (Exception ex)
        {
            SetLogoStatus($"Logo konnte nicht entfernt werden: {ex.Message}", true);
        }
    }


    private void SetLogoStatus(string message, bool isError)
    {
        _logoStatus = message;
        _logoStatusIsError = isError;
    }

    private void SetPdfLogoStatus(string message, bool isError)
    {
        _pdfLogoStatus = message;
        _pdfLogoStatusIsError = isError;
    }

    private async Task UploadPdfLogoAsync(InputFileChangeEventArgs args)
    {
        var file = args.File;
        if (file is null)
        {
            SetPdfLogoStatus("Keine Datei ausgewählt.", true);
            return;
        }

        var extension = Path.GetExtension(file.Name)?.ToLowerInvariant() ?? string.Empty;
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".webp"
        };

        if (!allowed.Contains(extension))
        {
            SetPdfLogoStatus("Ungültiges Format. Erlaubt sind PNG, JPG, JPEG oder WEBP.", true);
            return;
        }

        try
        {
            var logoDirectory = Path.Combine(AppPathResolver.GetDataDirectory(), "logos");
            Directory.CreateDirectory(logoDirectory);

            var targetPath = Path.Combine(logoDirectory, $"pdf-logo{extension}");
            await using var source = file.OpenReadStream(maxAllowedSize: 5 * 1024 * 1024);
            await using var target = File.Create(targetPath);
            await source.CopyToAsync(target);

            _staffelSettings.PdfLogoPfad = targetPath;
            await SettingsService.SaveStaffelSettingsAsync(_staffelSettings);

            SetPdfLogoStatus("PDF-Logo wurde hochgeladen und gespeichert.", false);
            _status = "Einstellungen gespeichert.";
        }
        catch (Exception ex)
        {
            SetPdfLogoStatus($"PDF-Logo-Upload fehlgeschlagen: {ex.Message}", true);
        }
    }

    private async Task ClearPdfLogoAsync()
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(_staffelSettings.PdfLogoPfad) && File.Exists(_staffelSettings.PdfLogoPfad))
            {
                File.Delete(_staffelSettings.PdfLogoPfad);
            }

            _staffelSettings.PdfLogoPfad = string.Empty;
            await SettingsService.SaveStaffelSettingsAsync(_staffelSettings);
            SetPdfLogoStatus("PDF-Logo wurde entfernt.", false);
        }
        catch (Exception ex)
        {
            SetPdfLogoStatus($"PDF-Logo konnte nicht entfernt werden: {ex.Message}", true);
        }
    }


}
