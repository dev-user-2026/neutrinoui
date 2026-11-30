# NeutrinoUI – Neutrino-Oberfläche für Enigma2-Receiver (OpenWebif-API)

Voraussetzung: .NET 10 SDK und ein Enigma2-Receiver mit OpenWebif (bei den meisten Images vorinstalliert).

    dotnet run --project NeutrinoUI.Desktop

## Video-Backend: LibVLC oder libmpv (Prototyp)
Standard ist LibVLC. Auf dem Desktop lässt sich im Menü unter Einstellungen → Video-Player (Eintrag 7) auf **libmpv** umstellen (gilt nach einem Neustart). mpv rendert per OpenGL direkt in ein Avalonia-Control (`MpvVideoView`), nutzt Hardware-Dekodierung mit Rückkopie (`hwdec=auto-copy-safe`) und entschachtelt Halbbilder (`vf=yadif`, damit 1080i/SD-Sender keinen Zeilenversatz zeigen) und hat einen eigenen Tonausfall-Wächter. Startet mpv nicht (Bibliothek fehlt, OpenGL-Fehler), fällt die App auf LibVLC zurück und nennt den Grund in der Statusmeldung.

Die native Bibliothek muss vorhanden sein: **Windows** `libmpv-2.dll` (64 Bit) liegt bereits in `NeutrinoUI.Desktop/native/` und wird beim Build neben `NeutrinoUI.exe` kopiert (zum Aktualisieren die Datei dort ersetzen). Bezugsquellen: `github.com/mpv-player/mpv` enthält nur den Quellcode und **keine** Windows-Binärdateien; die fertigen Builds stehen unter `github.com/shinchiro/mpv-winbuild-cmake/releases` (Archiv `mpv-dev-x86_64-….7z`, enthält `libmpv-2.dll`; mit 7-Zip entpacken), alternativ `github.com/zhongfly/mpv-winbuild/releases` oder SourceForge „mpv-player-windows“ → Ordner `libmpv` (Links dazu auf mpv.io/installation) – sie wird beim Build neben `NeutrinoUI.exe` kopiert; **Linux** Paket `libmpv2` (bzw. `libmpv1`); **macOS** `brew install mpv`. Die LibVLC-spezifischen Playlist-Optionen (`#EXTVLCOPT`) wertet mpv nicht aus. Android/iOS nutzen weiter LibVLC.

## Satellit und Frequenz
In der Infobar steht rechts neben dem Signal (SNR/AGC) der Satellit und die Frequenz des laufenden Senders, z. B. „Astra 1KR/1L/1M/1N · 12551 H“. Die Orbitalposition stammt aus der Service-Referenz, der Satellitenname aus `/api/getsatellites`; die Frequenz und Polarisation liest die App aus der Senderdatenbank des Receivers (`/etc/enigma2/lamedb5` bzw. `lamedb`, Download über `/file`), weil OpenWebif sie nicht direkt liefert. Ist die Datei nicht abrufbar, erscheint nur der Satellit (bei Kabel/Terrestrik „DVB-C“/„DVB-T“). Nur sichtbar, wenn das Signal angezeigt wird (Receiver wird mitgeschaltet).

## Version
Aktuelle Version: **0.2.0.0** (Hauptversion.Nebenversion.Patch.Build). Sie steht zentral in `Directory.Build.props` und gilt für alle Projekte; zu sehen in den Dateieigenschaften der `NeutrinoUI.exe`, im Fenstertitel, im Hauptmenü (Eintrag 7 „Version“) und als `versionName` der Android-APK (`dist\NeutrinoUI-<Version>.apk`; `versionCode` = zweite Stelle). **Bei jeder neuen Auslieferung wird die zweite Stelle um 1 erhöht** (0.1.0.0 → 0.2.0.0 → 0.3.0.0 …).

