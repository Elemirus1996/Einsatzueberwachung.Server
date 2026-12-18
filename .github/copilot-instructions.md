# 🤖 AI Agent Guidelines & Projektstandards
## Projekt: Einsatzueberwachung.Server

## 1. Zweck und Pflege
Diese Datei ist die zentrale Referenz für Projektkontext, Architektur und wiederkehrende Arbeitsregeln. Lies vor größeren Änderungen die einschlägigen Abschnitte und prüfe zusätzlich Implementierung und verbindliche Fachdokumentation.

Wenn menschliches Feedback eine wiederverwendbare Erkenntnis enthält, analysiere den Grund und integriere die Regel in den passenden Themenabschnitt. Führe kein datiertes Korrekturjournal. Beim Zusammenführen bleiben alle weiterhin gültigen Projektinformationen und fachlichen Regeln erhalten; entferne nur nach Prüfung tatsächlich veraltete oder doppelte Inhalte.

## 2. Projektkontext
**Einsatzueberwachung.Server** ist eine Blazor-Server-Anwendung für die Einsatzleitung von Suchhundestaffeln. Sie verwendet ASP.NET Core und .NET 8/9 und läuft auf Ubuntu Linux hinter Nginx. Mobile Ansichten sind Teil des Serverprojekts. `Einsatzueberwachung.LiveTracking` ist eine separate Windows-WPF-Anwendung für USB-GPS-Halsbänder.

### Tech-Stack
- **Frontend:** Blazor Server, Razor Components und interaktiver Server-Render-Modus (`@rendermode InteractiveServer`)
- **Backend:** ASP.NET Core/Kestrel mit REST-API-Controllern und bestehenden Minimal-API-Downloadendpunkten
- **Datenbank:** Entity Framework Core und SQLite (`runtime-state.db`) für Runtime-Zustand und Funksprüche; JSON-Dateien für Stammdaten, Einstellungen und Archivdaten
- **Echtzeit:** SignalR unter `/hubs/einsatz`
- **Karten:** Leaflet.js; OSM/Carto-Tiles für statische PDF-Karten
- **UI:** Bootstrap 5.3+, Dark Mode und Bootstrap Icons
- **Kompression:** Brotli und Gzip
- **Deployment:** systemd hinter Nginx auf Ubuntu 22.04/24.04; VPN-Zugriff über WireGuard/OpenVPN
- **Desktop-Client:** `Einsatzueberwachung.LiveTracking`, WPF/.NET 9 auf Windows

### Sprache und Stil
- UI-Texte auf Deutsch; Variablen, Klassen und Methoden folgen dem jeweiligen Bereich und dessen bestehender Sprache.
- Commit-Nachrichten auf Deutsch oder Englisch, aussagekräftig und beschreibend.
- Kommentare erklären das **Warum**, nicht das Offensichtliche.

### Architekturübersicht
```text
src/
├── Einsatzueberwachung.Server/
│   ├── Components/
│   │   ├── Pages/                   Razor-Seiten
│   │   ├── Layout/                  MainLayout, NavMenu, TrainerLayout
│   │   ├── Monitor/                 Monitor-Panels
│   │   └── Pages/GebaeudeComponents/ Gebäudekarten-Komponenten
│   ├── Controllers/                 Einsatz, CollarWebhook, TeamMobile, Radio,
│   │                                 Threads, Divera, Training, TrainerAuth,
│   │                                 Update, Gebaeude, App-Schnittstellen
│   ├── Data/                        RuntimeDbContext
│   ├── Hubs/                        EinsatzHub
│   ├── Security/                    TrainerAuthOptions
│   ├── Services/
│   │   ├── Radio/                   RadioService
│   │   ├── BrowserPreferencesService
│   │   ├── CollarTrackingRelayService
│   │   ├── EinsatzHubRelayService
│   │   ├── RuntimeStatePersistenceService
│   │   ├── TeamTimerTickService
│   │   ├── UpdateAutoCheckService
│   │   └── OsmStaticMapRenderer
│   ├── Training/                    Verträge, Optionen, Übungen, Vorschläge,
│   │                                 Benachrichtigungen
│   ├── wwwroot/js/                  collar-tracking, einsatz-map, clock,
│   │                                 keyboard-shortcuts, layout-tools,
│   │                                 theme-sync und weitere JS-Module
│   └── Program.cs                   DI und Middleware-Pipeline
├── Einsatzueberwachung.Domain/
│   ├── Interfaces/
│   ├── Models/                      EinsatzData, Team, PersonalEntry, Note,
│   │                                 Collar, CollarLocation, SearchArea,
│   │                                 Divera-Modelle und weitere Fachmodelle
│   └── Services/                    Einsatz, CollarTracking, Divera, Wetter,
│                                     GitHub-Update, UTM und weitere Services
├── Einsatzueberwachung.LiveTracking/ WPF-GPS-Client
│   └── Services/                    GPS-Simulation und ServerApiClient
└── Einsatzueberwachung.Tests/       Unit- und Integrationstests
deploy/
├── nginx/                            Reverse-Proxy-Konfiguration
├── systemd/                          Server, Backup und Health-Check
├── wireguard/                        Beispielkonfiguration
└── scripts/                          Backup, Health-Check, Updates und VPN
```

