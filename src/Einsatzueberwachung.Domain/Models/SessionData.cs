// Quelle: WPF-Projekt Models/SessionData.cs
// Session-/Stammdaten für die Anwendung (Personal, Hunde, Einstellungen)

using System.Collections.Generic;

namespace Einsatzueberwachung.Domain.Models
{
    public class SessionData
    {
        public List<PersonalEntry> PersonalList { get; set; }
        public List<DogEntry> DogList { get; set; }
        public List<DroneEntry> DroneList { get; set; }
        public List<ChecklistTemplate> ChecklistTemplates { get; set; }
        public StaffelSettings StaffelSettings { get; set; }
        public AppSettings AppSettings { get; set; }

        public SessionData()
        {
            PersonalList = new List<PersonalEntry>();
            DogList = new List<DogEntry>();
            DroneList = new List<DroneEntry>();
            ChecklistTemplates = new List<ChecklistTemplate>();
            StaffelSettings = new StaffelSettings();
            AppSettings = new AppSettings();
        }
    }

    public class StaffelSettings
    {
        public string StaffelName { get; set; }
        public string StaffelAdresse { get; set; }
        public string StaffelTelefon { get; set; }
        public string StaffelEmail { get; set; }
        public string StaffelLogoPfad { get; set; }
        public string PdfLogoPfad { get; set; }

        public StaffelSettings()
        {
            StaffelName = string.Empty;
            StaffelAdresse = string.Empty;
            StaffelTelefon = string.Empty;
            StaffelEmail = string.Empty;
            StaffelLogoPfad = string.Empty;
            PdfLogoPfad = string.Empty;
        }
    }

    public class AppSettings
    {
        public string Theme { get; set; }
        public bool IsDarkMode { get; set; }
        public string ThemeMode { get; set; } // "Manual", "Auto", "Scheduled"
        public TimeSpan DarkModeStartTime { get; set; }
        public TimeSpan DarkModeEndTime { get; set; }
        public string ThemePreset { get; set; }
        public string VisualIntensity { get; set; }
        public List<CustomTheme> CustomThemes { get; set; }
        public int DefaultFirstWarningMinutes { get; set; }
        public int DefaultSecondWarningMinutes { get; set; }
        public string UpdateUrl { get; set; }
        public bool AutoCheckUpdates { get; set; }
        public string GitHubToken { get; set; }
        
        // Sound-Einstellungen
        public bool SoundAlertsEnabled { get; set; }
        public int SoundVolume { get; set; } // 0-100
        public string FirstWarningSound { get; set; } // "beep", "bell", "alarm", "double", "chime", "pulse", "siren", "triple", "klaxon", "rising", "file_funk", "file_glocke", "file_kritisch"
        public string SecondWarningSound { get; set; }
        public int FirstWarningFrequency { get; set; } // Hz für Beep-Töne
        public int SecondWarningFrequency { get; set; }
        public bool RepeatSecondWarning { get; set; } // Wiederhole kritische Warnung
        public int RepeatWarningIntervalSeconds { get; set; }
        public List<string> QuickNoteTemplates { get; set; }

        // Zeitzone für Server-seitige Zeitstempel (IANA-ID, z.B. "Europe/Berlin")
        public string TimeZoneId { get; set; }

        // Karten-Standardposition
        public double MapDefaultLat { get; set; }
        public double MapDefaultLng { get; set; }
        public int MapDefaultZoom { get; set; }

        // Pausen-Konfiguration für Hundeteams
        public int PauseThresholdMinutes { get; set; }
        public int PauseMinutesShortRun { get; set; }
        public int PauseMinutesLongRun { get; set; }

        // Monitoring für GPS-Halsbänder (aktive Suche)
        public int CollarNoSignalTimeoutSeconds { get; set; }

        /// <summary>Team-Handy (Traccar/Team-Seite): Warnung, wenn während der Suche so lange keine Position kommt</summary>
        public int PhoneNoSignalTimeoutSeconds { get; set; }

        // Traccar Client auf den Team-Handys – gilt fuer den Einrichtungslink, der bei jedem Einsatz neu angetippt wird.
        // Sparsam voreingestellt (#110): ein vergessenes Traccar kostet nach dem Einsatz kaum Akku.
        /// <summary>highest | high | medium | low</summary>
        public string TraccarGenauigkeit { get; set; } = "high";
        public int TraccarIntervallSekunden { get; set; } = 20;
        public int TraccarMindestabstandMeter { get; set; } = 10;
        /// <summary>Liegt das Handy still, drosselt Traccar die Ortung (wichtigster Akku-Hebel nach dem Einsatz)</summary>
        public bool TraccarStillstandErkennen { get; set; } = true;
        /// <summary>Prozessor wachhalten – zuverlaessiger auf manchen Android-Geraeten, kostet deutlich Akku</summary>
        public bool TraccarWachhalten { get; set; }