## Projektaufbau
| Projekt | Inhalt |
|---|---|
| `NeutrinoUI.Core` | gemeinsamer Code: Oberfläche (`OverlayView`), ViewModel, Enigma2-Client, LibVLC-Anbindung |
| `NeutrinoUI.Desktop` | Windows/Linux/macOS: Hauptfenster mit nativem Videobild und transparentem Overlay-Fenster (`NeutrinoUI.exe`) |
| `NeutrinoUI.Android` | Android: eine Ansicht mit Software-gerendertem Videobild und der Oberfläche darüber |

**Standardprojekt ist Desktop** – überall: `dotnet build` im Hauptordner nimmt `NeutrinoUI.slnx` (Desktop + Core, ohne Android-Voraussetzungen; es liegt nur diese eine Solution im Hauptordner); gestartet wird mit `run.cmd` bzw. `./run.sh` oder `dotnet run --project NeutrinoUI.Desktop`; in Visual Studio ist Desktop in der Solution das erste Projekt und damit beim ersten Öffnen das Startprojekt (danach merkt sich VS die Wahl pro Benutzer im Ordner `.vs`; sonst Rechtsklick auf `NeutrinoUI.Desktop` → „Als Startprojekt festlegen“); in VS Code startet F5 über `.vscode/launch.json` ebenfalls Desktop. Android gehört nicht zum Standard: `all/NeutrinoUI.All.slnx` enthält zusätzlich das Android-Projekt, das sich auch direkt bauen lässt (`dotnet build NeutrinoUI.Android -f net10.0-android …`, siehe Abschnitt Android).

## Android
Voraussetzungen: .NET-Workload `android` (`dotnet workload install android`), Android SDK und JDK (werden vom Workload-Setup bzw. Visual Studio installiert), Gerät mit USB-Debugging oder Emulator.

    dotnet build NeutrinoUI.Android -t:Run -f net10.0-android

Fehler `XA5300` (Android SDK nicht gefunden) bzw. Java-Warnung: Es fehlt ein JDK (ein reines JRE wie `jre1.8` genügt nicht; empfohlen JDK 21, z. B. `winget install Microsoft.OpenJDK.21`) und/oder das Android SDK. Beides lässt sich per Kommandozeile einrichten (Pfade anpassen):

    dotnet build NeutrinoUI.Android -t:InstallAndroidDependencies -f net10.0-android "-p:AndroidSdkDirectory=C:\Android\sdk" "-p:JavaSdkDirectory=C:\Program Files\Microsoft\jdk-21" -p:AcceptAndroidSDKLicenses=True

Danach mit denselben Pfaden bauen (`dotnet build NeutrinoUI.Android -f net10.0-android "-p:AndroidSdkDirectory=…" "-p:JavaSdkDirectory=…"`) oder die Umgebungsvariablen `ANDROID_HOME` und `JAVA_HOME` setzen. Alternativ installiert die Visual-Studio-Workload „Mobile development with .NET“ bzw. Android Studio beides.

Jeder Build von `NeutrinoUI.Android` erzeugt zusätzlich eine eigenständige, signierte APK und kopiert sie nach `dist\NeutrinoUI-<Version>.apk` (Signatur mit dem Debug-Schlüssel; abschaltbar mit `-p:BuildApk=false`). Installieren: `adb install -r dist\NeutrinoUI-<Version>.apk` oder die Datei auf das Gerät kopieren und dort öffnen (Installation aus unbekannten Quellen erlauben). Eine Release-APK entsteht mit `dotnet publish NeutrinoUI.Android -f net10.0-android -c Release` (Signatur: eigener Keystore über `AndroidKeyStore`-Eigenschaften, sonst Debug-Schlüssel).

