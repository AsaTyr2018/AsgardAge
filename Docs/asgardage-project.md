## AsgardAge · Projektstand und Übernahme

**Zweck:** eigener ArcheAge-10.x-PvE-Fork für eine kleine private Spielergruppe.
**Stand:** 08.12.2026; Quellübernahme, kein neues Serverdeployment.
**Betreiber:** Hauke Lenz / AsaTyr2018.
**Repository:** <https://github.com/AsaTyr2018/AsgardAge>.
**Lokaler Checkout:** `E:\CodexDev\ArcMu\AsgardAge`.

### Herkunft und übernommener Stand

Der neue Fork startet bei `98bec58f8858dbd5fd3c5290810257d43e1914b8` aus
`AAEmu/AAEmu-10.x`. Das ist exakt die Basis des bisher verwendeten Checkouts.
Alle 17 darauf folgenden lokalen Projektcommits bis einschließlich
`1a2f81892eb053c926a33a7606ebc8f4555f0e69` wurden als zusammenhängende Historie
übernommen. Es war kein Neuimplementieren oder konfliktbehaftetes Übertragen
einzelner Dateien nötig.

Enthalten sind:

* Einmalige LAN-Spielanmeldung, eigener gestalteter Launcher und authentifizierter
  Companion mit Windows-Kennwortspeicher, Charakterdaten und Auktionshandel.
* Direkter TLS-GM-MCP, geschützte Administration, Loyalty-Wallet und Projektpflege.
* Auktionsbot, kuratierter Marketplace, Warenkorb-/Loyalty-Korrekturen und
  begleitende Katalog-/Clientwerkzeuge.
* Bedarfsabhängiges Hosting von 133 regulären Hauptwelt-Zonen und separate
  Mirage-Einkaufswelt; native Startprüfung für alle 133 abgeschlossen.
* Mirage-Kauf-ID- und Portal-Weltzuordnung, GM-Ziel-XP, gezielte englische
  Lokalisierung, UI- und Diagnosekorrekturen.
* Companion 0.2.1: 99 Originalkarten, native Detailhierarchie, 2.555 Straßenlinien,
  103 katalogisierte Verkehrsrouten und ruhigere Markerbeschriftung.
* Tests, allgemeine Betriebsdokumentation, Deployment- und Rücknahmeverfahren.

Native Spiel-/Clientdaten, MySQL-Inhalte, Zugangsdaten und geschützte
Instanzkonfiguration sind nicht Teil dieser Quellübernahme. Der vorherige
Checkout bleibt erhalten; AsgardAge ist die Grundlage für weitere Änderungen.

`origin` bezeichnet den eigenen AsgardAge-Fork, `upstream` die ursprüngliche
AAEmu-10.x-Quelle. Änderungen erfolgen auf Aufgabenbranches. Ein Import auf einem
lokalen Aufgabenbranch bedeutet noch keinen veröffentlichten Remote-Stand.

### Branding nach Spielerabnahme

**AsgardAge** ist der bestätigte Projektname. Die Umstellung sichtbarer Namen
im Spiel und Companion ist ausdrücklich für nach dem laufenden Nutzertest
vorgemerkt. Diese Übernahme verändert weder die aktive Serverkonfiguration noch
Clientarchive, Startlinks oder laufende Companion-Prozesse.

Geplante Prüfpunkte für die spätere Branding-Änderung:

1. Server-/Realm-Anzeigename und relevante Ingame-Texte mit tatsächlichen
   Konfigurations- und Datenquellen abgleichen.
2. Companion-Titel, Navigationsmarke und Launcher-Gestaltung auf AsgardAge bringen.
3. Sichtbare Startlink-/Artefaktnamen und Dokumentation konsistent nachführen.
4. Technische Protokolle, Assemblynamen, interne Schlüssel, Konten, gespeicherte
   Kennwörter, Daten und Kompatibilität erhalten; erforderliche Migrationen gezielt
   planen, statt pauschal jedes Vorkommen von Asgard oder AAEmu zu ersetzen.
5. Login, Serverliste, Figuren, Markt und Spielstart nach dem Rollout prüfen.

`BRAND-01` steht dafür im Quell-Roadmap-Snapshot auf `Offen`. Die laufende
Server-Roadmap wird während des Tests nicht ersetzt.

### Prüfung und Abnahmegrenzen

Der importierte Stand wurde zuvor mit 8.280 automatisierten Tests und gegen
produktives LAN-HTTPS/MCP geprüft. Aus diesem neuen Checkout wurden Login, World,
Game und die Tests erneut erfolgreich gebaut und alle 8.280 Tests seriell
ausgeführt; auch der Windows-Companion baut separat ohne Fehler. Bestehende
Paket-/Analyzerwarnungen bleiben erhalten. Alle 133 gegenüber der ursprünglichen
Basis geänderten Dateien stimmten bei der Übernahme inhaltlich überein
(plattformbedingte Zeilenenden normalisiert). README-Verweise wurden geprüft;
keine Secret-Dateien oder privaten Schlüssel sind versioniert.

GitHub-CI berücksichtigt jetzt auch den eigenen `main`-Branch und führt die
Unit-Tests seriell aus. Lokale Erfolge ersetzen keine noch ausstehenden
Remote-CI-Prüfungen. Die Quellübernahme allein bestätigt keine neuen
Spielerkäufe, Reisen, vollständige Übersetzung oder Terrainnavigation.

Offene Spielerbefunde bleiben gültig: Marketplace-/Warenkorb-/HUD-Abnahme,
Mirage-Kauf und Portalwechsel, interaktive Kartenbedienung und echte Reisen,
restliche Sprachlücken und weitergehende Zonen-/Instanzfunktionen. Der neue Name
setzt keinen dieser Punkte automatisch auf erledigt.

Die bisherige 1.2-VM und Website bleiben archiviert. Dieser Fork enthält die
10.x-Weiterentwicklung; ein neues 10.x-Web-Wiki oder Webstore wird hier nicht
als bereits bereitgestellt ausgegeben.