### Hauptseiten
1. `Home.razor` — Startseite und Dashboard
2. `EinsatzStart.razor` — neuen Einsatz starten
3. `EinsatzMonitor.razor` — Teams, Timer, Notizen und Funksprüche überwachen
4. `EinsatzKarte.razor` — interaktive Karte, GPS-Halsbänder und Polygone
5. `EinsatzBericht.razor` — Einsatzbericht und PDF-Export
6. `EinsatzArchiv.razor` — vergangene Einsätze
7. `Stammdaten.razor` — Personal, Hunde und Drohnen
8. `Einstellungen.razor` — Konfiguration, Theme, Datenbank, Updates und Zugänge
9. `Weather.razor` — DWD-/BrightSky-Wetter
10. `DiveraStatus.razor` — Divera-Alarme und Verfügbarkeit
11. `Trainer.razor` — passwortgeschütztes Trainer-Modul
12. `PopoutNotes.razor` — Funksprüche und Notizen
13. `PopoutTeams.razor` — Teamübersicht
14. `MobileDashboard.razor` — mobiles Dashboard
15. `MobileKarte.razor` — mobile Kartenansicht
16. `TeamLogin.razor` — tokenbasierter Team-Mobile-Login
17. `TeamMobile.razor` — Team-Einsatzansicht und Handy-GPS
18. `Error.razor` — Fehlerseite
19. `Gebaeude.razor` — Gebäudelagekarte und Clearance-Tracking

Die Liste dient der Orientierung, nicht als Ersatz für den aktuellen Quellcode. Vor einer Änderung die tatsächlichen Routen und Zuständigkeiten prüfen.

### API- und Echtzeitbereiche
| Prefix | Controller/Handler | Zweck |
|---|---|---|
| `/api/einsatz` | `EinsatzController` | Einsatz starten/beenden und aktuelle Daten |
| `/api/collar` | `CollarWebhookController` | GPS-Halsbandpositionen |
| `/api/team-mobile` | `TeamMobileController` | Team-Mobile-Login, Status und Handy-GPS |
| `/api/radio` | `RadioController` | Funksprüche |
| `/api/threads` | `ThreadsController` | Antwort-Threads |
| `/api/divera` | `DiveraController` | Divera-Status und Alarme |
| `/api/training` | `TrainingController` | Training-API |
| `/api/trainer` | `TrainerAuthController` | Trainer-Login/Logout |
| `/api/update` | `UpdateController` | GitHub-Release-Check und Update |
| `/api/gebaeude` | `GebaeudeController` | Gebäudepläne und Marker-Medien |
| `/downloads/*` | bestehende Minimal APIs | PDF-, Excel-, JSON- und ZIP-Downloads |
| `/health` | ASP.NET Core | Health Check |
| `/hubs/einsatz` | `EinsatzHub` | SignalR |

`docs/APP_API.md` ist die verbindliche Dokumentation der EinsatzSpur-App-Schnittstelle. Swagger ist im Development-Modus verfügbar.