- **Datenordner (öffentlich):** Einstellungen, Senderlisten-Kopie, Log und Sprachdateien liegen in `Documents/NeutrinoUI` und sind mit jedem Dateimanager oder per USB erreichbar. Dafür fragt die App beim ersten Start einmal nach dem Speicherzugriff (Android 11+: „Zugriff auf alle Dateien“ in den Systemeinstellungen, bis Android 10: Speicherberechtigung). Nach der Freigabe gilt der Ordner ab dem nächsten Start; vorhandene Einstellungen werden übernommen. Ohne Freigabe nutzt die App `Android/data/de.neutrinoui.app/files/NeutrinoUI/`. Wurde die Frage abgelehnt, lässt sich der Zugriff später in den App-Einstellungen von Android freigeben. (Die Berechtigung „alle Dateien“ ist für Google Play eingeschränkt, für selbst installierte APKs unproblematisch.)
- Die Oberfläche hat eine feste Designgröße (1280×720) und wird auf den Bildschirm skaliert; die App läuft im Querformat im Vollbild.
- **Bedienung per Touch:** Tippen ins Bild = Kanalliste, lange drücken = Info (bei Info: EPG), Tippen auf eine Listenzeile = wählen/aktivieren. Die Tastenleiste unten erscheint bei jeder Berührung und ersetzt die Tastatur (Kanal ±, Lautstärke, Stumm, Menü, Info, EPG, Ziffern). Zurück schließt Dialog/Menü/Liste, im TV-Bild beendet es die App. Eine angeschlossene Tastatur oder Fernbedienung funktioniert wie am Desktop (außer F11).
- Das Videobild wird auf Android per LibVLC-Callbacks in eine Bitmap gerendert (damit die Oberfläche darüber liegen kann). Das kostet CPU; bei sehr schwachen Geräten oder HD-Streams mit hoher Bildrate kann es ruckeln.
- Fällt der Ton während der Wiedergabe aus (Stream läuft, aber es werden keine Audiopuffer mehr ausgegeben), erkennt die App das nach ca. 8 s und startet die Wiedergabe automatisch neu. Unter Android lässt sich außerdem in den Einstellungen die Audioausgabe von LibVLC wählen (Automatisch / OpenSL ES / AudioTrack; gilt nach einem Neustart der App) – hilfreich, wenn die Standardausgabe auf dem Gerät Probleme macht.
- Geht die App in den Hintergrund (Home-Taste, Standby), wird die Wiedergabe beendet und beim Zurückkehren neu gestartet; das stellt auf Android TV meist auch den Ton wieder her. Von Hand geht das im Hauptmenü mit „Wiedergabe neu starten“.
- Der Receiver wird per unverschlüsseltem HTTP angesprochen (`usesCleartextTraffic` ist im Manifest erlaubt).

Beim ersten Start fragt die App nach Host/IP, Port und optional Benutzer/Passwort.
Die Einstellungen liegen in `%APPDATA%/NeutrinoUI/settings.json` (Linux: `~/.config/NeutrinoUI/`; Android: der öffentliche Ordner `Documents/NeutrinoUI` (nach Freigabe des Speicherzugriffs, siehe Abschnitt Android), bis dahin `Android/data/de.neutrinoui.app/files/NeutrinoUI/`; vorhandene Einstellungen werden dorthin übernommen),
das Passwort wird dort im Klartext gespeichert.

## Sprache
Die Oberfläche gibt es auf Deutsch und Englisch. Beim ersten Start gilt die Sprache des Betriebssystems (sonst Deutsch); umgestellt wird sofort im Menü unter Einstellungen → Sprache und in `settings.json` gespeichert.

Die Texte stehen in JSON-Dateien, je Sprache eine (`NeutrinoUI.Core/Languages/de.json`, `en.json`; sie sind in die App eingebettet). Format: ein flaches Objekt `"schluessel": "Text"`; `_name` ist der Anzeigename im Menü, `_culture` die Kultur für Datum und Zahlen (z. B. `fr-FR`). Platzhalter wie `{0}` müssen erhalten bleiben.