        /// <summary>Tracking-App (#110): gepufferte Positionen gesammelt alle so viele Sekunden hochladen</summary>
        public int AppUploadSekunden { get; set; } = 60;

        /// <summary>Tracking-App (#133): Teams duerfen die Suche selbst starten, pausieren und beenden</summary>
        public bool AppTeamsSteuernSuche { get; set; } = true;

        /// <summary>Ressourcenverwaltung (#168): Check-in von Personen und Hunden, Startsperre und DIVERA-Übernahme. Standard aus, die Staffel schaltet sie bewusst ein.</summary>
        public bool RessourcenverwaltungAktiv { get; set; }

        /// <summary>Datenschutzerklaerung der Staffel fuer die App (#148); leer = keine hinterlegt</summary>
        public string? AppDatenschutzTitel { get; set; }
        public string? AppDatenschutzText { get; set; }
        /// <summary>Wird beim Speichern gesetzt (AppDatenschutz.Aktualisieren), nicht von Hand</summary>
        public string? AppDatenschutzVersion { get; set; }
        public DateTime? AppDatenschutzStandUtc { get; set; }

        /// <summary>Packliste der Staffel fuer die App (APP_API Team Abschnitt 14): eine Zeile je Punkt, „Gruppe:“ beginnt eine Gruppe; leer = keine</summary>
        public string? AppPacklisteText { get; set; }
        /// <summary>Wird beim Speichern gesetzt (AppPackliste.Aktualisieren), nicht von Hand</summary>
        public string? AppPacklisteVersion { get; set; }
        public DateTime? AppPacklisteStandUtc { get; set; }

        /// <summary>Abbruchgründe für Trails beim Einsatzende (APP_API EL Abschnitt 10); leer = Vorgabe (AbschlussAngaben.StandardAbbruchgruende)</summary>
        public List<string>? Abbruchgruende { get; set; }

        // Loeschfristen im Archiv in Tagen ab Einsatzende (#151); null = nicht automatisch loeschen (ab Werk)
        public int? LoeschfristLaufwegeTage { get; set; }
        public int? LoeschfristNotizenTage { get; set; }
        public int? LoeschfristVermissteTage { get; set; }
        /// <summary>Gemeinsame Frist fuer Uebungen; null = wie bei Einsaetzen</summary>
        public int? LoeschfristUebungenTage { get; set; }

        // Karten-Marker Symbole
        // Collar: "paw" | "dog" | "bone" | "dot" | "crosshairs" | "location-arrow"
        // Human:  "phone" | "person" | "person_walking" | "radio" | "dot"
        public string CollarMarkerIcon { get; set; }
        public string HumanMarkerIcon { get; set; }
        public string CollarTrackColorMode { get; set; }
        public string CollarMarkerColorMode { get; set; }

        /// <summary>Gibt den konfigurierten Collar-Marker-Icon-Typ zurück (nie null/leer).</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public string CollarMarkerIconOrDefault =>
            string.IsNullOrWhiteSpace(CollarMarkerIcon) ? "paw" : CollarMarkerIcon;

        /// <summary>Gibt den konfigurierten Human-Marker-Icon-Typ zurück (nie null/leer).</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public string HumanMarkerIconOrDefault =>
            string.IsNullOrWhiteSpace(HumanMarkerIcon) ? "person_walking" : HumanMarkerIcon;

        [System.Text.Json.Serialization.JsonIgnore]
        public string CollarTrackColorModeOrDefault =>
            CollarColorModeOrDefault(CollarTrackColorMode, "black");

        [System.Text.Json.Serialization.JsonIgnore]
        public string CollarMarkerColorModeOrDefault =>
            CollarColorModeOrDefault(CollarMarkerColorMode, "area-black-outline");

        private static string CollarColorModeOrDefault(string? value, string defaultValue) =>
            value is "black" or "contrast" or "area" or "area-dots" or "area-black-outline" or "area-white-outline" or "black-white-outline" or "area-cased" or "black-cased" ? value : defaultValue;

        // Warnzentrum-Regelkonfiguration (keyed by WarningEntry.Source)
        public Dictionary<string, WarningRuleConfig> WarningRules { get; set; } = new();