### Fachlicher Funktionsumfang
Diese Übersicht dient als Orientierung; Zahlen, Fähigkeiten und Verhalten vor Änderungen am aktuellen Code und an Tests verifizieren.
- **Dark Mode:** persistente Einstellungen und Cross-Tab-Synchronisierung über `theme-sync.js`
- **Interaktive Karten:** Suchgebiete, Marker, Polygone und Live-Tracking über Leaflet.js
- **GPS-Halsband-Tracking:** bis zu 20 Halsbänder, Webhook-Positionen, Bereichserkennung und SignalR-Relay
- **Handy-GPS:** Team-Mobile sendet Smartphone-Positionen; die `HumanTrack`-Historie kann in Suche, Karte und PDF erscheinen
- **LiveTracking:** WPF-Client liest USB-GPS (Garmin Alpha) und sendet Positionen an die Server-API
- **Teams:** anlegen/bearbeiten/löschen, Timer mit Zustandsfarben und Pausen für Hunde
- **Funksprüche und Notizen:** chronologisch, mit Antwort-Threads, SQLite-Persistenz und SignalR
- **Audio-Warnungen:** `funk.wav`, `glocke.wav` und `kritisch.wav` unter `wwwroot/audio/warnings/`
- **Divera 24/7:** Alarme und Verfügbarkeit mit konfigurierbarem API-Key
- **Trainer:** geschützter Bereich, Übungen, Szenario-Vorschläge, Einträge und zeitgesteuerte Events
- **Training-API:** externe Trainings-Apps; Schreibzugriffe konfigurierbar
- **GitHub Auto-Update:** Release-Prüfung und Update-Anwendung über `apply-update.sh`
- **PDF-Karten:** OSM-Tiles über `OsmStaticMapRenderer`
- **Koordinaten und Wetter:** UTM-Umrechnung sowie DWD-/BrightSky-Wetter
- **Runtime-Persistenz:** aktiver Einsatz wird regelmäßig in SQLite gespeichert
- **Persistierte Live-Tracks:** Halsband- und Handy-GPS-Historie (`PhoneTrackHistory`) werden im Runtime-Snapshot mitgespeichert
- **Downloads:** PDF-Berichte, Excel-Stammdaten, JSON-Export, ZIP-Backup und LiveTracking-Client
- **Tastaturkürzel:** über das bestehende Modul `keyboard-shortcuts.js`

## 3. Architektur-, Daten- und Schnittstellenregeln

### Service-Lebenszeiten und Persistenz
- Domain-Services, die den globalen Anwendungszustand halten (z. B. `IEinsatzService`, `IMasterDataService`, `ISettingsService`, `ICollarTrackingService`, `IDiveraService`, `IArchivService`, `ToastService`, `GitHubUpdateService`), sind grundsätzlich Singleton, sofern ihre Abhängigkeiten das erlauben.
- `BrowserPreferencesService` ist circuit-/requestbezogen. `IRadioService` ist Scoped, da es Datenbankzugriff hat; registriert wird er mit `AddScoped<IRadioService, RadioService>()`.
- Hosted Services laufen als `BackgroundService`: `EinsatzHubRelayService`, `CollarTrackingRelayService`, `TeamTimerTickService`, `UpdateAutoCheckService` und `RuntimeStatePersistenceService`.
- In Singleton- und Hosted-Services Datenbankzugriffe über `IDbContextFactory<RuntimeDbContext>` ausführen, nicht über einen direkt injizierten `DbContext`.
- Runtime-Zustand sowie Funksprüche/Replies liegen in SQLite (`runtime-state.db`; Tabellen `radio_messages` und `radio_replies`). Stammdaten (Personal, Hunde, Drohnen) und Einstellungen (`StaffelSettings.json`, `AppSettings.json`) liegen als JSON im Datenverzeichnis, archivierte Einsätze als Archivdateien. Alle Datenpfade über `AppPathResolver.GetDataDirectory()` und `Path.Combine()` auflösen; niemals absolute Datenpfade hardcoden.
- Runtime-Persistenz wird ereignisgesteuert als geändert markiert; der SQLite-Snapshot wird alle drei Sekunden geschrieben. Jedes neue `IEinsatzService`-Event, das persistenten Zustand verändert, in `Subscribe()` **und** `Unsubscribe()` von `RuntimeStatePersistenceService` ergänzen. Andernfalls kann der Snapshot Änderungen übersehen.
- Neue oder geänderte Einsatzdaten durch alle betroffenen Pfade führen: Start/Wiederherstellung, Runtime-Snapshot, Archiv, Import/Export, Merge, Abschlussbericht und betroffene Downloads. Alte Daten rückwärtskompatibel behandeln und den vollständigen Datenfluss mit fokussierten Regressionstests absichern.
- Polizei- und BOS-Kontakte gehören zum Einsatz, nicht zu einzelnen Vermissten. Bei Legacy-Snapshots nötige Übernahmen einmalig und nachvollziehbar durchführen; Snapshot, Archiv und alle Exportformate aktuell halten.
- Einsatzaktionen ausschließlich über das gemeinsame, persistente und archivierte `AuditLogEntries` protokollieren; keine parallelen Fachprotokolle. Strukturierte Fach- und Personendaten im passenden Modell speichern, nicht als personenbezogene Audit-Texte duplizieren. Beziehungen, etwa zwischen Fundmarker und Person, über IDs abbilden.
- Domain-Services rufen `EinsatzHub` nicht direkt auf. SignalR-Ereignisse über die vorgesehenen Relay-Services veröffentlichen.

