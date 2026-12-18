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
    [Inject] private ISettingsService SettingsService { get; set; } = default!;
    [Inject] private Einsatzueberwachung.Server.Security.PublicAccess PublicAccess { get; set; } = default!;
    [Inject] private IEinsatzService EinsatzService { get; set; } = default!;
    [Inject] private IMasterDataService MasterDataService { get; set; } = default!;
    [Inject] private IExcelExportService ExcelExportService { get; set; } = default!;
    [Inject] private IArchivService ArchivService { get; set; } = default!;
    [Inject] private GitHubUpdateService UpdateService { get; set; } = default!;
    [Inject] private BrowserPreferencesService BrowserPrefs { get; set; } = default!;
    [Inject] private ITimeService TimeService { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private IDiveraService DiveraService { get; set; } = default!;
    [Inject] private DiveraTestSimulationService DiveraTestSimulation { get; set; } = default!;
    [Inject] private DiveraResourceSyncService DiveraResourceSync { get; set; } = default!;
    [Inject] private LoeschfristenService Loeschen { get; set; } = default!;

    // Rueckfrage, bevor neue Loeschfristen sofort Daten im Archiv entfernen (#151)
    private int? _loeschRueckfrage;
    private bool _loeschBestaetigt;

    private async Task LoeschenBestaetigenAsync()
    {
        _loeschBestaetigt = true;
        await SaveAsync();
    }

    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private string _appVersion =
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "?";

    private StaffelSettings _staffelSettings = new();
    private AppSettings _appSettings = new();
    private string _status = string.Empty;
    private string _currentServerTime = string.Empty;
    private string _dataDirectory = string.Empty;
    private string _reportDirectory = string.Empty;
    private string _mobileUrl = string.Empty;
    // QR fuer die Anmeldung der EL-App (Idee 6.3): interne Adresse ohne Passwort; null ohne HTTPS
    private string? _elAppAdresse;
    private string? _elAppQr;
    private string _sessionImportJson = string.Empty;
    private string _maintenanceStatus = string.Empty;
    private bool _maintenanceError;
    private bool _isImportingStammdaten;
    private string _stammdatenImportStatus = string.Empty;
    private bool _stammdatenImportError;
    private string _logoStatus = string.Empty;
    private bool _logoStatusIsError;
    private string _pdfLogoStatus = string.Empty;
    private bool _pdfLogoStatusIsError;
    private string _audioTestStatus = string.Empty;
    private bool _audioTestError;

    private UpdateRuntimeStatus _updateStatus = new();
    private string _quickNoteTemplatesText = string.Empty;
    private List<string> _quickNoteList = new();

    // Divera 24/7 Felder
    private bool _showDiveraKey;
    private bool _showEsriKey;
    private bool _esriPruefungLaeuft;
    private string _esriPruefung = string.Empty;
    [Inject] private IHttpClientFactory HttpClients { get; set; } = default!;

    // Aktenregister-State
    [SupplyParameterFromQuery(Name = "tab")] private string? TabFromQuery { get; set; }
    private SettingsTab _activeTab = SettingsTab.Staffel;
    private bool _showSavedToast;

    private enum SettingsTab
    {
        Staffel,
        Einsatzbetrieb,
        Erscheinungsbild,
        Tastenkuerzel,
        Integration,
        System,
        Wartung
    }

    // ── Status-Badge-Helpers ───────────────────────────────────────────

    private bool StaffelComplete =>
        !string.IsNullOrWhiteSpace(_staffelSettings.StaffelName)
        && !string.IsNullOrWhiteSpace(_staffelSettings.StaffelAdresse)
        && !string.IsNullOrWhiteSpace(_staffelSettings.StaffelTelefon)
        && !string.IsNullOrWhiteSpace(_staffelSettings.StaffelEmail);

    private int IntegrationActiveCount =>
        ((_appSettings.DiveraEnabled && !string.IsNullOrWhiteSpace(_appSettings.DiveraAccessKey)) || DiveraTestSimulation.IsActive ? 1 : 0)
        + 1; // GPS-Livetracking immer "verfügbar" (Download-Link), zählt als 1

    private bool UpdateAvailable => _updateStatus.UpdateAvailable;

    private int? BackupAgeDays
    {
        get
        {
            if (_appSettings.LastBackupAt is null) return null;
            return (int)Math.Floor((TimeService.Now - _appSettings.LastBackupAt.Value).TotalDays);
        }
    }

    private string BackupAgeLabel
    {
        get
        {
            var d = BackupAgeDays;
            if (d is null) return "nie";
            if (d == 0) return "heute";
            if (d == 1) return "gestern";
            return $"vor {d}T";
        }
    }

    private string BackupAgeSeverity
    {
        get
        {
            var d = BackupAgeDays;
            if (d is null) return "danger";
            if (d <= 7) return "ok";
            if (d <= 30) return "warning";
            return "danger";
        }
    }

    protected override async Task OnInitializedAsync()
    {
        _staffelSettings = await SettingsService.GetStaffelSettingsAsync();
        _appSettings = await SettingsService.GetAppSettingsAsync();
        EnsureQuickNoteTemplatesInitialized(_appSettings);
        _quickNoteTemplatesText = string.Join(Environment.NewLine, _appSettings.QuickNoteTemplates);
        _quickNoteList = new List<string>(_appSettings.QuickNoteTemplates);
        _currentServerTime = TimeService.Now.ToString("dd.MM.yyyy HH:mm:ss");
        _dataDirectory = AppPathResolver.GetDataDirectory();
        _reportDirectory = AppPathResolver.GetReportDirectory();
        _mobileUrl = new Uri(new Uri(Navigation.BaseUri), "mobile/").ToString();
        _elAppAdresse = ElAppQr.Inhalt(Navigation.BaseUri);
        _elAppQr = _elAppAdresse is null ? null : QrBild.DataUrl(_elAppAdresse);
        _updateStatus = UpdateService.GetStatusSnapshot();
        if (!_diveraSimulationSubscribed)
        {
            DiveraTestSimulation.StateChanged += OnDiveraSimulationChanged;
            _diveraSimulationSubscribed = true;
        }

        ApplyTabFromQuery();
    }

    protected override void OnParametersSet()
    {
        ApplyTabFromQuery();
    }

    private void ApplyTabFromQuery()
    {
        if (string.IsNullOrWhiteSpace(TabFromQuery)) return;
        if (Enum.TryParse<SettingsTab>(TabFromQuery, ignoreCase: true, out var parsed))
            _activeTab = parsed;
    }

    private void SetActiveTab(SettingsTab tab)
    {
        _activeTab = tab;
        var url = Navigation.GetUriWithQueryParameter("tab", tab.ToString().ToLowerInvariant());
        Navigation.NavigateTo(url, forceLoad: false, replace: true);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await LadeSpeicherBeiBedarfAsync();
        if (!firstRender) return;
        // Zertifikat abfragen und VPN-Status lesen kann einige Sekunden dauern – nicht beim ersten Rendern blockieren
        _ = LoadLiveTrackingCodeAsync();
        _ = LoadVpnAsync();
        // BrowserPrefs aus localStorage laden (vom MainLayout ggf. bereits geladen)
        await BrowserPrefs.LoadAsync();
        StateHasChanged();
    }

    /// <summary>Vorlage der Datenschutzerklaerung fuer die App einfuegen (#148); nur wenn noch kein Text da ist</summary>
    /// <summary>Text eines Absatzes der Versionshinweise mit **fett** und `Code`, ohne HTML einzubetten</summary>
    private static RenderFragment InlineText(IReadOnlyList<Versionshinweise.Teil> teile) => builder =>
    {
        foreach (var teil in teile)
        {
            if (teil.Fett || teil.Code)
            {
                builder.OpenElement(0, teil.Code ? "code" : "strong");
                builder.AddContent(1, teil.Text);
                builder.CloseElement();
            }
            else
            {
                builder.AddContent(2, teil.Text);
            }
        }
    };

    /// <summary>Abbruchgründe als Text, eine Zeile je Grund; leer = Vorgabe</summary>
    private string AbbruchgruendeText
    {
        get => string.Join("\n", _appSettings.Abbruchgruende ?? AbschlussAngaben.StandardAbbruchgruende.ToList());
        set
        {
            var liste = (value ?? "").Split('\n').Select(z => z.Trim()).Where(z => z.Length > 0)
                .Select(z => z.Length > AbschlussAngaben.MaxTextLaenge ? z[..AbschlussAngaben.MaxTextLaenge] : z)
                .Distinct().Take(30).ToList();
            _appSettings.Abbruchgruende = liste.Count == 0 ? null : liste;
        }
    }

    private const string PacklisteBeispiel = "Persönlich:\nStirnlampe mit Ersatzakku\nRegenjacke\nHund:\nWasser und Napf\nKenndecke";

    private void DatenschutzVorlageEinfuegen()
    {
        if (!string.IsNullOrWhiteSpace(_appSettings.AppDatenschutzText)) return;
        if (string.IsNullOrWhiteSpace(_appSettings.AppDatenschutzTitel)) _appSettings.AppDatenschutzTitel = AppDatenschutzAntwort.VorlageTitel;
        _appSettings.AppDatenschutzText = AppDatenschutzAntwort.Vorlage;
    }

    private async Task SaveAsync()
    {
        var betroffen = await Loeschen.BetroffenAsync(_appSettings, Ortszeit.Jetzt);
        if (betroffen > 0 && !_loeschBestaetigt)
        {
            _loeschRueckfrage = betroffen;
            return;
        }
        _loeschRueckfrage = null;
        _loeschBestaetigt = false;

        // --- Server-globale Einstellungen (Timer, Updates, Schnell-Notizen) ---
        _appSettings.QuickNoteTemplates = _quickNoteList
            .Select(t => t.Trim())
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (_appSettings.QuickNoteTemplates.Count == 0)
        {
            _appSettings.QuickNoteTemplates = GetDefaultQuickNoteTemplates();
            _quickNoteList = new List<string>(_appSettings.QuickNoteTemplates);
        }
        _quickNoteTemplatesText = string.Join(Environment.NewLine, _appSettings.QuickNoteTemplates);

        await SettingsService.SaveStaffelSettingsAsync(_staffelSettings);
        await SettingsService.SaveAppSettingsAsync(_appSettings);
        if (!_appSettings.RessourcenverwaltungAktiv) EinsatzService.ClearEinsatzResources();
        DiveraResourceSync.RequestSync();
        if (betroffen > 0) await Loeschen.AusfuehrenAsync(Ortszeit.Jetzt); // bestaetigt: nicht bis zum naechsten Tageslauf warten

        // Divera-Konfiguration sofort uebernehmen
        await DiveraService.RefreshConfigurationAsync();

        // Zeitzone sofort neu laden, damit neue Zeitstempel korrekt sind
        TimeService.Refresh();
        _currentServerTime = TimeService.Now.ToString("dd.MM.yyyy HH:mm:ss");

        // --- Browser-lokale Einstellungen (Theme + Sound) ---
        var prefs = BrowserPrefs.Preferences;
        prefs.ThemePreset = BrowserPreferencesService.NormalizeThemePreset(prefs.ThemePreset);
        prefs.VisualIntensity = BrowserPreferencesService.NormalizeVisualIntensity(prefs.VisualIntensity);

        // Scheduled-Modus: Dark/Light sofort berechnen
        if (prefs.ThemeMode == "Scheduled")
        {
            if (TimeSpan.TryParse(prefs.DarkModeStartTime, out var start)
                && TimeSpan.TryParse(prefs.DarkModeEndTime, out var end))
            {
                var now = Ortszeit.Jetzt.TimeOfDay;
                prefs.IsDarkMode = start < end
                    ? now >= start && now < end
                    : now >= start || now < end;
            }
        }

        await BrowserPrefs.SaveAsync();
        await BrowserPrefs.SaveThemeToServerAsync();

        // Theme im Browser sofort anwenden
        if (prefs.ThemeMode == "Auto")
        {
            await ApplyThemeStateAsync(prefs.IsDarkMode);
            await JS.InvokeVoidAsync("themeSync.watchSystemTheme");
        }
        else
        {
            await JS.InvokeVoidAsync("themeSync.stopWatchingSystemTheme");
            await ApplyThemeStateAsync(prefs.IsDarkMode);
        }

        _status = "Einstellungen gespeichert.";
        _showSavedToast = true;
        SetLogoStatus(string.Empty, false);
        SetPdfLogoStatus(string.Empty, false);
        _ = HideToastAfterDelayAsync();
    }

    private async Task HideToastAfterDelayAsync()
    {
        await Task.Delay(2400);
        _showSavedToast = false;
        await InvokeAsync(StateHasChanged);
    }

    private async Task ApplyThemeStateAsync(bool isDark)
    {
        await JS.InvokeVoidAsync("themeSync.setThemeState", new
        {
            isDark,
            preset = BrowserPrefs.Preferences.ThemePreset,
            intensity = BrowserPrefs.Preferences.VisualIntensity
        });
    }

    private string GetDownloadUrl(string relativePath)
    {
        return new Uri(new Uri(Navigation.BaseUri), relativePath.TrimStart('/')).ToString();
    }

    private static void EnsureQuickNoteTemplatesInitialized(AppSettings settings)
    {
        settings.QuickNoteTemplates ??= GetDefaultQuickNoteTemplates();

        if (settings.QuickNoteTemplates.Count == 0)
        {
            settings.QuickNoteTemplates = GetDefaultQuickNoteTemplates();
        }
    }

    private static List<string> ParseQuickNoteTemplates(string raw)
    {
        return raw
            .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static List<string> GetDefaultQuickNoteTemplates()
    {
        return new List<string>
        {
            "ELW Ankunft Einsatzstelle",
            "ELW verlässt Einsatzstelle",
            "Team vor Ort eingetroffen",
            "Lagemeldung an Leitstelle",
            "Suche gestartet",
            "Suche beendet"
        };
    }

}
