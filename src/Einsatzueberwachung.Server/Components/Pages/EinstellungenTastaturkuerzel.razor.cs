using Einsatzueberwachung.Domain.Models;
using Einsatzueberwachung.Server.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Einsatzueberwachung.Server.Components.Pages;

public partial class EinstellungenTastaturkuerzel
{
    [Inject] private BrowserPreferencesService BrowserPrefs { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    [Parameter] public KeyboardShortcutPreferences? Shortcuts { get; set; }

    private KeyboardShortcutPreferences _shortcuts = new();
    private KeyboardShortcutPreferences? _shortcutsSource;
    private string? _recordingField;

    protected override void OnParametersSet()
    {
        if (ReferenceEquals(_shortcutsSource, Shortcuts))
        {
            return;
        }

        _shortcutsSource = Shortcuts;
        _shortcuts = CopyShortcuts(Shortcuts);
    }

    private async Task SetDisabledAsync(ChangeEventArgs args)
    {
        _shortcuts.Ausgeschaltet = args.Value is true;
        await SaveShortcutsAsync();
    }

    private void StartRecording(string field) => _recordingField = field;
    private void StopRecording() => _recordingField = null;

    private async Task RecordKey(KeyboardEventArgs args, string field)
    {
        if (args.Key is "Tab" or "Escape")
        {
            _recordingField = null;
            return;
        }

        var parts = new List<string>();
        if (args.CtrlKey) parts.Add("ctrl");
        if (args.ShiftKey) parts.Add("shift");
        if (args.AltKey) parts.Add("alt");
        parts.Add(args.Key.ToLower());

        SetShortcut(field, string.Join("+", parts));
        _recordingField = null;
        await SaveShortcutsAsync();
    }

    private void SetShortcut(string field, string value)
    {
        switch (field)
        {
            case "NavHome": _shortcuts.NavHome = value; break;
            case "NavKarte": _shortcuts.NavKarte = value; break;
            case "NavMonitor": _shortcuts.NavMonitor = value; break;
            case "NavStart": _shortcuts.NavStart = value; break;
            case "StepperUp": _shortcuts.StepperUp = value; break;
            case "StepperDown": _shortcuts.StepperDown = value; break;
        }
    }

    private async Task ResetShortcutAsync(string field)
    {
        var defaults = new KeyboardShortcutPreferences();
        SetShortcut(field, field switch
        {
            "NavHome" => defaults.NavHome,
            "NavKarte" => defaults.NavKarte,
            "NavMonitor" => defaults.NavMonitor,
            "NavStart" => defaults.NavStart,
            "StepperUp" => defaults.StepperUp,
            "StepperDown" => defaults.StepperDown,
            _ => string.Empty
        });
        await SaveShortcutsAsync();
    }

    private async Task ResetAllShortcutsAsync()
    {
        _shortcuts = new KeyboardShortcutPreferences { Ausgeschaltet = _shortcuts.Ausgeschaltet };
        await SaveShortcutsAsync();
    }

    private async Task SaveShortcutsAsync()
    {
        BrowserPrefs.Update(p => p.Shortcuts = _shortcuts);
        await BrowserPrefs.SaveAsync();
        await JS.InvokeVoidAsync("keyboardShortcuts.configure", new
        {
            aus = _shortcuts.Ausgeschaltet,
            navHome = _shortcuts.NavHome,
            navKarte = _shortcuts.NavKarte,
            navMonitor = _shortcuts.NavMonitor,
            navStart = _shortcuts.NavStart
        });
        await InvokeAsync(StateHasChanged);
    }

    private static KeyboardShortcutPreferences CopyShortcuts(KeyboardShortcutPreferences? source) =>
        source is null
            ? new KeyboardShortcutPreferences()
            : new KeyboardShortcutPreferences
            {
                Ausgeschaltet = source.Ausgeschaltet,
                NavHome = source.NavHome,
                NavKarte = source.NavKarte,
                NavMonitor = source.NavMonitor,
                NavStart = source.NavStart,
                StepperUp = source.StepperUp,
                StepperDown = source.StepperDown
            };

    private static string FormatShortcut(string shortcut)
    {
        if (string.IsNullOrWhiteSpace(shortcut)) return "–";
        return string.Join("+", shortcut.Split('+').Select(part => part switch
        {
            "ctrl" => "Ctrl",
            "shift" => "Shift",
            "alt" => "Alt",
            "arrowup" => "↑",
            "arrowdown" => "↓",
            "arrowleft" => "←",
            "arrowright" => "→",
            "escape" => "Esc",
            "enter" => "↵",
            "space" => "Leertaste",
            "backspace" => "⌫",
            "delete" => "Entf",
            "tab" => "Tab",
            var key => key.Length == 1 ? key.ToUpper() : key
        }));
    }
}