### Blazor-Lifecycle und JavaScript
- Komponenten, die auf Servicezustand reagieren, abonnieren alle relevanten Änderungsereignisse und lösen sie im Dispose-Lifecycle wieder. Komponenten zu Szenarien berücksichtigen sowohl `SzenarioChanged` als auch `EinsatzChanged`; Start, Update, Reset und Runtime-Import müssen relevante Szenarioänderungen melden.
- Szenariospezifische Arbeitsflächen nicht nur in der Seitenleiste erreichbar machen; passende Einstiege auch an den fachlich relevanten Monitor- und Kartenansichten anbieten.
- JavaScript in eigene Module unter `wwwroot/js/` legen, nicht inline in Razor. Nach `initialize()` Optionen setzen und **vor** `loadHistory()`, `setDogPosition()` oder anderen datenplatzierenden Aufrufen konfigurieren, damit Daten nicht mit Standarddarstellung erstellt werden.
- Initialisierungsfehler getrennt von Fehlern optionaler Konfiguration behandeln. Ein Fehler nach erfolgreicher Karteninitialisierung darf nicht als fehlgeschlagene Initialisierung gemeldet werden oder die funktionierende Seite vorzeitig beenden.
- Bestehende Services, Relay-Mechanismen und JS-Interop-Module wiederverwenden, statt parallele Wege einzuführen.

### API, Authentifizierung und Sicherheit
- Neue REST-API-Endpunkte als Controller in `Controllers/` anlegen. Bereits bestehende Minimal-API-Downloadendpunkte beibehalten.
- Zugriff entsprechend der vorgesehenen Authentifizierung und Autorisierung absichern. Eine Netzwerkgrenze/VPN ersetzt keine notwendige Anwendungsprüfung. Die EinsatzSpur-App-Schnittstelle bleibt VPN-intern; Deployment- und Endpunktfreigaben vor Änderungen explizit prüfen.
- Trainer-Seiten und -Endpunkte mit `[Authorize(Policy = "TrainerOnly")]` absichern; Trainer-Seiten verwenden `TrainerLayout`.
- Training-API-Endpunkte prüfen immer `TrainingApi:Enabled` und liefern bei Deaktivierung 404. Schreibzugriffe prüfen zusätzlich `TrainingApi:AllowWriteOperations`; Ursprünge gemäß `TrainingApi:AllowedOrigins` begrenzen.
- Keine echten API-Keys, Passwörter oder sonstigen Geheimnisse ausgeben oder einchecken. Den Divera-API-Key ausschließlich über `ISettingsService` aus `StaffelSettings.json` lesen, niemals aus `appsettings.json`. Das Trainer-Passwort in Produktion über `TrainerAuth__Password` konfigurieren.
- Trainer-Cookies bleiben `HttpOnly`, `SameSite=Strict` und auf die konfigurierte Sessiondauer begrenzt.
- Die bestehende Trainer-Sessiondauer beträgt 12 Stunden, sofern die Authentifizierungskonfiguration nichts anderes vorgibt.
- Nginx-kompatibel bleiben: `UseForwardedHeaders()` muss vor den übrigen Middleware-Komponenten ausgeführt werden.

