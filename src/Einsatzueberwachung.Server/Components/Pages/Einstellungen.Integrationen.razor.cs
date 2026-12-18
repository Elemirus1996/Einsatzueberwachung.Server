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
    /// <summary>Lädt eine Kachel mit dem eingetragenen Esri-Schlüssel, um ihn vor dem Speichern zu prüfen.</summary>
    private async Task PruefeEsriAsync()
    {
        if (!EsriKacheln.Vorhanden(_appSettings.EsriApiKey))
        {
            _esriPruefung = "Kein Schlüssel eingetragen.";
            return;
        }
        _esriPruefungLaeuft = true;
        _esriPruefung = "Prüfe …";
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var antwort = await HttpClients.CreateClient("OsmTiles").GetAsync(EsriKacheln.PruefAdresse(_appSettings.EsriApiKey), cts.Token);
            var text = await antwort.Content.ReadAsStringAsync(cts.Token);
            _esriPruefung = antwort.IsSuccessStatusCode && !text.Contains("\"error\"")
                ? "Schlüssel funktioniert. Bitte noch speichern."
                : "Esri lehnt den Schlüssel ab (falsch kopiert, abgelaufen oder ohne Berechtigung „Basemaps“?).";
        }
        catch (Exception)
        {
            _esriPruefung = "Esri ist nicht erreichbar. Internetverbindung des Servers prüfen.";
        }
        finally { _esriPruefungLaeuft = false; }
    }
    private bool _diveraTestBusy;
    private string _diveraTestStatus = string.Empty;
    private bool _diveraTestError;
    private bool _diveraSimulationBusy;
    private bool _diveraSimulationSubscribed;

    // Die LiveTracking-App haengt /api/CollarWebhook/... selbst an – daher die Basisadresse ohne Schraegstrich am Ende
    private string LiveTrackingServerUrl => Navigation.BaseUri.TrimEnd('/');

    [Inject] private LiveTrackingAccess LiveTrackingAccess { get; set; } = default!;

    private string _liveTrackingCode = string.Empty;
    private bool _liveTrackingNoFingerprint;

    private async Task LoadLiveTrackingCodeAsync()
    {
        // Fingerabdruck des Zertifikats, das dieser Browser gerade sieht – genau das bekommt auch die App
        var baseUri = new Uri(Navigation.BaseUri);
        var fingerprint = await ServerCertificateProbe.GetSha256Async(baseUri);
        _liveTrackingNoFingerprint = fingerprint is null && baseUri.Scheme == Uri.UriSchemeHttps;
        _liveTrackingCode = LiveTrackingAccess.BuildConnectionCode(LiveTrackingServerUrl, fingerprint);
        await InvokeAsync(StateHasChanged);
    }

    private async Task RegenerateLiveTrackingKeyAsync()
    {
        var confirmed = await JS.InvokeAsync<bool>("confirm",
            "Neuen API-Schlüssel erzeugen? Die LiveTracking-App verbindet sich danach erst wieder mit dem neuen Verbindungscode.");
        if (!confirmed) return;

        LiveTrackingAccess.Regenerate();
        await LoadLiveTrackingCodeAsync();
        _copyFeedback = "Neuer Schlüssel erzeugt – Verbindungscode in der App neu eintragen.";
    }

    private string _copyFeedback = string.Empty;

    private async Task CopyToClipboardAsync(string text, string label)
    {
        try
        {
            await JS.InvokeVoidAsync("navigator.clipboard.writeText", text);
            _copyFeedback = $"{label} kopiert.";
        }
        catch (JSException)
        {
            // Zwischenablage nur ueber HTTPS verfuegbar – Feld ist markierbar
            _copyFeedback = "Kopieren nicht möglich – bitte das Feld anklicken und mit Strg+C kopieren.";
        }
    }

    // ── Traccar testen ────────────────────────────────────────────────
    [Inject] private TraccarTestService TraccarTest { get; set; } = default!;
    [Inject] private Microsoft.Extensions.Options.IOptionsMonitor<TeamMobileOptions> TeamMobileOptionen { get; set; } = default!;
    private string? _traccarTestKennung;
    private string _traccarTestEndpoint = string.Empty;
    private string _traccarTestLink = string.Empty;
    private string _traccarTestQr = string.Empty;
    private bool _traccarTestAbonniert;

    private void NeuerTraccarTest()
    {
        // Oeffentliche Adresse (wie im Team-QR-Code), sonst die Adresse dieser Seite
        var basis = !string.IsNullOrWhiteSpace(_appSettings.MobileBaseUrl) ? _appSettings.MobileBaseUrl
            : !string.IsNullOrWhiteSpace(TeamMobileOptionen.CurrentValue.PublicBaseUrl) ? TeamMobileOptionen.CurrentValue.PublicBaseUrl!
            : Navigation.BaseUri;
        _traccarTestEndpoint = basis.TrimEnd('/') + "/api/team-mobile/traccar";
        _traccarTestKennung = TraccarTest.NeueKennung(DateTime.UtcNow);
        _traccarTestLink = TraccarTestService.EinrichtungsLink(_traccarTestEndpoint, _traccarTestKennung, _appSettings);
        _traccarTestQr = QrBild.DataUrl(_traccarTestLink);
        if (!_traccarTestAbonniert)
        {
            TraccarTest.Geaendert += OnTraccarTestEmpfang;
            _traccarTestAbonniert = true;
        }
    }

    private void OnTraccarTestEmpfang() => _ = InvokeAsync(StateHasChanged);
    private void OnDiveraSimulationChanged() => _ = InvokeAsync(StateHasChanged);

    public void Dispose()
    {
        if (_traccarTestAbonniert) TraccarTest.Geaendert -= OnTraccarTestEmpfang;
        if (_diveraSimulationSubscribed) DiveraTestSimulation.StateChanged -= OnDiveraSimulationChanged;
    }

    private async Task StartDiveraSimulationAsync()
    {
        _diveraSimulationBusy = true;
        _diveraTestStatus = string.Empty;
        try
        {
            await DiveraTestSimulation.StartTestAlarmAsync();
            await DiveraResourceSync.SyncActiveAlarmResponsesAsync();
        }
        finally
        {
            _diveraSimulationBusy = false;
        }
    }

    private async Task StopDiveraSimulationAsync()
    {
        _diveraSimulationBusy = true;
        try
        {
            await DiveraTestSimulation.StopTestAlarmAsync();
            await DiveraResourceSync.SyncActiveAlarmResponsesAsync();
        }
        finally
        {
            _diveraSimulationBusy = false;
        }
    }

    private bool _diveraRueckmeldungenBusy;
    private string _diveraRueckmeldungenStatus = string.Empty;
    private bool _diveraRueckmeldungenFehler;

    private async Task LadeDiveraRueckmeldungenAsync()
    {
        _diveraRueckmeldungenBusy = true;
        _diveraRueckmeldungenStatus = string.Empty;
        _diveraRueckmeldungenFehler = false;
        try
        {
            if (!DiveraService.IsConfigured)
            {
                _diveraRueckmeldungenStatus = "DIVERA ist nicht eingerichtet: API-Key eintragen, speichern und Verbindung testen.";
                _diveraRueckmeldungenFehler = true;
                return;
            }

            var pull = await DiveraService.PullAllAsync();
            if (pull is null || pull.StatusDefinitions.Count == 0)
            {
                _diveraRueckmeldungenStatus = "DIVERA hat keine Rückmeldestatus geliefert.";
                _diveraRueckmeldungenFehler = true;
                return;
            }

            var vorher = _appSettings.DiveraRueckmeldungRegeln.Select(r => r.StatusId).ToHashSet();
            _appSettings.DiveraRueckmeldungRegeln = DiveraRueckmeldungen.Zusammenfuehren(
                _appSettings.DiveraRueckmeldungRegeln, pull.StatusDefinitions.Values.OrderBy(d => d.Id));
            var neu = _appSettings.DiveraRueckmeldungRegeln.Count(r => !vorher.Contains(r.StatusId));
            _diveraRueckmeldungenStatus = $"{pull.StatusDefinitions.Count} Status geladen, davon {neu} neu. Bitte prüfen und speichern.";
        }
        catch (Exception ex)
        {
            _diveraRueckmeldungenStatus = $"Laden fehlgeschlagen: {ex.Message}";
            _diveraRueckmeldungenFehler = true;
        }
        finally
        {
            _diveraRueckmeldungenBusy = false;
        }
    }

    private static string FarbeCss(string farbe)
    {
        var hex = (farbe ?? string.Empty).TrimStart('#');
        return hex.Length is 6 or 3 && hex.All(Uri.IsHexDigit) ? $"#{hex}" : "transparent";
    }

    private async Task TestDiveraConnectionAsync()
    {
        _diveraTestBusy = true;
        _diveraTestStatus = string.Empty;
        _diveraTestError = false;

        try
        {
            // Zuerst aktuelle Settings speichern damit DiveraService den neuen Key hat
            await SettingsService.SaveAppSettingsAsync(_appSettings);
            await DiveraService.RefreshConfigurationAsync();

            if (!DiveraService.IsConfigured)
            {
                _diveraTestStatus = "Bitte API-Key eingeben und Integration aktivieren.";
                _diveraTestError = true;
                return;
            }

            var success = await DiveraService.TestConnectionAsync();
            if (success)
            {
                _diveraTestStatus = "Verbindung erfolgreich! Divera 24/7 ist erreichbar.";
                _diveraTestError = false;
            }
            else
            {
                _diveraTestStatus = "Verbindung fehlgeschlagen. Bitte API-Key prüfen.";
                _diveraTestError = true;
            }
        }
        catch (Exception ex)
        {
            _diveraTestStatus = $"Fehler: {ex.Message}";
            _diveraTestError = true;
        }
        finally
        {
            _diveraTestBusy = false;
        }
    }


}
