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
    private async Task PlayFirstWarningTestAsync()
    {
        var p = BrowserPrefs.Preferences;
        await PlayWarningTestAsync(
            p.FirstWarningSound,
            p.FirstWarningFrequency,
            repeat: false,
            repeatSeconds: 0,
            "Test für erste Warnung abgespielt.");
    }

    private async Task PlayCriticalWarningTestAsync()
    {
        var p = BrowserPrefs.Preferences;
        await PlayWarningTestAsync(
            p.SecondWarningSound,
            p.SecondWarningFrequency,
            p.RepeatSecondWarning,
            Math.Max(1, p.RepeatWarningIntervalSeconds),
            "Test für kritische Warnung gestartet.");
    }

    private async Task StopWarningTestAsync()
    {
        try
        {
            await JS.InvokeVoidAsync("layoutTools.stopWarningAlert");
            SetAudioTestStatus("Akustik-Test gestoppt.", false);
        }
        catch (Exception ex)
        {
            SetAudioTestStatus($"Test konnte nicht gestoppt werden: {ex.Message}", true);
        }
    }

    private async Task PlayWarningTestAsync(string soundType, int frequency, bool repeat, int repeatSeconds, string successMessage)
    {
        try
        {
            var started = await JS.InvokeAsync<bool>(
                "layoutTools.playWarningAlert",
                soundType,
                frequency,
                BrowserPrefs.Preferences.SoundVolume,
                repeat,
                repeatSeconds);

            if (!started)
            {
                SetAudioTestStatus("Audio ist im Browser blockiert. Bitte einmal auf die Seite klicken und erneut testen.", true);
                return;
            }

            SetAudioTestStatus(successMessage, false);
        }
        catch (Exception ex)
        {
            SetAudioTestStatus($"Akustik-Test fehlgeschlagen: {ex.Message}", true);
        }
    }

    private void SetAudioTestStatus(string message, bool isError)
    {
        _audioTestStatus = message;
        _audioTestError = isError;
    }


}