        // Divera 24/7 Integration
        public bool DiveraEnabled { get; set; }
        /// <summary>Staffel/Einheit API-Key — fuer Alarmabfrage (Web-API-Accesskey)</summary>
        public string DiveraAccessKey { get; set; }
        public string DiveraBaseUrl { get; set; }

        /// <summary>Poll-Intervall wenn KEIN Alarm aktiv ist (Standard: 600 = 10 Minuten)</summary>
        public int DiveraPollIntervalIdleSeconds { get; set; }

        /// <summary>Poll-Intervall wenn ein Alarm aktiv ist (Standard: 60 = 1 Minute)</summary>
        public int DiveraPollIntervalActiveSeconds { get; set; }

        /// <summary>Rückmeldestatus der Staffel aus DIVERA mit Einstellung „zählt als Zusage“ und Check-in-Status; leer = eingebaute Erkennung</summary>
        public List<Divera.DiveraRueckmeldungRegel> DiveraRueckmeldungRegeln { get; set; } = new();

        /// <summary>Zeitpunkt des letzten Daten-Backups (ZIP-Download). Null = noch nie.</summary>
        public DateTime? LastBackupAt { get; set; }

        /// <summary>
        /// Öffentliche Basis-URL für den Team-Mobile QR-Code (z.B. https://staffel-musterstadt.mywire.org).
        /// Wenn leer, wird die URL aus dem Request abgeleitet.
        /// </summary>
        public string MobileBaseUrl { get; set; } = string.Empty;

        /// <summary>
        /// API-Schlüssel der Staffel für die Esri-Satellitenbilder (ArcGIS Location Platform, Issue 210).
        /// Leer = keine Esri-Ebene; Karte und Bericht nutzen dann die Luftbilder der Länder.
        /// </summary>
        public string EsriApiKey { get; set; } = string.Empty;

        public AppSettings()
        {
            Theme = "Light";
            IsDarkMode = false;
            ThemeMode = "Manual";
            DarkModeStartTime = new TimeSpan(20, 0, 0); // 20:00
            DarkModeEndTime = new TimeSpan(6, 0, 0);    // 06:00
            ThemePreset = ThemePresets.Nrw;
            VisualIntensity = VisualIntensityLevels.Ausgewogen;
            CustomThemes = new List<CustomTheme>();
            DefaultFirstWarningMinutes = 45;
            DefaultSecondWarningMinutes = 60;
            UpdateUrl = string.Empty;
            AutoCheckUpdates = true;
            GitHubToken = string.Empty;
            
            // Sound-Defaults
            SoundAlertsEnabled = true;
            SoundVolume = 70;
            FirstWarningSound = "beep";
            SecondWarningSound = "alarm";
            FirstWarningFrequency = 800;
            SecondWarningFrequency = 1200;
            RepeatSecondWarning = true;
            RepeatWarningIntervalSeconds = 30;
            TimeZoneId = "Europe/Berlin";
            QuickNoteTemplates = new List<string>
            {
                "ELW Ankunft Einsatzstelle",
                "ELW verlässt Einsatzstelle",
                "Team vor Ort eingetroffen",
                "Lagemeldung an Leitstelle",
                "Suche gestartet",
                "Suche beendet"
            };

            // Karten-Standardposition (Speyer als Beispiel-Default)
            MapDefaultLat = 49.3188;
            MapDefaultLng = 8.4312;
            MapDefaultZoom = 13;

            // Pausen-Defaults für Hundeteams
            PauseThresholdMinutes = 20;
            PauseMinutesShortRun = 60;
            PauseMinutesLongRun = 180;

            // Halsband-Monitoring-Defaults
            CollarNoSignalTimeoutSeconds = 30;
            PhoneNoSignalTimeoutSeconds = 180;

            // Karten-Marker-Defaults
            CollarMarkerIcon = "paw";
            HumanMarkerIcon = "person_walking";
            CollarTrackColorMode = "black";
            CollarMarkerColorMode = "area-black-outline";

            // Divera 24/7 Defaults
            DiveraEnabled = false;
            DiveraAccessKey = string.Empty;
            DiveraBaseUrl = "https://app.divera247.com/api/v2";
            DiveraPollIntervalIdleSeconds = 600;  // 10 Minuten bei Ruhe
            DiveraPollIntervalActiveSeconds = 60; // 1 Minute bei aktivem Alarm

            MobileBaseUrl = string.Empty;
        }
    }
}