## 4. Änderungs- und Plattformregeln
- Änderungen präzise auf die Anforderung begrenzen, bestehendes Verhalten erhalten und vorhandene Helpers, Muster und Tests nutzen. Unabhängige Refactorings nicht anhängen.
- Das einsatzbezogene Audit-Log bleibt ein separates Betriebsprotokoll und wird nicht in den PDF-Abschlussbericht aufgenommen. Archivierte Audit-Einträge bleiben in den Archivdetails und im Datenaustausch zugänglich; das Warnzentrum ist ein separates quittierbares Warnungs-Postfach.
- Boy-Scout-Verbesserungen sind klein und risikoarm: etwa duplizierte Logik extrahieren, Magic Values benennen, unnötige `using`s entfernen oder eine übergroße Methode sinnvoll teilen. Kein großes Refactoring nur deshalb starten, weil eine Datei bereits bearbeitet wird.
- Bei Änderungen an Verhalten oder Datenfluss passende Regressionstests ergänzen und direkt betroffene Dokumentation aktualisieren.
- Vor dem Löschen von Dateien oder weitreichenden Refactorings um Zustimmung bitten. Datenbankschema/Migrationen, öffentliche API-Typen und -Methoden, Namespace-/Projektverschiebungen sowie ein Umbau der `Program.cs`-Middleware-Pipeline nicht ohne Abstimmung ändern.
- Servercode muss Linux-kompatibel bleiben: keine Windows-Pfade, Registry-, IIS-, PowerShell- oder Batch-Abhängigkeiten. Betriebsskripte sind Linux-Shell-Skripte.
- Keine Windows-Autostarts, Desktopverknüpfungen, Inno-Setup-Installer oder IIS-Konfiguration für den Server.
- `Einsatzueberwachung.LiveTracking` ist dagegen ein Windows-WPF-Client. Dort keine Linux-spezifischen APIs verwenden; mit dem Server ausschließlich über die HTTP-API kommunizieren.
- Neue Audio-Warnungen als `.wav` unter `wwwroot/audio/warnings/` ablegen.

## 5. Einheitliche UI- und Interaktionsregeln

### UI- & CSS-Konventionen
- Neue Popovers und Filter-Dropdowns mit `<AppPopover>` umsetzen; keine seitenbezogenen Backdrops oder eigenen Anchor-Positioning-Regeln ergänzen.
- Panel-Karten mit `<AppPanel>` strukturieren.
- Vollbildseiten ohne Content-Padding über `@layout FullViewportLayout` umsetzen, nicht über `main:has(...)` oder `!important`.
- Zustandsabhängige Layouts in dedizierten C#-State-Records berechnen und über `data-*`-Attribute an CSS übergeben; keine verschachtelten `:has()`-Ketten für Layoutzustände.
- Viewport-Breakpoints disjunkt als `@media (width > 1200px)`, `@media (768px <= width <= 1200px)` und `@media (width < 768px)` formulieren. Panel-interne Umbrüche über `@container` steuern.

### Produkt- und Designgrundlage
Für UI-Arbeiten sind [`PRODUCT.md`](../PRODUCT.md) (Produktstrategie und Nutzerkontext), [`DESIGN.md`](../DESIGN.md) (visuelles System) und `.impeccable/design.json` maßgeblich. Das Register ist **product**: ein Arbeitswerkzeug, keine Marketingseite. Vor visuellen Audits die tatsächlich sichtbare, authentifizierte Oberfläche und den Nutzungskontext prüfen; beabsichtigte Gestaltung nicht allein anhand eines CSS-Musters als Fehler einstufen.