**Neue Sprache ohne Neukompilieren:** `de.json` kopieren, z. B. nach `fr.json`, übersetzen (`_name`, `_culture` anpassen) und die Datei in einen Ordner `Languages` legen – entweder neben die Programmdatei oder in den Einstellungsordner (`%APPDATA%/NeutrinoUI/Languages`, Linux `~/.config/NeutrinoUI/Languages`). Nach dem nächsten Start erscheint sie im Menü unter Einstellungen → Sprache. Dateien dort überschreiben gleichnamige eingebettete Sprachen, und es genügt, nur geänderte Schlüssel anzugeben; fehlende fallen auf Deutsch zurück. Fehlerhafte Dateien werden übersprungen (Eintrag im Log). Auf Android liegt der Ordner `Languages` im Datenordner (`Documents/NeutrinoUI/Languages`).

In XAML stehen Texte als `{local:T schluessel}`, im Code als `Loc.T("schluessel")` bzw. `Loc.T("schluessel", Argumente)`.

## Lokale Kopie der Senderlisten
Die Bouquets, ihre Sender und „Alle Kanäle“ liegen als lokale Kopie vor (`<Einstellungsordner>/cache/channels-<host>-<port>.json`, je Receiver). Die App verwendet **immer diese Kopie**; nur wenn es noch keine gibt (erster Start), holt sie die Listen vom Receiver und legt die Kopie an. Aktualisieren (neue Bouquets/Sender): Hauptmenü → **Senderlisten neu laden** (Eintrag 6, rechts steht der Stand der Kopie) oder F2 in der Kanalliste; das ersetzt die Kopie. EPG, Signal und die laufende Wiedergabe kommen weiterhin live vom Receiver. Zum Verwerfen die Datei im Ordner `cache` löschen.

## Start und Kanalliste
- Startsender ist der aktuelle Sender des Receivers (`/api/getcurrent`, ersatzweise `/api/statusinfo`, dann der zuletzt in der App benutzte Sender).
- Die Kanalliste öffnet im Bouquet des aktuellen Senders und markiert ihn; der laufende Sender trägt in der Liste ein ▶.
- Im Vollbild wird der Mauszeiger nach 2,5 Sekunden Ruhe ausgeblendet.

## Maus und Anzeige
- Im Vollbild wird der Mauszeiger nach kurzer Ruhe ausgeblendet – **nicht, solange ein Overlay aktiv ist** (Liste, Menü, EPG, Infobar, Ziffern, Lautstärke, Meldung, Tastenleiste); öffnet sich ein Overlay bei verborgenem Zeiger, erscheint er sofort wieder.
- Die Hinweisleiste unten im TV-Bild (Fenster und Vollbild) wird nach 4 Sekunden ohne Mausaktivität ausgeblendet und erscheint bei jeder Mausbewegung.
- Info (Taste I, Rechtsklick) zeigt über der Infobar den Langen EPG der laufenden Sendung, wie in der Kanalliste.
- Bei Mausbewegung über dem TV-Bild erscheinen oben mittig der laufende Sender, die laufende Sendung und in einer dritten Zeile die verbleibende Laufzeit („noch 23 min“; im Menü unter Einstellungen → Restlaufzeit abschaltbar). Farbe wie die Uhr, Größe wie die Überschrift der Kanalliste; sie verschwinden zusammen mit der Hinweisleiste.
- Beim Öffnen einer Kanalliste (Bouquet oder „Alle Kanäle“) und beim Bouquet-Wechsel wird der laufende Sender markiert, sofern er in der Liste vorkommt.

## Umschalten und Kanalliste
- Der Receiver-Befehl zum Umschalten wird per `getcurrent` geprüft und bei Bedarf bis zu zweimal wiederholt (Meldung „Der Receiver schaltet nicht um“, wenn er nicht reagiert). Gilt nur, wenn der Receiver mitgeschaltet wird.
- Enter bzw. Klick im TV-Bild öffnet „Alle Kanäle“, wenn der aktuelle Sender in keinem Bouquet steht, sonst die Kanalliste.
- Info-Fenster (Langer EPG über der Infobar), EPG-Fenster und Kanalliste haben dieselbe Höhe (EPG-Fenster und Kanalliste 690 px, Langer EPG im Info-Fenster 460 px wie der Lange EPG der Kanalliste).

