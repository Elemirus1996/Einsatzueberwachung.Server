## Wichtig vor dem Update

### Öffentliche Adresse selbst eintragen
- Der Server bringt **keine voreingestellte öffentliche Adresse** mehr mit. Bisher stand dort die Adresse eines bestimmten Staffel-Servers. Wer sie nicht geändert hatte, dessen Team-QR-Codes zeigten auf diesen fremden Server.
- Tragt unter **Einstellungen → Team-Mobile → Basis-URL** die Adresse ein, unter der eure Teams euren Server erreichen (z. B. `https://staffel-musterstadt.mywire.org`). Wer dort schon eine Adresse hat, muss nichts tun.
- Ohne Adresse zeigt der Monitor statt des QR-Codes einen Hinweis.

### Öffentlichen Zugang prüfen
- Ist unter **Einstellungen → Team-Mobile** eine öffentliche Adresse eingetragen, der Server aber ohne eigenen öffentlichen Zugang (Port 5002) eingerichtet, zeigt die Seite jetzt eine Warnung. Dann trennt der Server Team- und Leitungszugang nicht, und die Einsatzleitung ist aus dem Internet nur durch das Passwort geschützt.
- Das automatische Update ändert die Einrichtung (systemd und Nginx) nicht. Wer die Warnung sieht, gleicht beides mit den Vorlagen in `deploy/` ab oder fragt nach.

### Healthcheck an neuem Ort (einmalig, auf dem Server)
- Der Healthcheck läuft ab dieser Version aus `/usr/local/sbin`, wie die anderen Hilfsprogramme. Das automatische Update verlegt ihn nicht, deshalb einmalig nach dem Update:

```bash
R=https://raw.githubusercontent.com/Elemirus1996/Einsatzueberwachung.Server/v1.18.0/deploy
sudo curl -fsSo /usr/local/sbin/einsatz-health-check $R/scripts/health-check.sh
sudo chown root:root /usr/local/sbin/einsatz-health-check
sudo chmod 755 /usr/local/sbin/einsatz-health-check
sudo curl -fsSo /etc/systemd/system/einsatzueberwachung-healthcheck.service $R/systemd/einsatzueberwachung-healthcheck.service
sudo systemctl daemon-reload
sudo rm -f /opt/einsatzueberwachung/scripts/health-check.sh
```

## Neu

### Amtliche Luftbilder der Länder
- Neue Kartenebene **„Luftbild (Länder)“** auf der Karte, im Kartendruck und im Einsatzbericht: die amtlichen Luftbilder (20 cm Auflösung) der Landesvermessungen von **14 Bundesländern** – alle außer Hamburg und Sachsen-Anhalt, deren Dienste noch nicht passen.
- Alle Länder bilden **eine** Ebene. An Landesgrenzen erscheinen die Bilder der Nachbarländer automatisch mit, ihr könnt also im Ernstfall länderübergreifend arbeiten. Geladen werden nur die Länder im sichtbaren Ausschnitt.
- Die Luftbilder sind Open Data der Länder, ohne Konto und ohne Kosten. Der vorgeschriebene Quellenvermerk steht unten in der Karte und im Bericht, jeweils nur für die Länder im Ausschnitt.
- An Landesgrenzen können Bilder aus verschiedenen Jahren und Jahreszeiten aneinanderstoßen.

### Esri-Satellitenbilder nur noch mit eigenem Schlüssel
- „Satellit (Esri)“ gibt es nur noch, wenn eure Staffel einen **eigenen, kostenlosen Esri-Schlüssel** einträgt: **Einstellungen → Einsatzbetrieb → Satellitenbilder (Esri)**. Dort steht Schritt für Schritt, wie ihr ihn bei Esri bekommt, und ein Knopf „Prüfen“ testet ihn.
- Bisher wurden die Esri-Bilder ohne Konto geladen; ob das erlaubt ist, ist nicht geklärt.
- Ohne Schlüssel bekommt, wer bisher „Satellit (Esri)“ gewählt hatte, die Luftbilder der Länder. Die Esri-Beschriftungsebene („Hybrid“ in der mobilen Karte) entfällt.

### Karten nach den Regeln von OpenStreetMap und OpenTopoMap
- Kacheln von OpenStreetMap kommen nur noch von `tile.openstreetmap.org` (die alten Adressen a/b/c.tile… können wegfallen).
- Quellenvermerke wie von OpenStreetMap und OpenTopoMap verlangt, mit Link; auch die kleine Übersichtskarte zeigt ihn jetzt.
- Der Knopf **„Für Funkloch sichern“** auf der Karte entfällt. OpenStreetMap verbietet inzwischen das Vorabladen von Kartenkacheln. Bereits angesehene Kartenausschnitte bleiben weiter auf dem Gerät verfügbar.