- Keine Hex-Farben, festen Abstände, Typografie- oder Bedienelementgrößen in Komponenten hardcoden. Vorhandene Token-Ebenen (`--theme-*`, `--ui-*`, `--signal-*`, `--control-*` und Typografie-Tokens) verwenden; Präferenz-Overrides ändern zentrale Tokens statt Einzelkomponenten.
- Neue oder wesentlich geänderte Oberflächen in NRW/Ruhr-Kontext, Dark Mode und den vorgesehenen Intensitätsstufen prüfen. Gesättigte Markenfarbe, Bewegung und Audio sind gezielte Eskalation, keine Dekoration; Überschriften bleiben blau statt Markenrot.
- `btn-outline-*` nicht in gefüllte `btn-*`-Varianten umwandeln. Varianten, Hover-Zustände und sichtbaren Tastaturfokus erhalten.
- Team-, Hunde-, Timer- und sonstige Zustände nie nur über Farbe vermitteln: einen zweiten Kanal wie Icon, Form, Label oder Position anbieten. Im Einsatzmonitor neutrale, ruhige Flächen und wenige Rahmen verwenden; echte Zustände gezielt markieren.
- Sekundärtexte und kompakte Metadaten über gemeinsame `.monitor-text-secondary`- und `.monitor-text-caption`-Stufen gestalten. Komponenten-CSS steuert Layout; Farben und Typografie nicht redundant duplizieren. Warnungen behalten ihre eigene semantische Rolle.