## Standby des Receivers
Ist der Receiver im Standby, bewirkt ein „zap“ über OpenWebif nichts Sichtbares: Der Dienst wird nur im Hintergrund gestartet, und beim Aufwecken stellt Enigma2 den Sender von vor dem Standby wieder her. Die App schaltet den Receiver deshalb im Standby nicht mit, zeigt einmal einen Hinweis und zieht auch nicht mehr dessen (alten) Sender nach; das Bild kommt weiterhin per Stream. Aufwecken: Menü → Receiver → Aufwecken.

## Laufzeit im Langen EPG
Die Zeitzeile des Langen EPG (Kanalliste, EPG-Liste und Infobar) zeigt neben der Gesamtlaufzeit – läuft die Sendung gerade – auch die Restlaufzeit, z. B. „Fr 20:15 – 21:00 · 45 min · noch 23 min“; sie zählt live mit.

## Hover
Fährst du mit der Maus über eine Zeile der Kanalliste („Alle Kanäle“ eingeschlossen), der EPG-Events oder des EPG-Fensters, zeigt der Lange EPG die Sendung unter der Maus: bei einem Sender dessen laufende Sendung, bei einem Event diese Sendung. Auch wenn die Kanalliste geöffnet (oder neu aufgebaut) wird, während die Maus still über einer Zeile steht, gilt der Hover sofort für diese Zeile. Bei einem Sender in der Kanalliste zeigen außerdem die EPG-Events rechts die kommenden Sendungen dieses Senders (das EPG wird bei ruhender Maus nachgeladen); wechselt die Maus von der Zeile in das EPG-Fenster rechts (Langer EPG/Sendungen), bleibt das EPG des Hover-Senders samt Hover-Markierung der Zeile stehen (kurze Schonfrist von 400 ms für den Spalt dazwischen); mit dem Mausrad im EPG-Fenster (Sendungen, leere Fläche und Titel; nur über dem Text des Langen EPG scrollt der Text) werden dann die kommenden Sendungen des Hover-Senders gescrollt/gewählt (der Lange EPG zeigt die gewählte Sendung), nicht die des markierten Senders; kehrt die Maus aus dem EPG-Fenster in die Kanalliste zurück, gilt der Hover wieder dem Sender unter der Maus (Sendungsliste und Langer EPG beginnen neu bei dessen laufender Sendung); erst wenn die Maus beides verlässt, erscheinen wieder die Sendungen des markierten Senders. Die Zeile unter der Maus erhält einen sehr transparenten Hintergrund in der Farbe der Markierung; die Auswahl selbst bleibt unverändert. Tastatur oder Mausrad nehmen den Hover zurück, der Lange EPG folgt dann wieder der Markierung.

## Scrollen
- Alle Listen (Kanalliste, EPG-Events, EPG, Menü) haben rechts eine Scrollleiste, sobald es mehr Einträge als Platz gibt; sie lässt sich ziehen.
- Der Lange EPG scrollt mit dem Mausrad (auch über der Infobar). Solange der Mauszeiger über dem Langen EPG der Info steht, bleibt die Infobar sichtbar (der Timer ruht). Verlässt der Zeiger den EPG, startet die Infobar-Dauer; geht er wieder darauf, wird der Timer zurückgesetzt.

## Linux
Unter Debian/X11 funktionieren Klicks ins Videobild auch dann, wenn sie im Hauptfenster statt im Overlay ankommen (Klick = Kanalliste, Doppelklick = Vollbild, Rechtsklick = Info/EPG, Mittelklick = Menü).

## Klickbare Tastenanzeigen
Die Tastenanzeigen unten in allen Ansichten (TV-Bild, Kanalliste, EPG, Menü) sind Buttons und wirken wie ein Tastendruck.

