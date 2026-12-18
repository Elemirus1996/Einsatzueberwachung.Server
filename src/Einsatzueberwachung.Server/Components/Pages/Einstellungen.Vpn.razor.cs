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
    [Inject] private LeitungAuthStore LeitungAuthStore { get; set; } = default!;
    [Inject] private VpnDeviceService VpnDevices { get; set; } = default!;
    [Inject] private VpnDeviceStore VpnDeviceStore { get; set; } = default!;
    [Inject] private Einsatzueberwachung.Domain.Interfaces.IAuditLogService AuditLog { get; set; } = default!;

    private sealed record VpnDeviceRow(VpnDevice Device, DateTime? LastHandshakeUtc);

    private VpnServerInfo? _vpnServer;
    private List<VpnDeviceRow> _vpnDevices = [];
    /// <summary>Aktives Personal fuer die feste Person je VPN-Geraet (EL-App, APP_API EL Abschnitt 4a)</summary>
    private List<PersonalEntry> _vpnPersonen = [];
    private string _vpnEndpoint = string.Empty;
    private string _vpnName = string.Empty;
    private int _vpnValidityDays;
    private string _vpnPassword = string.Empty;
    private bool _vpnBusy;
    private string _vpnMessage = string.Empty;
    private bool _vpnError;
    private VpnDeviceCreated? _vpnCreated;
    private string _vpnQrDataUrl = string.Empty;
    private string _vpnConfigDataUrl = string.Empty;
    private string _vpnConfigFileName = string.Empty;

    private async Task LoadVpnAsync()
    {
        if (!VpnDevices.IsAvailable) return;
        try
        {
            _vpnServer = await VpnDevices.GetServerInfoAsync();
            _vpnEndpoint = VpnDeviceStore.Endpoint;
            if (string.IsNullOrWhiteSpace(_vpnEndpoint) && _vpnServer is not null)
            {
                // Vorschlag: oeffentlicher Name der Team-Ansicht + WireGuard-Port
                var host = new Uri(string.IsNullOrWhiteSpace(_appSettings.MobileBaseUrl) ? Navigation.BaseUri
                    : (_appSettings.MobileBaseUrl.Contains("://") ? _appSettings.MobileBaseUrl : "https://" + _appSettings.MobileBaseUrl)).Host;
                _vpnEndpoint = $"{host}:{_vpnServer.ListenPort}";
            }
            var status = (await VpnDevices.GetStatusAsync()).ToDictionary(s => s.PublicKey, s => s.LastHandshakeUtc);
            _vpnDevices = VpnDeviceStore.Devices
                .Select(d => new VpnDeviceRow(d, status.GetValueOrDefault(d.PublicKey)))
                .OrderBy(d => d.Device.Name)
                .ToList();
            _vpnPersonen = SelectionListOrdering.OrderPersonnelByFirstName(
                (await MasterDataService.GetPersonalListAsync()).Where(p => p.IsActive)).ToList();
        }
        catch (Exception ex)
        {
            SetVpnMessage($"VPN-Status nicht lesbar: {ex.Message}", true);
        }
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>Feste Person des Geraets: die EL-App fragt dort nicht mehr, wer sie bedient, und ein Wechsel ist nicht moeglich</summary>
    private void VpnPersonSetzen(VpnDevice geraet, string? personId)
    {
        VpnDeviceStore.SetPerson(geraet.PublicKey, personId);
        var name = _vpnPersonen.FirstOrDefault(p => p.Id == personId)?.FullName;
        AuditLog.Log("VPN-Gerät Person zugeordnet", $"{geraet.Name}: {name ?? "bei Anmeldung wählen"}");
        SetVpnMessage(name is null ? $"{geraet.Name}: Person wird bei der Anmeldung gewählt." : $"{geraet.Name} gehört jetzt {name}.", false);
    }

    private void SaveVpnEndpoint()
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(_vpnEndpoint.Trim(), @"^[A-Za-z0-9.\-]+:\d{1,5}$"))
        {
            SetVpnMessage("Bitte als Name:Port angeben, z. B. staffel-musterstadt.mywire.org:51820.", true);
            return;
        }
        VpnDeviceStore.SetEndpoint(_vpnEndpoint);
        SetVpnMessage("Adresse gespeichert.", false);
    }

    private async Task CreateVpnDeviceAsync()
    {
        // Der QR-Code enthaelt einen privaten Schluessel – deshalb das Passwort trotz Anmeldung noch einmal
        if (!LeitungAuthStore.Verify(_vpnPassword))
        {
            SetVpnMessage("Das Passwort ist falsch.", true);
            return;
        }
        _vpnPassword = string.Empty;
        _vpnBusy = true;
        try
        {
            if (string.IsNullOrWhiteSpace(VpnDeviceStore.Endpoint)) SaveVpnEndpoint();
            var now = DateTime.UtcNow;
            DateTime? expires = _vpnValidityDays > 0 ? now.AddDays(_vpnValidityDays) : null;
            _vpnCreated = await VpnDevices.CreateAsync(_vpnName, expires, now);
            _vpnQrDataUrl = QrBild.DataUrl(_vpnCreated.ClientConfig);
            _vpnConfigDataUrl = "data:text/plain;charset=utf-8," + Uri.EscapeDataString(_vpnCreated.ClientConfig);
            _vpnConfigFileName = "einsatz-" + new string(_vpnCreated.Device.Name.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray()) + ".conf";
            _vpnName = string.Empty;
            SetVpnMessage(string.Empty, false);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            SetVpnMessage(ex.Message, true);
        }
        finally
        {
            _vpnBusy = false;
        }
    }

    private async Task CloseVpnCreated()
    {
        // Privaten Schluessel nicht laenger als noetig im Speicher halten
        _vpnCreated = null;
        _vpnQrDataUrl = _vpnConfigDataUrl = string.Empty;
        await LoadVpnAsync();
    }

    private async Task RemoveVpnDeviceAsync(VpnDevice device)
    {
        if (!await JS.InvokeAsync<bool>("confirm", $"„{device.Name}“ sperren? Das Gerät kommt danach nicht mehr ins VPN.")) return;
        try
        {
            await VpnDevices.RemoveAsync(device.PublicKey);
            SetVpnMessage($"„{device.Name}“ gesperrt.", false);
        }
        catch (InvalidOperationException ex)
        {
            SetVpnMessage(ex.Message, true);
        }
        await LoadVpnAsync();
    }

    private void SetVpnMessage(string message, bool isError)
    {
        _vpnMessage = message;
        _vpnError = isError;
    }

    private string _pwCurrent = string.Empty;
    private string _pwNew = string.Empty;
    private string _pwRepeat = string.Empty;
    private string _pwError = string.Empty;

    private Task ChangeLeitungPasswordAsync()
    {
        if (LeitungAuthStore.ChangePassword(_pwCurrent, _pwNew, _pwRepeat) is { } error)
        {
            _pwError = error;
            return Task.CompletedTask;
        }

        // Auch diese Anmeldung ist jetzt ungueltig – direkt mit dem neuen Passwort neu anmelden
        _pwCurrent = _pwNew = _pwRepeat = _pwError = string.Empty;
        Navigation.NavigateTo($"{LeitungAuth.LoginPath}?geaendert=true", forceLoad: true);
        return Task.CompletedTask;
    }


}
