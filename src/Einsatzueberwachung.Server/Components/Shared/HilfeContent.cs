namespace Einsatzueberwachung.Server.Components.Shared;

public record HilfeEntry(string Titel, string Beschreibung, string[] Klickpfade);

public static class HilfeContent
{
    public static readonly Dictionary<string, HilfeEntry> Eintraege = new()
    {
        ["/"] = new(
            "Home / Dashboard",
            "Das Dashboard ist die Startseite der Anwendung. Hier werden aktive Einsätze, offene Warnungen und schnelle Navigationsmöglichkeiten angezeigt. Globale Notizen können direkt auf dieser Seite eingesehen und bearbeitet werden. Der aktuelle Einsatzstatus wird oben in der Titelleiste angezeigt.",
            new[]
            {
                "Navigation (links) -> Home",
                "Globale Notizen: Direkt auf der Seite sichtbar und editierbar"
            }),

        ["/einsatz-start"] = new(
            "Neuer Einsatz",
            "Hier wird ein neuer Einsatz angelegt. Einsatzort, Szenario (Mantrailer, Fläche, Trümmer, Sonstige) und erste Vermissteninformationen werden eingetragen. Das gewählte Szenario steuert, welche Features in der App aktiv sind. Ein laufender Einsatz muss zuerst beendet werden, bevor ein neuer angelegt werden kann.",
            new[]
            {
                "Navigation -> Neuer Einsatz",
                "Szenario wählen -> Einsatzort eintragen -> Vermisste eintragen -> 'Einsatz starten'"
            }),

        ["/einsatz-monitor"] = new(
            "Einsatz-Monitor",
            "Die zentrale Übersicht aller Teams und eingecheckten Personen und Hunde im laufenden Einsatz. Das Ressourcenpanel sortiert sofort verfügbare Kräfte nach oben. Teams können gestartet, pausiert und zurückgemeldet werden. Neue Teams lassen sich direkt hinzufügen und bestehende bearbeiten oder entfernen.",
            new[]
            {
                "Navigation -> Monitor",
                "Team starten: Team-Karte -> 'Start'-Button",
                "Team pausieren: Team-Karte -> 'Pause'-Button",
                "Team zurückmelden: Team-Karte -> 'Zurück'-Button",
                "Neues Team: '+ Team hinzufügen'-Button oben rechts",
                "Ressourcen verwalten: Panel-Link 'Ressourcenverwaltung'"
            }),

        ["/einsatz-karte"] = new(
            "Einsatz-Karte",
            "Interaktive Leaflet-Karte mit GPS-Tracking aller Teams, Suchgebieten und Kartenpunkten. Die Karte zeigt Live-Positionen der Teams (Handy-Tracking) und Halsbandsender. Suchgebiete können als Polygone eingezeichnet werden. Über die Tabs wechselt man zwischen GPS-Ansicht, Gebieten und Punkten.",
            new[]
            {
                "Navigation -> Karte",
                "Suchgebiet einzeichnen: Tab 'Gebiete' -> 'Gebiet zeichnen'",
                "Kartenpunkt setzen: Tab 'Punkte' -> Karte anklicken",
                "Punkt als Navigationsziel an ein Team: Tab 'Punkte' -> Senden-Symbol am Punkt -> Team wählen",
                "Orange Punkte hat ein Team in der App gesetzt (z. B. Fund); sie erscheinen sofort, dazu eine Notiz",
                "GPS-Track ansehen: Tab 'GPS'"
            }),

        ["/gebaeude"] = new(
            "Gebäude-Lagekarte (Clearance-Tracking)",
            "Etagenweise Gebäudesuche nach dem Stempel-Prinzip (Click-to-Stamp) für komplexe Liegenschaften und Trümmerstrukturen. Pro Objekt können beliebig viele Etagen angelegt und mit Lageplänen (PDF inkl. Seitenauswahl, PNG, JPEG, SVG) versehen, in 90°-Schritten gedreht und zugeschnitten werden. Taktische Stempel dokumentieren Räume in Absuche (/), freigegebene Räume (X), Sperrungen, Gefahrenstellen (!), K9-Anzeigen sowie Lebend- und Totfunde in Echtzeit.",
            new[]
            {
                "Sichtbar bei Szenario 'Gebäudesuche' und 'Trümmersuche'",
                "Etage anlegen & Plan hochladen: Links in der Etagenleiste '+ Etage' -> 'Plan hochladen' (bei mehrseitigen PDFs Seite auswählen, drehen/zuschneiden)",
                "Stempel setzen: Oben in der Werkzeugleiste Symbol wählen -> auf den Lageplan klicken (Esc beendet den Platzierungsmodus)",
                "Schnell-Konvertierung: Klick auf vorhandenen Schrägstrich (/) wandelt ihn direkt in grünes X (Frei) oder rotes X (Gesperrt) um",
                "Marker per Drag-and-Drop verschieben; den Schrägstrich (/) anklicken, um ihn schnell umzuwandeln",
                "Rechtsklick auf einen Marker öffnet das Kontextmenü zum Fotohochladen oder Stornieren",
                "Übergabe-PDF: Gebäudeanhang mit Legende und Räumungsbericht im Einsatzbericht oder Archiv erzeugen"
            }),

        ["/truemmer"] = new(
            "Trümmer-Lagekarte",
            "Pixel-basierte Lagekarte für Trümmer-Szenarien. Ein Drohnenfoto wird als Hintergrund hochgeladen, Suchbereiche werden als Polygone direkt auf dem Bild eingezeichnet. Diese Seite ist nur aktiv, wenn das Szenario 'Trümmer' gewählt wurde. Mehrere Karten pro Einsatz sind möglich.",
            new[]
            {
                "Nur sichtbar bei Szenario 'Trümmer'",
                "Navigation -> Trümmer",
                "Karte hochladen: 'Neue Karte' -> Drohnenfoto auswählen (JPG/PNG/WEBP, max. 20 MB)",
                "Bereich einzeichnen: Karte öffnen -> 'Bereich zeichnen' -> Polygon auf Bild klicken"
            }),

        ["/einsatz-archiv"] = new(
            "Einsatz-Archiv",
            "Übersicht aller abgeschlossenen Einsätze. Jeder Einsatz kann geöffnet, als PDF-Bericht exportiert oder als Backup-Paket heruntergeladen werden. Das Archiv erlaubt auch den Import früherer Einsätze zur Nachbereitung.",
            new[]
            {
                "Navigation -> Archiv",
                "Einsatz öffnen: Zeile anklicken",
                "PDF exportieren: Einsatz öffnen -> 'PDF exportieren'",
                "Backup herunterladen: Einsatz öffnen -> 'Backup herunterladen'"
            }),

        ["/el"] = new(
            "Einsatzleitung im Browser (ohne App)",
            "Für Einsatzleiter, die über das VPN angemeldet sind, die EL-App aber nicht installieren können. Die Seite /el zeigt im Browser auf Tablet oder Handy die Lage des laufenden Einsatzes; dort lassen sich Vermisste und Notizen erfassen und der Einsatz starten oder beenden. Beim Beenden werden dieselben Angaben für den Bericht abgefragt wie im Monitor. Die Seite ist bewusst nicht in der Seitenleiste verlinkt.",
            new[]
            {
                "Im Browser des Geräts die Adresse des Servers mit /el am Ende öffnen, z. B. https://<server>/el",
                "Einsatz starten: /el/start",
                "Einsatz beenden: 'Einsatz beenden'-Button bzw. /el/beenden"
            }),

        ["/wetter"] = new(
            "Wetter",
            "Zeigt aktuelle Wetterdaten und Vorhersagen vom Deutschen Wetterdienst (DWD) für den Einsatzort. Auch Flugwetter-Informationen für Drohneneinsätze sind verfügbar. Die Daten werden automatisch aktualisiert.",
            new[]
            {
                "Navigation -> Wetter",
                "Einsatzort muss in den Einstellungen oder beim Einsatz-Start hinterlegt sein"
            }),

        ["/divera"] = new(
            "Divera 24/7",
            "Integration mit dem Alarmierungssystem Divera 24/7. Zeigt aktuelle Alarmierungen, Mitgliederstatus und UCR-Rückmeldungen. Positive Rückmeldungen zum aktiven DIVERA-Alarm heben die eindeutig zugeordneten Personen im Check-in der Ressourcenverwaltung hervor; dort können sie einzeln oder gesammelt übernommen werden. Welche Rückmeldungen als Zusage zählen und mit welchem Status („Auf Anfahrt“ oder „Im Verfügungsraum“) gesammelt eingecheckt wird, legt die Staffel unter Einstellungen → Integration → Rückmeldungen fest („Aus DIVERA laden“); ohne Einstellung zählen „Kommt“, „Kommt später“, „30 Minuten“, „1 Stunde“ sowie grüne und gelbe Status als Zusage. Hunde werden nicht automatisch eingecheckt. Dafür muss die Divera Benutzer-ID bei der Person in den Stammdaten hinterlegt sein. Zum gefahrlosen Testen ohne Verbindung zum echten DIVERA-System steht in den Einstellungen ein lokaler Testalarm bereit.",
            new[]
            {
                "Navigation -> Divera 24/7",
                "API-Key konfigurieren: Einstellungen -> Integration -> Divera 24/7",
                "Lokalen Testalarm starten: Einstellungen -> Integration -> 'Testalarm starten'",
                "Divera Benutzer-ID pflegen: Stammdaten -> Personal",
                "DIVERA-Zusagen übernehmen: Navigation -> Ressourcenverwaltung -> 'Alle aus DIVERA einchecken'"
            }),

        ["/ressourcenverwaltung"] = new(
            "Ressourcenverwaltung",
            "Die Ressourcenverwaltung ist ab Werk ausgeschaltet; die Staffel schaltet sie unter Einstellungen → Einsatzbetrieb ein. Hier werden Personen und ihre Hunde für den laufenden Einsatz oder die laufende Übung eingecheckt und disponiert. Sobald jemand eingecheckt ist, kann ein Team nur starten, wenn alle Mitglieder eingecheckt und verfügbar sind (oder die Prüfung im Startdialog übergangen wird). Alle aktiven, noch nicht eingecheckten Personen aus den Stammdaten werden direkt angezeigt und lassen sich über das Suchfeld verfeinern. Positive Rückmeldungen aus dem verknüpften DIVERA-Alarm werden oben hervorgehoben und können einzeln oder über „Alle aus DIVERA einchecken“ gesammelt übernommen werden (Status laut Einstellungen → Integration → Rückmeldungen, sonst „Auf Anfahrt“). Zugeordnete Hunde lassen sich direkt am Eintrag der eingecheckten Person hinzufügen und behalten ihren eigenständigen Status. Fehlende Personen oder Hunde werden per Schnellaufnahme dauerhaft in den Stammdaten gespeichert und sofort eingecheckt. „In Suche“ kann automatisch durch einen gestarteten Suchauftrag oder manuell gesetzt werden. Eine manuelle Statusänderung erzeugt keine Sektorzuweisung; nur Ressourcen eines Suchauftrags werden nach dessen Abschluss automatisch zurückgesetzt. Für einen Sonderauftrag ist ein Zweck erforderlich. Nur Ressourcen mit Status „Im Verfügungsraum“ sind für neue Suchsektoren auswählbar.",
            new[]
            {
                "Einschalten: Einstellungen -> Einsatzbetrieb -> 'Ressourcenverwaltung verwenden'",
                "Navigation -> Ressourcenverwaltung",
                "Check-in: Personenliste optional per Suchfeld eingrenzen; Person einzeln oder über 'Alle aus DIVERA einchecken' übernehmen",
                "Fehlende Person oder Hund: 'Schnell erfassen' -> in Stammdaten speichern und einchecken",
                "Zugeordnete Hunde: am Eintrag der eingecheckten Person hinzufügen",
                "Sonderauftrag: Status wählen -> Zweck eintragen -> bestätigen",
                "DIVERA-Zuordnung für Personen: Stammdaten -> Personal -> Divera Benutzer-ID"
            }),

        ["/stammdaten"] = new(
            "Stammdaten",
            "Verwaltung aller Stammdaten: Personal, Hunde, Drohnen und Checklisten-Templates. Die Tabs zeigen jeweils Symbol und Bestandsanzahl. Einträge werden über den Anlegen-Button oben rechts oder über 'Bearbeiten' in der Liste in einem Dialog gepflegt. Der gesammelte Excel-Export und -Import befindet sich unter Einstellungen → Wartung.",
            new[]
            {
                "Navigation -> Stammdaten",
                "Tab wählen: Personal / Hunde / Drohnen / Checklisten",
                "Neuer Eintrag: '+ … anlegen'-Button rechts neben den Tabs",
                "Eintrag bearbeiten: 'Bearbeiten' in der jeweiligen Tabellenzeile",
                "Excel-Export, Vorlage & Import: Einstellungen -> Wartung -> Stammdaten (Excel)"
            }),

        ["/audit-log"] = new(
            "Audit-Log",
            "Chronologisches Protokoll aller sicherheitsrelevanten Aktionen in der Anwendung. Zeigt, wer wann welche Änderungen vorgenommen hat. Dient der Nachvollziehbarkeit bei der Einsatznachbereitung.",
            new[]
            {
                "Navigation -> Audit-Log",
                "Filter: Zeitraum oder Aktion eingeben"
            }),

        ["/warnzentrum"] = new(
            "Warnzentrum",
            "Zentrale Übersicht aller aktiven und vergangenen Warnungen. Warnungen entstehen automatisch bei Überschreitung von Team-Timern oder konfigurierten Schwellwerten. Warnregeln können hier konfiguriert werden.",
            new[]
            {
                "Navigation -> Warnzentrum",
                "Warnregel anpassen: Abschnitt 'Regeln' -> Regel anklicken"
            }),

        ["/einstellungen"] = new(
            "Einstellungen",
            "Konfiguration der Anwendung: Staffel-Stammdaten, Einsatzbetrieb, Erscheinungsbild (Theme), Tastenkürzel, Divera-Integration und Systemwartung. Unter 'Integration' lässt sich außerdem ein rein lokaler DIVERA-Testalarm mit Beispiel-Rückmeldungen starten, ohne eine echte Alarmierung auszulösen. Im Tab 'Tastenkürzel' lassen sich alle Navigationskürzel und der Stepper auf 'Neuer Einsatz' frei belegen. Kürzel werden per Klick auf das Eingabefeld und dann Drücken der gewünschten Taste aufgezeichnet.",
            new[]
            {
                "Navigation -> Einstellungen",
                "DIVERA lokal testen: Tab 'Integration' -> 'Testalarm starten' / 'Testalarm beenden'",
                "Tab auswählen (z.B. Tastenkürzel) -> Eingabefeld anklicken -> Taste drücken -> wird sofort gespeichert",
                "Tastenkürzel zurücksetzen: Reset-Pfeil-Schaltfläche neben dem Feld oder 'Alle zurücksetzen'",
                "Alle Tastenkürzel in diesem Browser abschalten: Tab 'Tastenkürzel' -> 'Tastenkürzel ausschalten'",
                "Stammdaten als Excel exportieren/importieren: Tab 'Wartung' -> 'Stammdaten (Excel)'"
            }),

        ["/einsatz-import-export"] = new(
            "Import / Export",
            "Export des laufenden Einsatzes als Backup-Paket (.zip) sowie Import von Einsatz-Paketen anderer Geräte. Unterstützt auch den Merge-Workflow: Zwei Einsätze vom selben Vorfall können zusammengeführt werden.",
            new[]
            {
                "Navigation -> Import / Export",
                "Export: 'Einsatz exportieren' -> ZIP herunterladen",
                "Import: 'Einsatz importieren' -> ZIP-Datei auswählen",
                "Merge: Nach Import mit gleichem Einsatz -> 'Zusammenführen'"
            }),
    };
}