## Kanalliste
- 18 Sender sichtbar. Rechts daneben: oben (2/3) der **Lange EPG** mit dem Sendungstext der markierten Sendung, unten (1/3) die **EPG-Events** (kommende Sendungen des markierten Senders).
- Die Funktionsleiste unter der Kanalliste zeigt in einer Zeile: **F1 Alle Kan.** (im Alle-Kanäle-Modus „F1 Bouquet“), **F2 Akt.** (Senderlisten neu laden), **F3 Sort:** + aktuelle Sortierung, **F4 EPG**, **F5 Bouquets** (Bouquetliste). Das Kanallisten-Fenster ist dafür 680 px breit.
- Im Kopf der Kanalliste (und der EPG-Liste) erscheinen beim Hover über dem Kopf bzw. Titel (bei Touch-Bedienung auf Android immer sichtbar, mit Maus per Hover) links ◀ (Bouquet bzw. Sender zurück), ▲ (Eintrag rauf) und „Seite rauf“ (zwei Pfeile übereinander), rechts „Seite runter“, ▼ (Eintrag runter) und ▶ (Bouquet bzw. Sender vor). Ein Seitenwechsel (auch mit Bild ↑/↓) blättert um genau eine Seitenlänge (die letzte Seite darf kürzer sein) und behält die Position der Markierung innerhalb der Seite: Bei 10 Einträgen pro Seite und Markierung auf Eintrag 5 steht nach „Seite vor“ Eintrag 15 markiert (die zweite Seite beginnt mit Eintrag 11). ▲/▼ und Seitenwechsel rotieren: nach dem Ende geht es am Anfang weiter und umgekehrt. Beim Seitenwechsel wird vor der Rotation zuerst der letzte (Seite runter) bzw. erste Eintrag (Seite rauf) der Liste markiert; erst der nächste Druck springt zur anderen Seite. Die Schaltflächen und die Tasten ↑/↓ (Eintrag) und Bild ↑/↓ (Seite) verwenden dieselbe Logik. Die Positionsanzeige „x/xxx“ gibt es nirgends mehr.
- Klick auf eine Sendung bei den EPG-Events zeigt deren Text im Langen EPG; das Mausrad über den EPG-Events wählt die Sendung, über der Kanalliste den Sender.

## EPG eines Senders
Taste E (bzw. Rechtsklick bei sichtbarer Infobar): links die Sendungen des Senders (18 Zeilen, wie die Kanalliste), rechts der Lange EPG der markierten Sendung über die volle Höhe. ◀ ▶ bzw. ←/→ wechseln den Sender.

## Videobild (LibVLCSharp)
Das Videobild kommt per Enigma2-Stream und wird mit LibVLC abgespielt. Die Stream-URL liefert das Web-Interface selbst:
`/web/stream.m3u?ref=<service-ref>&name=<name>` (Playlist, wie beim Anklicken eines Senders im OpenWebif).
So passen Port (8001 bzw. 8002 transcodiert) und Anmeldedaten automatisch. Schlägt der Abruf fehl, nutzt die App
ersatzweise `http://<host>:<Stream-Port>/<service-ref>`.
Auf dem Desktop ist die Oberfläche ein eigenes, transparentes Fenster (`OverlayWindow`, enthält die `OverlayView`), das dem Hauptfenster gehört und automatisch über dem Videobild mitläuft (Menü → Einstellungen → UI-Transparenz).

- Windows: LibVLC kommt über das NuGet-Paket `VideoLAN.LibVLC.Windows` automatisch mit.
- macOS: `VideoLAN.LibVLC.Mac` (automatisch).
- Linux: VLC installieren, z. B. `sudo apt install vlc libvlc-dev`. Für die Transparenz wird ein Compositor benötigt, unter Wayland ggf. X11/XWayland.

Im Verbindungsdialog gibt es drei Optionen: Stream anzeigen, Stream-Port, „Receiver beim Umschalten ebenfalls umschalten“.
Standardmäßig bleibt der Receiver unberührt (Umschalten ändert nur den Stream, Lautstärke/Stumm gelten lokal im Player). Die Lautstärke des Players startet bei 50 und wird nicht mit dem Receiver abgeglichen.