### Information, Daten und Bedienaktionen
- Vor einer Erweiterung vorhandene Mission-Topbar, Navigation, Panels, Berichte und Aktionen berücksichtigen. Einsatzort, Szenario, Stichwort, Datum, Einsatzdauer oder Teamzahl nicht in zusätzlichen Summary-Kacheln wiederholen, wenn diese Information bereits an der passenden Stelle steht.
- Nur tatsächlich vorhandene Angaben anzeigen; leere Felder, negative Angaben ohne operativen Mehrwert und Platzhalter wie „Nicht angegeben“ ausblenden. Labels nur verwenden, wenn ein Wert sonst nicht verständlich wäre.
- Inhalte nach operativer Wichtigkeit und Nutzeraufgabe gruppieren, nicht allein nach der Modellstruktur. Zusammengehörige Angaben gemeinsam, eigenständige wichtige Informationen separat darstellen. Werte gleicher Wichtigkeit typografisch konsistent halten und Kacheln einer Rasterzeile gleich hoch ausrichten.
- Jede Kachel erhält eine verständliche Überschrift. Dekorative Icons neben Überschriften vermeiden; Icons direkt dem passenden Wert zuordnen. Abgeleitete Standardwerte wie „Einsatz“ nicht unter einer Einsatznummer wiederholen; die Nummer mit `#` darstellen.
- Vermissteninformationen sinnvoll clustern: Name, Alter, Mobilität und Suchmerkmale zusammen; letzte Sichtung und Gesundheit/Sicherheit bleiben bei Bedarf separat. Vorerkrankungen sichtbar halten; Medikamente und andere Angaben knapp, verständlich und ohne redundante Labels zeigen.
- Polizei- und BOS-Kontakte gehören in die Einsatzinformation. Ansprechpartner prominent, Einheit/Dienstnummer/Rufname sekundär und Aufgaben separat beschriftet darstellen; leere Felder weglassen. Eine angegebene BOS-Einheit kann die Überschrift bilden, ohne im Inhalt wiederholt zu werden. Einsatznummer und Polizeikontakt als eine Polizei-Information darstellen; Alarmierungszeit nicht dort duplizieren.
- Polizeidienstnummern stehen kleiner und zurückhaltend beim Namen; die Telefonnummer folgt direkt darunter in normaler, gut lesbarer Schrift. Beim BOS-Kontakt steht der Rufname direkt unter dem Zugführer; Aufgaben bleiben separat beschriftet.
- Adaptive Infoflächen nur mit vorhandenen Daten befüllen und zusätzliche Themen als eigene Kacheln gruppieren, statt bereits inhaltsreiche Kacheln weiter zu verdichten. Wetterprognosetrends verständlich kennzeichnen und bei Bedarf auf die Wetterseite verlinken; keine zusätzlichen Prognose-Kacheln nur zur Wiederholung von Werten anlegen.
- In der Wetterkachel ist die Temperatur der prominente Messwert, Wind und Niederschlag sind sekundär. Die Überschrift „Wetter“ selbst verlinkt auf die Wetterseite; ein Öffnen-Symbol erscheint bei Hover/Fokus, auf Touch bleibt der Link sichtbar erkennbar.
- Bearbeitbare Info-Cluster erhalten einen passenden Einstieg in den gemeinsamen Editor und führen zum zugehörigen Feldabschnitt. Bearbeiten-Aktionen kompakt neben der Überschrift zeigen, ohne Layoutsprung; auf Touch-Geräten sichtbar und erreichbar.
- Jede Aktion hat einen kanonischen Einstiegspunkt. Keine zusätzlichen Buttons für dieselbe Funktion oder parallelen Exportwege anlegen. Fachinhalte in bestehende Berichte integrieren, insbesondere in den vorhandenen Abschlussbericht.
- Im Statusboard nur offene Abstimmungsschritte interaktiv zeigen; bereits bestätigte Schritte ausblenden. Fortschritt knapp als nächsten offenen Punkt plus Zähler vermitteln, vollständige Checklisten im passenden Dialog öffnen. Nach dem Speichern den nächsten Schritt kurz gegen versehentliche Mehrfachbedienung schützen. Die Kachel bei abgeschlossener Liste ausblenden; BOS-Punkte nur bei vorhandener BOS-Einheit anbieten.
- Bei einem einzelnen offenen Abstimmungspunkt steht unter dem Punkt nur ein nicht-interaktiver Hinweis auf weitere offene Schritte, etwa „+N weitere“. Ein Edit-Icon öffnet die vollständige Checkliste.
- Gleiche Sachverhalte in globaler Lageübersicht und Detailansicht mit konsistenten Kennzahlen, Zählweisen und Icons darstellen. Fachlich unterschiedliche Werte, insbesondere Lebend- und Totfunde, getrennt ausweisen.
- Suchgebietsflächen durchgängig in m² ausgeben; nicht automatisch zu ha oder km² umrechnen.
- Für Gebäude und Etage den gemeinsamen Bearbeiten-Trigger mit Zielauswahl verwenden, keine zusätzlichen Etagen-Stiftbuttons ergänzen. Markerplatzierung muss ohne automatisch eingeblendeten Detaileditor auskommen: ein Editor unterhalb der Karte kann auf kleinen Ansichten aus dem sichtbaren Bereich rutschen und die Kartenfläche verändern. Karte und Scrollposition dürfen beim Platzieren nicht unerwartet springen; den entfernten Detaileditor nur auf ausdrückliche Anforderung wieder einführen.

