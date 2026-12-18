## Wichtig vor dem Update

### Zuerst .NET 10 installieren (einmalig, auf dem Server)
Diese Version läuft auf **.NET 10** statt .NET 9. Microsoft liefert für .NET 9 keine Sicherheitsupdates mehr. Das automatische Update installiert keine Systempakete. Darum **vor** dem Klick auf „Installieren“ einmal auf dem Server:

**1. Welche Installation habt ihr?** Wer den Server mit `setup.sh` eingerichtet hat, hat die systemd-Installation (weiter mit 2). Wer `docker compose` nutzt, weiter mit 5.

**2. Ubuntu 22.04 / 24.04:**
```bash
sudo apt-get update
sudo apt-get install -y aspnetcore-runtime-10.0
```
Meldet `apt` „Paket nicht gefunden“, zuerst die zusätzliche Paketquelle „dotnet/backports“ einrichten:
```bash
sudo add-apt-repository -y ppa:dotnet/backports
sudo apt-get update
sudo apt-get install -y aspnetcore-runtime-10.0
```

**3. Debian 12 oder Raspberry Pi OS (64 Bit):**
```bash
wget -q https://packages.microsoft.com/config/debian/12/packages-microsoft-prod.deb -O /tmp/packages-microsoft-prod.deb
sudo dpkg -i /tmp/packages-microsoft-prod.deb
sudo apt-get update
sudo apt-get install -y aspnetcore-runtime-10.0
```

**4. Prüfen:**
```bash
dotnet --list-runtimes
```
In der Liste muss eine Zeile `Microsoft.AspNetCore.App 10.0.…` stehen. .NET 9 darf daneben bleiben, der laufende Server stört sich nicht daran. Dann wie gewohnt **Einstellungen → System → Updates → Installieren**.

Fehlt .NET 10, lehnt der Server das Update ab und nennt das Paket. Am laufenden Server ändert sich dann nichts.

Nach dem erfolgreichen Update kann .NET 9 weg: `sudo apt-get remove -y aspnetcore-runtime-9.0 dotnet-runtime-9.0`

**5. Docker:** Im Ordner mit dem Repository `git pull` und `docker compose up -d --build`. Das neue Image bringt .NET 10 selbst mit.


## Neu
- GPX-Dateien für Suchgebiete und Kartenpunkte können direkt an online verbundene Garmin-Massenspeichergeräte übertragen werden. Die LiveTracking-App schreibt sie auf das ausgewählte Gerät und meldet das Ergebnis zurück.

## Technik
- Der GPX-Transfer läuft über ausgehende Anfragen der LiveTracking-App. Transferaufträge werden nur im Arbeitsspeicher gehalten und gehen bei einem Serverneustart verloren.
- Läuft auf .NET 10 (LTS) statt .NET 9. EF Core 10, SQLite 3.53.
- nginx: keine Änderung.
