# AsgardAge

**Eine private ArcheAge-PvE-Welt mit eigener Administration und Desktop-Companion.**

![AsgardAge – Küste und Abenteuer](Tools/AsgardLauncher/Assets/asgard-coast.png)

AsgardAge entwickelt den [AAEmu-10.x-Server](https://github.com/AAEmu/AAEmu-10.x)
für eine kleine Spielergruppe weiter. Im Mittelpunkt stehen gemeinsames Erkunden,
Bauen, Handeln und ein Betrieb, der sich zuverlässig verwalten lässt. Loyalty und
Marketplace-Inhalte sind ohne Echtgeld vorgesehen; Spielerzugänge bleiben intern.

**Stand: 08.12.2026 · Companion 0.2.1 · aktive Testphase.**
Der bisherige Projektname war Asgard. Repository und Dokumentation heißen jetzt
**AsgardAge**. Sichtbare Namen im Spiel und Companion folgen nach dem laufenden
Spielertest. Technische AAEmu-Namen bleiben für die Kompatibilität zunächst bestehen.

## Was im Projekt steckt

| Bereich | Aktueller Umfang |
| --- | --- |
| Server | .NET 10, MySQL und native Windows-ZoneHosts für ArcheAge 10.x |
| Welten | 133 reguläre Hauptwelt-Zonen im Bedarfskatalog; Mirage Isle als eigene Einkaufswelt |
| Administration | Direkter HTTPS-GM-MCP mit 22 Werkzeugen für Status, Figuren, Inventar, Teleports, Loyalty und Roadmap |
| Auktionshaus | Botangebot mit Zielbestand 2.000, Nachfüllen und begrenztem Ankauf geeigneter Spielerangebote |
| Marketplace | Kuratierte hilfreiche und dekorative Produkte, Loyalty-Varianten und kostenlose Zeitvergütung |
| Companion | Login, optionaler Windows-Kennwortspeicher, Charakter-/Kontodaten, Spielstart und Projektmonitor |
| Companion-Handel | Live-Angebote ohne Suchzwang, Filter, Gebote und Sofortkauf für eigene online befindliche Charaktere |
| Karten | 99 originale Karten mit echten Detailstufen, öffentlichen Live-Positionen und getrennten Welten |
| Reiseplanung | 2.555 native Straßenlinien und 103 katalogisierte Verkehrsrouten, kurze Zugänge und geschätzte Einstiegszeit |
| Clientpflege | Gezielte englische Lokalisierung, UI-Korrekturen und reproduzierbare Patch-Werkzeuge |

Die technischen Funktionen sind implementiert; das ist keine vollständige
Gameplay-Abnahme. Die native Startprüfung erreichte bei allen 133 Hauptwelt-Zonen
`ZoneLoaded`. Quests, Grenzübertritte, Instanzen, Käufe und Reisen werden weiterhin
praktisch getestet. Kartenrouting verwendet ein kartografisches 2D-Netz, keine
vollständige Kollisionsnavigation und keinen Live-Fahrplan. Restliche koreanische
und chinesische Texte werden gezielt nach Fundstelle bearbeitet.

## Architektur

| Komponente | Aufgabe | Quellpfad |
| --- | --- | --- |
| Login | Konten und einmaliger Spielstartnachweis | `AAEmu.Login` |
| World | Zonenkoordination und bedarfsgesteuerte Hosts | `AAEmu.WorldServer/AAEmu.World` |
| Game | Spielsysteme, Handel, Companion-API und GM-MCP | `AAEmu.Game` |
| Gemeinsame Bibliothek | Protokollhilfen und gemeinsame Companion-Modelle | `AAEmu.Commons` |
| Desktop-Companion | Windows-Login, Spielstart und angemeldete Spieldaten | `Tools/AsgardLauncher` |
| Daten-/Clientwerkzeuge | Kataloge, Kartenextraktion und gezielte Patches | `Tools/Asgard*` |

Spieler-API und GM-MCP besitzen getrennte Berechtigungen. Der Companion erhält
keinen GM-Schlüssel. Kennwörter können im Windows-Anmeldeinformationsspeicher
liegen; Sitzungstoken bleiben im Speicher. Handelsaktionen verwenden die normalen
serverseitigen Besitz-, Preis-, Gold- und Zustellregeln.

## Lokal bauen und prüfen

Benötigt werden ein passendes **.NET-10-SDK** und für Companion und native Hosts
**Windows x64**. Der derzeit geprüfte vollständige Spielbetrieb läuft unter
Windows Server; ein vollständig geprüfter Linux-Betrieb ist nicht vorhanden.
Builds und Tests benötigen kein Docker.

```powershell
git clone https://github.com/AsaTyr2018/AsgardAge.git
cd AsgardAge
dotnet restore AAEmu.UnitTests/AAEmu.UnitTests.csproj
dotnet build AAEmu.UnitTests/AAEmu.UnitTests.csproj -c Release --no-restore -m:1 -nr:false
dotnet run --project AAEmu.UnitTests/AAEmu.UnitTests.csproj -c Release --no-build -- --maximum-parallel-tests 1

dotnet publish AAEmu.Login/AAEmu.Login.csproj -c Release -o artifacts/login
dotnet publish AAEmu.WorldServer/AAEmu.World/AAEmu.World.csproj -c Release -o artifacts/world
dotnet publish Tools/AsgardLauncher/AsgardLauncher.csproj -c Release -o artifacts/companion
```

Der übernommene Stand hat 8.280 automatisierte Tests bestanden. Reale
Spielerabnahme bleibt davon getrennt. Serielle Ausführung vermeidet bekannte
gegenseitige Einflüsse bestehender Tests auf gemeinsame Konfiguration.

Zum Spielen werden zusätzlich die passende 10.x-Clientversion, die nativen
ZoneHost-Komponenten, passende Spiel-/Weltdaten und MySQL benötigt. Diese Dateien
werden nicht mit diesem Quellrepository ausgeliefert. Ein erfolgreicher
.NET-Build allein ergibt noch keine startbereite Spielwelt.

## Installation und Betrieb

Die versionierten Dateien unter `Deploy/Asgard10` dokumentieren die bestehende
Installation. Sie sind auf deren Pfade und Netzwerk zugeschnitten und kein
universeller Ein-Klick-Installer. Aktuelle Details stehen in den unten verlinkten
Betriebsseiten und den jeweiligen Fachdateien.

* Instanzabhängige Einstellungen und Zugangsdaten gehören in geschützte lokale
  Konfiguration; `Config.Local.json` und Secret-Dateien werden nicht versioniert.
* Von Spielern verwendete Login-, World- und Stream-Adressen müssen aus dem LAN
  erreichbar sein. Loopback ist für interne Brücken und lokale Datenbankzugriffe
  vorgesehen, nicht als veröffentlichte Spieleradresse.
* Vor Wartung Spielerfreiheit prüfen, Welt speichern und gezielt rücknehmbare
  Laufzeit-/Konfigurationsänderungen vornehmen. Bestehende Spieler- und
  Benutzerdaten werden nicht durch alte Sicherungen zurückgesetzt.
* Karten und Straßen aus genau dem passenden Client erzeugen. Der enthaltene
  Imagegen-Entwurf unter `Art/MapRemaster` ist eine Illustration; seine Geometrie
  ist keine Navigationsgrundlage.
* Die laufende `Data/Companion/project.json` ist nach GM-Änderungen die maßgebliche
  Roadmap. Die Datei im Repository ist ein Release-Snapshot.

## Dokumentation und weitere Arbeit

| Thema | Dokument |
| --- | --- |
| Projektübernahme, Quellen und geplantes Branding | [AsgardAge-Projektstand](Docs/asgardage-project.md) |
| Companion, Anmeldung, Handel und Karten | [Companion](Docs/asgard-companion.md) |
| Auktionshaus, Marketplace und Loyalty | [Handel und Währungen](Docs/asgard10-commerce-companion.md) |
| Direkte GM-Administration | [GM-MCP](Docs/asgard10-mcp.md) |
| Bedarfsabhängiger Zonenbetrieb | [Zonenhosting](Docs/asgard10-zone-demand-hosting.md) |
| Mirage-Kauf und weltübergreifende Portale | [Mirage und Portale](Docs/asgard10-mirage-portals.md) |
| Clientänderungen | [Patch-Werkzeuge](Tools/AsgardClientPatches/README.md) |
| Katalogerzeugung | [Auktionskatalog](Tools/AsgardAuctionCatalog/README.md) |

Die zentrale interne Betriebsdokumentation wird in Outline gepflegt. GitHub ist
die Quelle dieses Forks; die vorhandene interne GitLab-Ablage ist aktuell mangels
verfügbarem GitLab-MCP noch nicht synchronisiert. Die frühere 1.2-Website bleibt
archiviert und ist kein Bestandteil einer bereits migrierten 10.x-Webplattform.

Nächste Schritte: laufende Spielerabnahme, daraus abgeleitete Korrekturen und
anschließend das sichtbare **AsgardAge**-Branding. Details und Abnahmegrenzen
stehen in der Projektübersicht und im Companion-Projektmonitor.

## Herkunft und Lizenz

AsgardAge baut auf **AAEmu / AAEmu-10.x** und der Arbeit seiner Mitwirkenden auf.
Die ursprüngliche Historie und Copyright-Hinweise bleiben erhalten. Die
technischen Projekt- und Assemblynamen `AAEmu.*` bezeichnen weiterhin diese Basis.

Die Lizenzbedingungen stehen in [LICENSE](LICENSE), [LICENSE.GPL](LICENSE.GPL)
und [LICENSE.MIT](LICENSE.MIT); vorhandene Datei- und Drittanbieterhinweise gelten
weiter. AsgardAge ist ein unabhängiges Fanprojekt und steht nicht in Verbindung
mit XL Games oder einem offiziellen ArcheAge-Betreiber. Spielmarken und
Spielinhalte gehören ihren jeweiligen Rechteinhabern.