## Verwendete API-Endpunkte
`/api/about`, `/api/bouquets`, `/api/getservices`, `/api/getcurrent`, `/api/zap`,
`/web/stream.m3u`, `/api/epgnow`, `/api/epgnext`, `/api/epgservice`, `/api/vol`, `/api/signal`, `/api/powerstate`

## Tasten
| Taste | Funktion |
|---|---|
| ↑ / ↓ | Zappen (TV) bzw. Auswahl (Listen) |
| ← / → oder + / − | Lautstärke |
| Leertaste | Stumm |
| Enter | Kanalliste (Bouquet des aktuellen Senders) öffnen / Auswahl bestätigen |
| F1 (nur in der Kanalliste) | „Alle Kanäle“: alle Dienste des Receivers (nicht nur die der Bouquets), alphabetisch, ohne ◀ ▶-Umschaltung; F1 in dieser Liste geht zurück zur Bouquet-Liste |
| M oder Tab | Hauptmenü |
| I | Infobar ein/aus |
| E | EPG |
| 0 | Im TV-Bild allein gedrückt (keine Zifferneingabe aktiv): zwischen den beiden letzten Sendern umschalten |
| 0–9 | Öffnet das Ziffern-Overlay (klickbare Ziffern, OK, Abbrechen); Kanal-Direktwahl über die durchgängige Nummer, bis 4 Ziffern; per Tastatur nach 2 s automatisch (im Menü: Menüpunkt) |
| F5 / Klick auf den Kopf der Kanalliste | Liste aller **Bouquets** ein-/ausblenden; ein Klick (oder Enter) auf ein Bouquet zeigt dessen Kanalliste mit dem zuletzt gewählten Sender dieses Bouquets markiert, sonst dem ersten (Esc/F5 schließt die Liste ohne Wahl) |
| F1–F4 | Rot/Grün/Gelb/Blau (Alle Kanäle, Aktualisieren, Sortierung, EPG); in der Kanalliste auch per Mausklick auf die Fußzeile |
| ← / → im EPG | Anderen Sender des Bouquets anzeigen (auch ◀ ▶ im EPG-Titel) |
| Bild↑ / Bild↓ | Seitenweise blättern |
| Esc | Zurück / Schließen; im TV-Bild: Beenden |
| Mausrad | Außerhalb aller Fenster der Oberfläche (freie Bildfläche): Lautstärke, in jedem Modus. Auf einem Fenster: in Listen nächstes/vorheriges Element markieren; über dem Langen EPG: Text scrollen; über der Infobar im TV-Bild: Lautstärke |
| Klick neben Kanalliste/EPG/Menü | schließt das Fenster |
| Rechtsklick | Im TV-Bild: Infobar anzeigen (nach kurzer Wartezeit auf einen möglichen Doppelklick); ist die Infobar sichtbar: EPG des Senders; auf der Infobar oder ihrem Langen EPG: Infobar schließen |
| Rechter Doppelklick | Im TV-Bild: zwischen den beiden letzten Sendern umschalten (wie „0“) |
| Rechtsklick auf einen Sender (Kanalliste, auch „Alle Kanäle“) | EPG-Liste dieses Senders (Zurück mit Esc oder Klick neben das Fenster) |
| Klick auf die Uhr (oben rechts) | Uhr ein/aus (auch im Menü unter Einstellungen → Uhr) |
| Mittlere Maustaste (Scrollrad-Klick) | Im TV-Bild: Hauptmenü öffnen; im offenen Menü: schließen |
| Doppelklick | Vollbild umschalten |
| Linksklick | Im TV-Bild: Kanalliste öffnen (kurz verzögert); in Listen: Kanal umschalten / Menüpunkt wählen; ◀ ▶ im Titel der Kanalliste wechselt das Bouquet |
| F11 | Vollbild |