### Mitteilungen aufs gesperrte Handy ohne Push
- Der Server sagt der Team-App bei jeder Positionsmeldung, ob es Neues gibt (Mitteilung, Ziel, Suchgebiet, Suche). Nur dann lädt die App die Lage nach und zeigt eine Mitteilung auf dem Sperrbildschirm. Das spart Akku und braucht keinen Push-Dienst. Dafür braucht es die neue App-Version.
- Auch die Einsatzleitung bekommt Warnungen aufs gesperrte Handy, solange ein Einsatz läuft und sie in der App als Einsatzleiter angemeldet ist: Zeitwarnung, Funkstille von Handy oder Halsband, Hund außerhalb des Suchgebiets, Fund, auf Wunsch auch Funk, Statusmeldungen, Akku und Einsatzende. Jede Art lässt sich in der App einzeln abschalten. Die Texte nennen nur das Team, nie Vermisste, Orte oder Funkinhalte. Dafür braucht es die neue App-Version.

### Ressourcenverwaltung (wahlweise)
- Neue Seite **Ressourcenverwaltung**: Personen und Hunde werden für den Einsatz oder die Übung eingecheckt und haben einen eigenen Status (z. B. Auf Anfahrt, Im Verfügungsraum, Pause, In Suche, Sonderauftrag).
- Ist jemand eingecheckt, prüft der Teamstart, ob alle Mitglieder verfügbar sind, und bietet sonst an, den Status anzupassen, jemanden aus dem Team zu nehmen oder trotzdem zu starten.
- Mit DIVERA: Zusagen zum verknüpften Alarm werden hervorgehoben und lassen sich einzeln oder gesammelt als „Auf Anfahrt“ einchecken. Ein lokaler Testalarm unter Einstellungen → Integration zeigt den Ablauf ohne echtes DIVERA.
- **Ab Werk ausgeschaltet.** Wer sie nutzen will, schaltet sie unter **Einstellungen → Einsatzbetrieb → Ressourcenverwaltung verwenden** ein. Ohne Einschalten ändert sich nichts.
- Hunde und Personen haben ein neues Feld „Organisation“, auch im Excel-Import und -Export.

### DIVERA-Rückmeldungen selbst festlegen
- Unter **Einstellungen → Integration → DIVERA-Rückmeldungen** lädt „Aus DIVERA laden“ die Rückmeldestatus eurer Staffel (Name und Farbe wie in DIVERA).
- Pro Status legt ihr fest, ob er als **Zusage** zählt und ob „Alle aus DIVERA einchecken“ ihn als **„Auf Anfahrt“** oder **„Im Verfügungsraum“** übernimmt. So werden auch eigene Status wie „30–60 Min.“ richtig erkannt.
- Ohne Einstellung bleibt alles wie bisher: „Kommt“, „Kommt später“, „30 Minuten“, „1 Stunde“ sowie grüne und gelbe Status zählen als Zusage, eingecheckt wird „Auf Anfahrt“.

## Behoben

### DIVERA-Alarm beim Einsatzstart in der App
- Die App EinsatzSpur bot beim Einsatzstart keinen DIVERA-Alarm an, auch wenn einer aktiv war. Jetzt erscheint der Alarm wie im Browser unter „Neuer Einsatz“, und Ort, Stichwort und Alarmzeit werden übernommen.

## Datenschutz

### Keine Schriften und Bibliotheken mehr von fremden Servern
- Schriften (JetBrains Mono, Symbole) und Bibliotheken (Leaflet, Leaflet.draw, Proj4, hls.js) liefert der Server jetzt selbst aus. Bisher lud jeder Browser sie von Google Fonts, jsdelivr, cdnjs und unpkg; dabei gingen die IP-Adressen eurer Nutzer an diese Anbieter.
- Nebeneffekt: Symbole, Schriften und die Kartenbedienung funktionieren auch ohne Internet, z. B. nur im VPN. Die Kartenkacheln selbst kommen weiter aus dem Internet.

### Google-Karten entfernt
- Die Ebenen **„Satellit (Google)“** und **„Hybrid (Google)“** gibt es nicht mehr, weder auf der Karte noch im Kartendruck. Die Kacheln wurden ohne Vertrag direkt von Google geladen, das erlauben die Nutzungsbedingungen von Google nicht.
- Wer eine dieser Ebenen gewählt hatte, sieht stattdessen „Luftbild (Länder)“.

## Sicherheit

### Update prüft die nötige .NET-Laufzeit
- Braucht ein künftiges Update eine neuere .NET-Version, als auf dem Server installiert ist, lehnt der Server es vor der Installation ab und nennt unter **Einstellungen → System → Updates** das Paket, das zu installieren ist. Am laufenden Server wird dann nichts geändert.

### Updates werden vor der Installation geprüft
- Ab dieser Version installiert der Server ein Update nur, wenn das Paket die **digitale Signatur der Entwickler** trägt und die Prüfsumme stimmt. Ein verändertes oder untergeschobenes Paket wird abgelehnt; das steht dann unter Einstellungen → System → Updates und im Audit-Log.
- Das Update auf diese Version selbst wird noch nicht so geprüft, erst die folgenden.