### Responsive Verhalten und Barrierefreiheit
- Umschaltpunkte am tatsächlichen Inhalt und verfügbaren Containerplatz ausrichten, nicht pauschal an Viewport- oder Geräteklassen. Icon-only-Varianten erst einsetzen, wenn vollständige Beschriftungen mit Aktionen nicht mehr in eine Zeile passen. Innenraum inklusive Padding messen.
- Zusammengehörige Toolbar-Elemente synchron umschalten. Seltene Aktionen dürfen eine kompakte Topbar nicht unnötig in zusätzliche feste Zeilen zwingen. Bei Tabletbreiten Status/Ort, Dauer/Uhrzeit und Aktionen kompakt halten; Ortsangaben bei Bedarf kürzen, Dauer und Uhrzeit nicht schrumpfen.
- Scrollbare Grids mit variabler Kartenhöhe benötigen passende Inhaltszeilen (z. B. `grid-auto-rows: max-content`), damit Inhalte nicht gequetscht werden oder überlappen. Gekoppelte Beschriftungen und Aktionen müssen denselben containerbasierten Breakpoint verwenden.
- Overlays und Schalter in beiden Zuständen erreichbar halten. Ein Schalter, der einen Container ausblendet, muss außerhalb dieses Containers bleiben; Positionierung am echten Kartencontainer sowie CSS-Isolation und Spezifität berücksichtigen. Verdeckende Kartenoptionen standardmäßig geschlossen halten.
- Eine eingeklappte Desktop-Sidebar ändert ihren Zustand ausschließlich über den expliziten Toggle-Button, nicht durch Hover oder `:focus-within`.
- Vertikale Kartentabs auf Tablet/Desktop brauchen sichtbaren Innenabstand und Abstand zueinander (`--control-inset`, `--control-gap`); mobile Dock-Leisten bleiben ihrem bestehenden Muster treu.
- Änderungen an responsiven Oberflächen bei den betroffenen realen Breiten im Browser prüfen: Umbruch, Überlappung, Zeilenzahl und Bounding-Boxes kontrollieren, auch bei langen Inhalten. Bei visuellen Audits verständliche Nutzerbegriffe verwenden, nicht interne CSS- oder Designbegriffe.
- Bei etwa 768 px und weiteren relevanten Tabletbreiten Mission-Topbar, vertikale Kartentabs und gekoppelte Toolbars prüfen. Status/Ort, Dauer/Uhrzeit und Aktionen bleiben nach Möglichkeit in einer kompakten Zeile; Ort darf gekürzt werden, Dauer und Uhrzeit nicht schrumpfen.
- Bedienelemente nach primärem Eingabegerät dimensionieren: bei `pointer: fine` standardmäßig 32 CSS-px, bei `pointer: coarse` mindestens 44 × 44 CSS-px; ohne primären Pointer die Touch-Größe verwenden. Die browserlokale Präferenz unter Einstellungen → Erscheinungsbild (Automatisch, Kompakt mit 32 px, Groß mit 44 px) berücksichtigen.
- WCAG 2.2 AA: mindestens 24 × 24 CSS-px oder ausreichender Abstand, soweit keine Ausnahme gilt; Touch-Eingabefelder mindestens 16 CSS-px Schriftgröße. Normale und gedämpfte Fließtexte mindestens 4.5:1 Kontrast; sichtbaren Tastaturfokus erhalten. Größere Trefferflächen über Höhe, Padding oder eine erweiterte, nicht überlappende Klickfläche schaffen, nicht über größere Schrift. Checkbox-Indikatoren bleiben bei `--checkbox-indicator-size`; die Beschriftung bzw. der Wrapper stellt die Geräte-Trefferfläche über `--control-size` bereit. Echte Switch-Controls folgen ihrem bestehenden Muster.
- Dialoge mit `role="dialog"`, `aria-modal`, `aria-labelledby` und verständlich beschrifteter Schließen-Aktion auszeichnen. Icon-only-Aktionen und kompakte Kennzahlen müssen einen zugänglichen Namen beziehungsweise eine für Assistenztechnologien verständliche Bedeutung haben.

### LiveTracking-WPF-Oberfläche
- Status und Betriebsarten wie „Live-Tracking“ und „Massenspeicher“ schlicht und ausgeschrieben darstellen, nicht als farbig umrandete Kästen; die Bedeutung muss auch ohne Farbe klar sein.
- Das aktive Gerät neben „Hauptgerät“ mit Name und Hardware-ID anzeigen. Weitere Garmin-Geräte gemeinsam gruppieren und redundante Modus- oder Protokollangaben weglassen, wenn die Komponenten selbst den Kontext erklären.
- Den Hauptinhalt in einer vertikalen Scrollfläche halten, damit Halsbanddaten auch bei geringer Fensterhöhe erreichbar bleiben. Das Protokoll standardmäßig einklappen und die Statusleiste außerhalb der Scrollfläche fixieren.
- Beim asynchronen Schließen eines WPF-Fensters den zweiten `Close()`-Aufruf mit `Dispatcher.BeginInvoke` nach dem `Closing`-Handler-Aufruf einplanen. Ein direktes `Close()` nach `await` kann `Window.VerifyNotClosing` auslösen, wenn die Bereinigung synchron abgeschlossen wurde.
