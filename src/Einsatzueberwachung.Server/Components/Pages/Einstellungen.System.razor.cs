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
    private async Task CheckForUpdatesAsync()
    {
        _updateStatus = UpdateService.GetStatusSnapshot();
        await InvokeAsync(StateHasChanged);

        try
        {
            await UpdateService.CheckForUpdatesAsync();
        }
        catch (Exception ex)
        {
            _updateStatus.LastError = ex.Message;
            _updateStatus.LastMessage = "Update-Prüfung fehlgeschlagen";
        }
        finally
        {
            _updateStatus = UpdateService.GetStatusSnapshot();
            await InvokeAsync(StateHasChanged);
        }
    }

    private async Task InstallUpdateAsync()
    {
        _updateStatus = UpdateService.GetStatusSnapshot();
        await InvokeAsync(StateHasChanged);

        try
        {
            await UpdateService.InstallLatestAsync();
        }
        catch (Exception ex)
        {
            _updateStatus.LastError = ex.Message;
            _updateStatus.LastMessage = "Update fehlgeschlagen";
        }
        finally
        {
            _updateStatus = UpdateService.GetStatusSnapshot();
            await InvokeAsync(StateHasChanged);
        }
    }

    private string DisplayLatestVersion()
    {
        return string.IsNullOrWhiteSpace(_updateStatus.LatestVersion) ? "-" : _updateStatus.LatestVersion;
    }

    private static string DisplayDateTime(DateTime? value)
    {
        return value.HasValue ? value.Value.ToString("dd.MM.yyyy HH:mm") : "-";
    }

    // ── Systemzustand (Zertifikat, Backup, Speicher, Divera, Uhr) ─────────
    [Inject] private SystemZustandService SystemZustand { get; set; } = default!;
    private bool _systemPruefBusy;

    private async Task PruefeSystemAsync()
    {
        _systemPruefBusy = true;
        try { await SystemZustand.PruefenAsync(); }
        finally { _systemPruefBusy = false; }
    }


}
