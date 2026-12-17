using Einsatzueberwachung.Domain.Models;
using Einsatzueberwachung.Server.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace Einsatzueberwachung.Server.Components.Pages;

public partial class EinstellungenErscheinungsbild
{
    [Inject] private BrowserPreferencesService BrowserPrefs { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    [Parameter] public EventCallback<bool> OnThemeChanged { get; set; }

    private bool _isEditingCustomTheme;
    private CustomTheme? _editingCustomTheme;

    private void StartNewCustomTheme()
    {
        _editingCustomTheme = new CustomTheme
        {
            Id = Guid.NewGuid().ToString(),
            Name = "Neues Theme",
            PrimaryColor = "#005D9E",
            SecondaryColor = "#FFED00",
            TertiaryColor = "#28A745",
            QuaternaryColor = "#FFFFFF"
        };
        _isEditingCustomTheme = true;
    }

    private void EditCustomTheme(CustomTheme theme)
    {
        _editingCustomTheme = new CustomTheme
        {
            Id = theme.Id,
            Name = theme.Name,
            PrimaryColor = theme.PrimaryColor,
            SecondaryColor = theme.SecondaryColor,
            TertiaryColor = theme.TertiaryColor,
            QuaternaryColor = theme.QuaternaryColor
        };
        _isEditingCustomTheme = true;
    }

    private void CancelEditCustomTheme()
    {
        _editingCustomTheme = null;
        _isEditingCustomTheme = false;
    }

    private async Task SaveCustomThemeAsync()
    {
        if (_editingCustomTheme is null)
        {
            return;
        }

        BrowserPrefs.Preferences.CustomThemes ??= new List<CustomTheme>();
        var existing = BrowserPrefs.Preferences.CustomThemes.FirstOrDefault(t => t.Id == _editingCustomTheme.Id);
        if (existing is null)
        {
            BrowserPrefs.Preferences.CustomThemes.Add(_editingCustomTheme);
        }
        else
        {
            existing.Name = _editingCustomTheme.Name;
            existing.PrimaryColor = _editingCustomTheme.PrimaryColor;
            existing.SecondaryColor = _editingCustomTheme.SecondaryColor;
            existing.TertiaryColor = _editingCustomTheme.TertiaryColor;
            existing.QuaternaryColor = _editingCustomTheme.QuaternaryColor;
        }

        if (BrowserPrefs.Preferences.ThemePreset == _editingCustomTheme.Id)
        {
            await SetThemePresetAsync(new ChangeEventArgs { Value = _editingCustomTheme.Id });
        }
        else
        {
            await BrowserPrefs.SaveAsync();
            await BrowserPrefs.SaveThemeToServerAsync();
        }

        _editingCustomTheme = null;
        _isEditingCustomTheme = false;
    }

    private async Task DeleteCustomThemeAsync(string id)
    {
        var customThemes = BrowserPrefs.Preferences.CustomThemes;
        var theme = customThemes?.FirstOrDefault(t => t.Id == id);
        if (theme is null || customThemes is null)
        {
            return;
        }

        customThemes.Remove(theme);
        if (BrowserPrefs.Preferences.ThemePreset == id)
        {
            await SetThemePresetAsync(new ChangeEventArgs { Value = ThemePresets.Nrw });
        }
        else
        {
            await BrowserPrefs.SaveAsync();
            await BrowserPrefs.SaveThemeToServerAsync();
        }
    }

    private async Task SetDesignModeAsync(bool darkMode)
    {
        if (BrowserPrefs.Preferences.ThemeMode != "Manual")
        {
            return;
        }

        BrowserPrefs.Update(p => p.IsDarkMode = darkMode);
        await BrowserPrefs.SaveAsync();
        await BrowserPrefs.SaveThemeToServerAsync();
        await OnThemeChanged.InvokeAsync(darkMode);
    }

    private async Task SetThemePresetAsync(ChangeEventArgs e)
    {
        BrowserPrefs.Update(p => p.ThemePreset = BrowserPreferencesService.NormalizeThemePreset(e.Value?.ToString()));
        await BrowserPrefs.SaveAsync();
        await BrowserPrefs.SaveThemeToServerAsync();
        await OnThemeChanged.InvokeAsync(BrowserPrefs.Preferences.IsDarkMode);
    }

    private async Task SetVisualIntensityAsync(ChangeEventArgs e)
    {
        BrowserPrefs.Update(p => p.VisualIntensity = BrowserPreferencesService.NormalizeVisualIntensity(e.Value?.ToString()));
        await BrowserPrefs.SaveAsync();
        await BrowserPrefs.SaveThemeToServerAsync();
        await OnThemeChanged.InvokeAsync(BrowserPrefs.Preferences.IsDarkMode);
    }

    private async Task SetControlSizeModeAsync(ChangeEventArgs e)
    {
        var selected = ControlSizeModes.Normalize(e.Value?.ToString());
        BrowserPrefs.Update(p => p.ControlSizeMode = selected);
        await BrowserPrefs.SaveAsync();
        await JS.InvokeVoidAsync("themeSync.setControlSizeMode", selected);
    }
}
