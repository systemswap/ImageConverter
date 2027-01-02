# Fehlergedächtnis

Behobene Fehler und Fallen, zeitlich nach der Behebung geordnet, neue Einträge
ans Ende. Vor Änderungen an einer der genannten Stellen hier nachlesen.
Einträge bleiben stehen, auch wenn der Code inzwischen anders aussieht.

Jeder Eintrag: entdeckt / behoben (Version, Commit), was, in welcher
Situation, warum, wie und warum so, was man nicht tun sollte, wo im Code,
Test oder Nachweis.

---

## 1. Telemetrie: ONNX Runtime sendet Nutzungsdaten an Microsoft

- **Entdeckt:** 0.4.17 (Commit `123b17f`, 07.10.2026), bei der Durchsicht für
  Linux. **Behoben:** 0.4.18 (Commit `62cd553`).
- **Was:** Die offiziellen Builds der ONNX Runtime (NuGet
  `Microsoft.ML.OnnxRuntime`, hier 1.30.0) haben Telemetrie standardmäßig an.
  Unter Linux und macOS steckt ein Uploader (1DS) an
  `mobile.events.data.microsoft.com` in `libonnxruntime.so`; beim ersten
  Zugriff legt er `~/.cache/Microsoft/DeveloperTools/.onnxruntime/deviceid`
  (dauerhafte Geräte-Kennung) und `onnxruntime.db` (Zwischenspeicher für
  Ereignisse) an. Unter Windows laufen die Ereignisse über ETW.
- **Situation:** sobald die KI-Funktionen die Laufzeit starten (`OrtEnv`,
  `InferenceSession`). Unter Windows bis 0.4.17 unbemerkt; der Hinweis steht
  nur in `Privacy.md` des NuGet-Pakets.
- **Warum:** Voreinstellung des Herstellers; abschaltbar nur zur Laufzeit über
  die Umgebungsvariable `ORT_DISABLE_TELEMETRY=1` (muss *vor* dem Start der
  Laufzeit gesetzt sein) oder über die API (`DisableTelemetryEvents`, wirkt
  erst nach einem ersten Ereignis).
- **Wie behoben:** dreifach –
  `NativeLibraries.Configure()` ganz am Anfang von `Main` setzt die Variable
  per `setenv` in der Umgebung des Prozesses; `OnnxSessions.Get` setzt sie
  vor der ersten Sitzung noch einmal und ruft `DisableTelemetryEvents`; das
  `AppRun` der AppImage exportiert sie schon vor dem Programmstart.
- **Nicht tun:** Nur `Environment.SetEnvironmentVariable` benutzen – das ändert
  unter Linux nur die Kopie von .NET, die native Bibliothek liest mit `getenv`
  die echte Umgebung und sieht den Schalter nicht. Die ONNX Runtime nicht
  aktualisieren, ohne `Privacy.md` des neuen Pakets zu lesen und den Nachweis
  unten zu wiederholen.
- **Wo:** `ImageConverter.Core/Platform/NativeLibraries.cs`
  (`DisableOnnxTelemetry`), `ImageConverter.Core/Ai/OnnxModels.cs`
  (`EnsureNoTelemetry`), `ImageConverter.Desktop/Program.cs`, `AppRun` in
  `publish.sh`.
- **Test/Nachweis:** `PlatformTests.OnnxTelemetry_SwitchReachesTheNativeEnvironment`
  (schlägt ohne `setenv` fehl – Gegenprobe gemacht). Von Hand: kleines
  Testprogramm ohne Netz (`unshare -rn`) mit eigenem `HOME` – ohne Abschaltung
  entstehen `deviceid` und `onnxruntime.db`, mit Abschaltung keine Datei.
- **Andere Projekte:** Wer die ONNX Runtime ebenso einbindet, ist genauso
  betroffen (z. B. OCR mit ONNX-Modellen).

## 2. Fremde native Bibliotheken neben dem Programm: SetNativeLibraryDirectory wirkt nicht

- **Entdeckt:** 0.4.18 in Arbeit (07.10.2026), beim Auslagern der nativen
  Bibliotheken nach `Tools/`. **Behoben:** 0.4.18 (Commit `62cd553`), bevor es
  ausgeliefert wurde.
- **Was:** Das Programm brach beim ersten Zugriff auf ImageMagick mit
  `DllNotFoundException: Magick.Native-Q16-x64.dll` ab, obwohl die Bibliothek
  in `Tools/ImageMagick/` lag.
- **Situation:** Veröffentlichung mit ImageMagick und ONNX Runtime außerhalb
  der Programmdatei (Ziel: in EXE/AppImage nur Programm, .NET und Avalonia;
  fremde Bibliotheken je in eigenem Ordner daneben).
- **Warum:** `MagickNET.SetNativeLibraryDirectory` ist für das alte .NET
  Framework gedacht; unter .NET 10 sucht der `DllImport` weiter nur im
  Programmordner und im Laufzeitordner.
- **Wie behoben:** eigener `NativeLibrary.SetDllImportResolver` für die
  Magick.NET-Assembly und für die ONNX-Runtime-Assembly (deren eingebauten
  Resolver vorher mit `OrtEnv.DisableDllImportResolver = true` abschalten,
  sonst meldet sie einen Konflikt). Fehlt der Ordner `Tools/…` (Start aus der
  IDE, Tests), liefert der Resolver nichts und es gilt die normale Suche.
  Das Build-Target `ForeignNativeLibrariesBesideProgram` in
  `ImageConverter.Desktop.csproj` legt die Dateien mit
  `ExcludeFromSingleFile` nach `Tools/ImageMagick` und `Tools/OnnxRuntime`.
- **Nicht tun:** Sich auf `SetNativeLibraryDirectory` verlassen;
  `LD_LIBRARY_PATH` setzen (erbt jedes Programm, das ImageConverter startet,
  z. B. Dateimanager über `xdg-open`, und gilt unter Windows nicht).
  Programmordner bei einer AppImage nicht über `AppContext.BaseDirectory`
  bestimmen – das ist das schreibgeschützte Innere unter `/tmp/.mount_…`.
- **Wo:** `ImageConverter.Core/Platform/NativeLibraries.cs`,
  `ImageConverter.Core/Platform/AppLocations.cs`,
  `ImageConverter.Desktop/ImageConverter.Desktop.csproj`.
- **Test/Nachweis:** `PlatformTests` (Programmordner); von Hand: Testprogramm
  mit den Bibliotheken nur in `Tools/` – `/proc/self/maps` zeigt beide aus
  `Tools/` geladen.

## 3. Telemetrie: Avalonia meldet jeden Build (Avalonia.BuildServices)

- **Entdeckt:** 0.4.18 (Commit `62cd553`, 07.10.2026). **Behoben:** 0.4.19
  (Commit `21a8cd2`).
- **Was:** Das Paket `Avalonia.BuildServices` (kommt automatisch mit Avalonia)
  führt vor jedem Kompilieren die `AvaloniaStatsTask` aus und meldet Projekt,
  Avalonia-Version, Zielsystem und System an den Server von Avalonia.
- **Situation:** jeder Build in Rider, Visual Studio oder mit `dotnet` – auch
  auf dem Windows-Rechner, auf dem bis 0.4.17 entwickelt wurde. Dort war
  `AVALONIA_TELEMETRY_OPTOUT` vermutlich nicht gesetzt, die Builds bis 0.4.17
  wurden also wahrscheinlich gemeldet (nicht mehr nachprüfbar).
- **Warum:** Voreinstellung des Herstellers; abschaltbar nur über die
  Umgebungsvariable `AVALONIA_TELEMETRY_OPTOUT=1`, die auf einem neuen Rechner
  oder in der IDE leicht fehlt.
- **Wie behoben:** `Directory.Build.targets` definiert ein leeres Target
  `AvaloniaStats`. Diese Datei lädt MSBuild nach den Paket-Targets, die letzte
  Definition gilt – die Meldung entfällt auf jedem Rechner, unabhängig von der
  Umgebung. Die Build-Skripte setzen die Variable zusätzlich.
  Verworfen: nur die Variable (hängt am Rechner); das Paket mit
  `ExcludeAssets` ausschließen (bei einer neuen Avalonia-Fassung mit anderem
  Paketnamen wirkungslos, das Target heißt seit Jahren gleich).
- **Nicht tun:** `Directory.Build.targets` löschen oder umbenennen. Nach einem
  Avalonia-Update prüfen, ob das Target noch `AvaloniaStats` heißt
  (`~/.nuget/packages/avalonia.buildservices/<version>/buildTransitive/*.targets`).
- **Wo:** `Directory.Build.targets`.
- **Nachweis:** Build ohne Netz (`unshare -rn`) und ohne die Variable mit
  `-v:d`: MSBuild meldet „Das Ziel "AvaloniaStats" … wird durch das Ziel …
  aus Directory.Build.targets außer Kraft gesetzt“, die `AvaloniaStatsTask`
  läuft nicht. Gegenprobe ohne die Datei (mit gesetzter Variable): die Aufgabe
  läuft.

## 4. ImageMagick: Netzzugriff und externe Programme über einen Pfad wie „https://…“

- **Entdeckt:** 0.4.20 (Commit `029962b`, 07.10.2026), bei der Prüfung auf
  Netzzugriffe. **Behoben:** 0.4.21.
- **Was:** Bekommt ImageMagick einen Pfad wie `https://…` (oder `http:`,
  `ftp:`, `url:`), stellt es eine DNS-Anfrage und ruft das externe Programm
  `curl` auf, um die Datei zu holen. Die Standardrichtlinie von Magick.NET
  sperrt nur MVG, MSL, EPHEMERAL und `@`/`|`-Pfade, nicht das Netz.
- **Situation:** Dateinamen kommen aus Dateidialog, „Öffnen mit …“, Drag &
  Drop und der Kommandozeile – ein präparierter Aufruf hätte eine Verbindung
  oder ein fremdes Programm auslösen können. Ein SVG mit eingebettetem
  fremdem Bild lädt dagegen nichts nach (librsvg holt keine externen Adressen
  – geprüft).
- **Warum:** ImageMagick behandelt solche Pfade als „Coder“ und holt sie über
  Delegates (externe Programme).
- **Wie behoben:** `ImageMagickPolicy.Apply()` ergänzt die Standardrichtlinie
  um die Coder `HTTP, HTTPS, FTP, URL` und sperrt alle Delegates (externe
  Programme – ImageConverter braucht keine, alle Formate sind eingebaut).
  Die Konfiguration schreibt Magick.NET nach
  `~/.local/share/ImageConverter/ImageMagick` (Windows `%LOCALAPPDATA%`).
- **Nicht tun:** Die Richtlinie erst nach dem ersten Zugriff auf ImageMagick
  setzen – dann greift sie nur teilweise (im Test: Delegate-Regel ja,
  Coder-Regel nein). Deshalb in `NativeLibraries.Configure()` ganz am Anfang
  von `Main` und in den Tests über einen Modul-Initialisierer (`TestSetup`).
- **Wo:** `ImageConverter.Core/Platform/ImageMagickPolicy.cs`,
  `NativeLibraries.Configure`, `ImageConverter.Tests/TestSetup.cs`.
- **Test:** `PlatformTests.ImageMagick_RefusesNetworkAddresses` (Gegenprobe
  ohne Richtlinie: `MagickDelegateErrorException`, also curl-Versuch),
  `ImageMagick_PolicyBlocksExternalPrograms`. Von Hand ohne Netz
  (`unshare -rn`) mit protokollierten `getaddrinfo`/`connect`-Aufrufen: ohne
  Richtlinie DNS-Anfrage, mit Richtlinie keine.

## 5. „Ordner öffnen“ stürzte ohne xdg-open ab

- **Entdeckt:** 0.4.17 (Commit `123b17f`, 07.10.2026), bei der Durchsicht für
  Linux (im Betrieb noch nicht aufgetreten). **Behoben:** 0.4.22.
- **Was:** Die Knöpfe „Ordner öffnen“ (nach dem Export) und „Modellordner
  öffnen“ (KI) riefen `xdg-open` direkt mit `Process.Start` auf, ohne
  Fehlerbehandlung. Fehlt `xdg-open` (schlankes Linux, manche Container),
  wirft das eine `Win32Exception` im Klick-Handler – das Programm stürzt ab.
- **Wie behoben:** `FolderOpener.TryOpen` probiert `xdg-open`, dann
  `gio open` (Windows: Explorer, macOS: `open`) und liefert `false`, statt zu
  werfen; die Oberfläche zeigt dann „Kein Dateimanager gefunden“ mit dem Pfad.
- **Nicht tun:** wieder `Process.Start` für den Dateimanager ohne
  Fehlerbehandlung direkt im Klick-Handler.
- **Wo:** `ImageConverter.Ui/Services/FolderOpener.cs`, Aufrufe in
  `Views/MainView.axaml.cs` (`OnOpenExportFolderClick`) und
  `Ai/AiViewModel.cs` (`OpenFolder`).
- **Test:** `SystemToolsTests.OpenFolder_WithoutFileManager_ReportsInsteadOfCrashing`
  (leerer `PATH`; zeigt im selben Test, dass der alte direkte Aufruf wirft).

## 6. Druckdialog: konnte bei hängendem Druckdienst einfrieren

- **Entdeckt:** 0.4.17 (Commit `123b17f`, 07.10.2026), bei der Durchsicht für
  Linux (im Betrieb noch nicht aufgetreten). **Behoben:** 0.4.22.
- **Was:** Der Druckdialog holte die Druckerliste (`lpstat`, unter Windows
  der Druckdienst) synchron im Konstruktor – die Oberfläche stand, bis die
  Antwort kam. Zusätzlich las `SystemPrinters.RunWithExit` die Ausgabe mit
  `ReadToEnd()` *vor* `WaitForExit(15000)`: Hängt CUPS, wartete es
  unbegrenzt, die 15 Sekunden griffen nie.
- **Wie behoben:** Druckerliste im Hintergrund (`LoadPrintersAsync`); bis dahin
  steht „Als PDF speichern“ da, der Standarddrucker wird danach nur
  vorgewählt, wenn der Benutzer noch nichts anderes gewählt hat. Ausgabe
  parallel lesen, begrenzt warten, bei Zeitüberschreitung den Prozess beenden
  und `TimeoutException` werfen (die Aufrufer fangen sie ab).
- **Nicht tun:** `ReadToEnd()` vor dem begrenzten Warten; Systemabfragen
  synchron im Konstruktor eines Dialogs.
- **Wo:** `ImageConverter.Ui/ViewModels/PrintDialogViewModel.cs`
  (`LoadPrintersAsync`), `ImageConverter.Core/Printing/SystemPrinters.cs`
  (`RunWithExit`).
- **Test:** `SystemToolsTests.PrintService_Hanging_TimesOutAndIsStopped`
  (`sleep 30`, Grenze 300 ms; Gegenprobe mit der alten Reihenfolge: hängt
  30 s, schlägt fehl).

## 7. publish.ps1 veröffentlichte unter Windows nichts: zwei Tests nur für Linux

- **Entdeckt:** 0.4.22 (Commit `8259513`, 07.10.2026), beim ersten Bau unter
  Windows nach der Weiterentwicklung unter Linux. **Behoben:** 0.4.23.
- **Was:** `published\` blieb leer. `publish.ps1` führt vorher alle Tests aus
  und bricht bei einem Fehler ab („Tests fehlgeschlagen - nichts
  veroeffentlicht“); zwei Tests schlugen unter Windows fehl.
- **Situation:** Tests, die unter Linux geschrieben und nur dort ausgeführt
  wurden.
- **Warum:**
  `ProgramFolder_AppImage_IsFolderOfTheAppImageFile` – `Path.GetDirectoryName`
  macht unter Windows aus `/home/user/Programme` den Pfad
  `\home\user\Programme`. `OpenFolder_WithoutFileManager_ReportsInsteadOfCrashing`
  – ein leerer `PATH` hilft unter Windows nicht: `CreateProcess` sucht immer
  auch im Systemordner und findet `explorer.exe`. `TryOpen` liefert dort
  `true` und öffnet bei jedem Testlauf ein Explorer-Fenster.
- **Wie behoben:** Beide Tests kehren unter Windows sofort zurück, wie
  `PrintService_Hanging_TimesOutAndIsStopped`. Eine AppImage gibt es unter
  Windows nicht, und `explorer.exe` fehlt dort nie – die Fälle treten nicht auf.
- **Nicht tun:** Tests, die Unix-Pfade erwarten oder Programme über `PATH`
  verstecken, ohne Weiche für Windows schreiben. Nach Arbeit unter Linux vor
  dem Windows-Bau `dotnet test` unter Windows laufen lassen.
- **Wo:** `ImageConverter.Tests/PlatformTests.cs`,
  `ImageConverter.Tests/SystemToolsTests.cs`.
- **Nachweis:** `publish.ps1` unter Windows: vorher 2 von 169 Tests
  fehlgeschlagen, nichts veröffentlicht; danach 169 bestanden,
  `published\windows-x64\ImageConverter.exe` startet (Titel
  „ImageConverter 0.4.22“).

## 8. Bildwechsel langsam: ImageMagick rechnet nur auf einem Kern

- **Entdeckt:** 0.4.24 (Commit `bb10203`, 08.10.2026), beim Benutzen
  am Blättern zwischen Bildern bemerkt. **Behoben:** 0.4.25.
- **Was:** Das Blättern dauerte bei großen Fotos mehrere Sekunden. Gemessen
  an einem 6000 × 4000-JPEG (Release, 16 Kerne): Laden 0,4 s, Anzeige 0,1 s,
  **Verkleinern auf 2048 px gamma-korrekt 2,8 s** (Umrechnung nach linear
  1,6 s, Lanczos 1 s). Das Verkleinern läuft bei jedem Wechsel für die
  Größenschätzung und, sobald Größe/Schärfen/Rauschen eingestellt sind, für
  die Vorschau. Solange zeigte die Vorschau noch das *vorige* Bild.
- **Warum:** `Magick.NET-Q16-AnyCPU` ist ohne OpenMP gebaut
  (`ResourceLimits.Thread` = 1, `MagickNET.Features` ohne OpenMP) – jede
  Operation läuft auf einem Kern. Die Vorschau zeigte `AdjustedBitmap ??
  FullBitmap`, und `AdjustedBitmap` gehörte bis zur neuen Berechnung noch zum
  vorigen Bild.
- **Wie behoben:** `ImageOps.Resize` zerlegt Bilder ab 1 Megapixel (sRGB) in
  Zeilenstreifen (waagerecht skalieren) und dann Spaltenstreifen (senkrecht)
  und rechnet sie parallel; sRGB ↔ linear über Tabellen mit den Formeln von
  ImageMagick. 2,9 s → 0,75 s, bei normalem Verkleinern pixelgleich.
  `SetDocumentAsync` verwirft die alte Vorschau bei neuem Bild oder neuer
  Größe; die Render-Schleife verwirft Ergebnisse für ein inzwischen
  gewechseltes Bild.
- **Nicht tun:** Die Streifen über ImageMagick zerschneiden und zusammensetzen
  (`CloneArea`, `AppendVertically`) – das kostete selbst rund 1 s auf einem
  Kern; deshalb Pixel-Arrays (`ToShortArray`/`ReadPixels` mit
  `StorageType.Quantum`, `Short` wirft). Pixel der gemeinsamen Quelle nur
  unter `lock` lesen. Nicht annehmen, dass ImageMagick „sowieso parallel“
  rechnet – vor teuren Operationen messen.
- **Wo:** `ImageConverter.Core/Imaging/ImageOps.cs` (`ResizeInStrips`),
  `ImageConverter.Ui/ViewModels/MainViewModel.Preview.cs`.
- **Test:** `ImageOpsTests.Resize_LargeImage_InStrips_MatchesImageMagick`
  (Vergleich mit dem einfachen Weg, mit Alpha, Adobe-RGB-Profil, EXIF, 8 Bit),
  `ConcurrentOperations_OnSameSource_AreSafe` jetzt über der Schwelle.
  Messung mit einem Testprogramm unter `<testordner>\bench`.

## 9. Tiefen hellte Gesichter mit auf

- **Entdeckt:** 0.4.27 (Commit `06baede`, 08.10.2026), beim Benutzen an einem
  Familienfoto (Innenraum, dunkler Flur hinten). **Behoben:** 0.4.28.
- **Was:** „Tiefen“ sollte nur den dunklen Flur aufhellen, hellte aber auch
  Gesichter, Haare und Augenpartie merklich auf.
- **Warum:** Zwei Gründe. (1) Die Wirkung reichte bis Umgebungshelligkeit 0,6 –
  gemessen lagen Flur 0,08, Türrahmen 0,15, Haare/Augenpartie 0,36–0,40,
  Wangen 0,6; bei +80 bekam die Augenpartie rund ein Drittel mehr Helligkeit.
  (2) Der kantenerhaltende Filter (Guided Filter, eingeführt gegen Lichthöfe)
  folgt auch kleinen dunklen Stellen – Pupillen, Nasenlöcher, Haarschatten
  galten als „dunkle Umgebung“.
- **Wie behoben:** Tiefen wirkt voll im Dunklen und endet bei 0,35, Lichter
  beginnt erst bei 0,65. Zusätzlich zählt eine Stelle nur als dunkel, wenn auch
  eine weite Umgebung (Gauß, 3 % der Kante) dunkel ist – für Tiefen gilt der
  hellere, für Lichter der dunklere der beiden Werte. Am Foto: Flur 0,08 → 0,21,
  Türrahmen 0,15 → 0,31, Gesichter unverändert.
- **Nicht tun:** Den Bereich wieder bis in die Mitteltöne ziehen oder nur den
  Guided Filter als Umgebung nehmen. Wirkung an echten Fotos mit Personen
  prüfen, nicht nur an Verläufen.
- **Wo:** `ImageConverter.Core/Imaging/Adjustments.cs` (`ShadowsHighlights`,
  `Apply`).
- **Test:** `AdjustTests.Shadows_LeaveMidtonesLikeFaces`,
  `Shadows_LeaveSmallDarkSpotsInBrightAreas`, `Shadows_NoHaloAtHardEdges`.

## 10. Umlaute zerstört durch PowerShell 5.1 (Get-Content/Set-Content)

- **Entdeckt:** 0.4.27 (08.10.2026), beim Lesen von `Adjustments.cs`.
  **Behoben:** 0.4.28. **Eingeführt:** 0.4.26 (Commit `2aae62a`).
- **Was:** In Kommentaren stand „FlÃ¤che“ statt „Fläche“, „â€”“ statt „—“.
- **Warum:** Eine Ersetzung mit `(Get-Content -Raw) -replace … | Set-Content
  -Encoding utf8` unter Windows PowerShell 5.1: `Get-Content` liest UTF-8 ohne
  BOM als ANSI (Windows-1252), `Set-Content` schreibt das als UTF-8 (mit BOM)
  zurück – jedes Nicht-ASCII-Zeichen wird doppelt kodiert.
- **Wie behoben:** Rückwandlung: Text als UTF-8 lesen, als Windows-1252 in
  Bytes, diese als UTF-8 lesen; ohne BOM geschrieben. Nur diese Datei betroffen
  (`git grep "Ã¤"`).
- **Nicht tun:** Quelltext mit `Get-Content`/`Set-Content` unter PowerShell 5.1
  bearbeiten. Stattdessen Editor-Werkzeuge, `sed`/`perl` in Git Bash oder
  `[IO.File]::ReadAllText/WriteAllText` mit ausdrücklichem UTF-8 ohne BOM.
- **Prüfen:** `git grep -n "Ã\|â€" -- ":!docs"` muss leer sein (hier im Eintrag
  stehen die Zeichen absichtlich).

## 11. Tiefen-Kurve kippte: dunklere Töne wurden heller als hellere

- **Entdeckt:** 0.4.28 (Commit `b205056`, 08.10.2026), beim Umstieg auf den
  Local Laplacian Filter (Test `Shadows_LeaveMidtonesLikeFaces` wurde dunkler).
  **Behoben:** 0.4.29. **Eingeführt:** 0.4.26.
- **Was:** Die Tiefen-Kurve `x · 2^(Stufen · Regler · Gewicht(x))` war bei starken
  Werten nicht monoton: Bei +100 wurde 0,25 zu 0,34, aber 0,30 nur zu 0,33.
  Tonwerte konnten sich umdrehen (Streifen, flaue Stellen); der Local Laplacian
  Filter schnitt die negative Steigung ab und dunkelte Mitteltöne leicht ab.
- **Warum:** Das Gewicht fällt zur Reichweite hin schneller, als die Belichtung
  steigt – die Ableitung wird negativ.
- **Wie behoben:** Aufhellen über `x + Regler · 2,5 · x · (1 − x/0,4)²`; die
  Steigung ist mindestens `1 − 2,5/3 > 0`. Abdunkeln bleibt Belichtung (dort
  monoton). Lichter gespiegelt. Wirkung etwas sanfter: 40 → ~70 bei +80.
- **Nicht tun:** Tonkurven als „Gewicht × Gain“ bauen, ohne die Monotonie zu
  prüfen.
- **Wo:** `ImageConverter.Core/Imaging/Adjustments.cs` (`ShadowCurve`,
  `HighlightCurve`, `Raise`).
- **Test:** `AdjustTests.ShadowAndHighlightCurves_AreMonotonic` (±50, ±100).

## 12. Alle Regler ohne sichtbare Spur (Stil-Ressourcen gelten global)

- **Entdeckt:** 0.4.31 (08.10.2026), auf einem Bildschirmfoto: beim Regler
  „Qualität“ war nur der Knopf zu sehen. **Behoben:** 0.4.32.
  **Eingeführt:** 0.4.28 (Commit `b205056`).
- **Was:** Für den Farbton-Regler (Regenbogen dahinter) wurden die
  Spur-Farben `SliderTrackFill` … in `<Style Selector="Slider.hue">
  <Style.Resources>` durchsichtig gesetzt – dadurch waren die Spuren *aller*
  Regler der Anwendung unsichtbar.
- **Warum:** In Avalonia sind Ressourcen in `Style.Resources` nicht an den
  Selektor gebunden; sie landen in der Ressourcensuche des Stil-Besitzers
  (hier die Anwendung) und gelten für alle Steuerelemente.
- **Wie behoben:** Die Ressourcen direkt am Regler (`<Slider.Resources>`) –
  dort gelten sie nur für ihn.
- **Nicht tun:** Theme-Ressourcen per `Style.Resources` „für eine Klasse“
  überschreiben. Nach Stiländerungen ein Bildschirmfoto der ganzen Oberfläche
  ansehen, nicht nur der geänderten Stelle.
- **Wo:** `ImageConverter.Ui/Views/MainView.axaml` (Farbton-Regler),
  `ImageConverter.Ui/Styles/Controls.axaml`.

## 13. publish.ps1: halb geleerter published-Ordner, ZIP scheitert an gesperrter EXE

- **Entdeckt:** 0.4.33 (08.10.2026), beim Veröffentlichen unter Windows.
  **Behoben:** 0.4.34.
- **Was:** Zwei Fehlerbilder. (1) Der Bau lief, während ImageConverter aus
  `published\windows-x64` gestartet war: `Clear-ProgramFolder` löschte
  `licenses\` und brach dann an der geladenen `Magick.Native-Q16-x64.dll` ab –
  Ordner halb leer, ZIP weg. (2) Auch ohne laufendes Programm schlug
  `Compress-Archive` fehl: Die eben kopierte `ImageConverter.exe` war „von einem
  anderen Prozess verwendet“.
- **Warum:** (1) `publish.ps1` prüfte – anders als `publish.sh` – nicht, ob das
  Programm aus `published\` läuft; die Prüfung von außen vor dem Aufruf reicht
  nicht, weil das Programm während der Tests von Hand gestartet werden kann. (2) Ein anderer
  Prozess hält neue Programmdateien kurz fest, vermutlich der Virenscanner.
- **Wie behoben:** `Assert-NotRunning` vor dem Bau und noch einmal unmittelbar
  vor `Clear-ProgramFolder` (bricht mit Meldung ab, beendet nichts). Das Packen
  versucht es bis zu sechsmal im Abstand von 5 s.
- **Nicht tun:** Das laufende Programm beenden, um bauen zu können. Den
  Wiederholungsversuch als Erklärung für (1) nehmen – eine geladene DLL wird
  nicht nach 5 s frei.
- **Wo:** `publish.ps1`.
- **Nachweis:** Bau nach dem Fix: „ZIP: Datei noch gesperrt, neuer Versuch …
  (1/5)“, danach fertig; `licenses\` und ZIP wieder da, `KI-Modelle\` unberührt.

## 14. Dunst entfernen: Bild dunkel, Himmel türkis/violett, heller Streifen am Horizont

- **Entdeckt:** 0.4.34 (08.10.2026), beim Benutzen an zwei Panoramen mit
  Dunst (Landschaft mit Sonne im Bild, Gegenlicht am Abend). **Behoben:** 0.4.35.
- **Was:** Mit der ersten Fassung (0.4.30) wurde das Bild dunkler, der Himmel
  kippte ins Türkis bzw. bekam neben der Sonne einen violetten Stich; Zwischen-
  stände erzeugten einen hellen Streifen über dem Horizont.
- **Warum:**
  - Gerechnet wurde in gamma-kodierten Werten; das Streumodell gilt für
    lineares Licht.
  - Luftlicht = Mittel der hellsten 0,1 % des dunklen Kanals – bei Sonne im
    Bild kommt es aus deren Umgebung.
  - Der dunkle Kanal hält Himmel für Dunst (bekannte Schwäche des Dark
    Channel Prior). Erste Gegenmittel griffen nicht: Helligkeit relativ zum
    Luftlicht (blauer Himmel erreicht nur ein Drittel davon) und die einfache
    Helligkeitsschwankung (ein Himmel mit Verlauf schwankt auch; dichter Nebel
    drückt die Schwankung der Landschaft – Nebel galt als Himmel).
  - Kein Helligkeitsausgleich → Ergebnis dunkel. Ein Ausgleich über einen
    einfachen Weichzeichner trug Aufhellung vom Land in den Himmel (Streifen).
- **Wie behoben:** Lineares Licht; Luftlicht wie im Patent US 9 305 339 B2
  (hellste 1 %, davon die mittleren); Durchlässigkeit auf einer Fassung
  ≤ 1024 px, verfeinert mit farbigem Guided Filter, kantentreu auf volle Größe
  (Fast Guided Filter); Himmelsschutz über **Bandpass-Struktur** (Differenz
  zweier Glättungen – Verläufe heben sich auf; gemessen Himmel 0,002–0,005,
  Landschaft 0,04–0,38, dichter Testnebel 0,03); Toleranz nahe am Luftlicht;
  Helligkeitsausgleich wie im Patent („guided brightness scaling“) mit Guided
  Filter und nie heller als das Original. Ein einziger Durchlauf über das große
  Bild: 78-MP-Panorama in 2,5 s.
- **Nicht tun:** Schwellen für den Himmelsschutz ohne Messwerte an echten
  Fotos und am Testnebel ändern. Zwischenkarten (Durchlässigkeit, Schutz)
  ansehen statt Ergebnisse zu raten. Helligkeitsverhältnisse nicht mit
  einfachem Weichzeichner glätten.
- **Wo:** `ImageConverter.Core/Imaging/Dehaze.cs`.
- **Test:** `DehazeTests` (Kontrast und Farbe kommen zurück, Helligkeit bleibt;
  klares Bild bleibt; Luftlicht aus dem Himmel; Nebel hinzufügen).
  Sichtprüfung an zwei Panoramen bei Dunst +60 und +100.

## 15. Dunst über 100: Bänder, Sonnensaum – dann Regler wirkungslos

- **Entdeckt:** 0.4.35 (08.10.2026), Regler bis 300
  erweitert (bei Gegenlicht und leichtem Dunst wirkte 100 zu dezent).
  **Behoben:** 0.4.36.
- **Was:** Die Dunstmenge einfach zu vervielfachen ergab schwarze und rote
  Bänder am Horizont, einen violetten Saum um die Sonne, einen dunklen Bogen
  im Übergang Himmel/Land. Die ersten Gegenmittel machten den Regler über 100
  dann nahezu wirkungslos oder ließen ihn ab 150 stillstehen.
- **Warum:**
  - Über 100 rechnet das Modell über das Ziel hinaus, Kanäle fallen unter
    null bzw. über Weiß und werden abgeschnitten.
  - Die Sonne und ihr Lichthof sind kanalweise heller als das Luftlicht – eine
    Lichtquelle, kein Dunst.
  - Eine Untergrenze je Pixel („jeder Kanal behält 30 %“) hielt dunkle Stellen
    fest, die helleren daneben sanken weiter – der Kontrast nahm ab. Das
    Maximum der Untergrenze in der Umgebung liegt dagegen immer über der
    Wirkung bei 100 (der dunkle Kanal rechnet das dunkelste Pixel dort schon
    auf ~5 %) – dann wirkte der Regler nicht mehr. Eine harte Grenze ließ ihn
    ab etwa 150 stillstehen.
  - Eine Helligkeitsschwelle am hellsten Kanal schloss auch Dunst über
    kräftigen Farben aus.
- **Wie behoben:** Bis 100 unverändert; darüber eine zweite, verstärkte
  Durchlässigkeit (nur in der Landschaft, nicht im Himmel), die sich **weich**
  der **im Mittel der Umgebung** gesetzten 30-%-Grenze nähert und nie
  schwächer als 100 wirkt. Lichtquellen (kanalweise heller als das Luftlicht)
  und sehr Helles (nach Helligkeit, nicht hellstem Kanal) bleiben unberührt.
- **Nicht tun:** Begrenzungen je Pixel für eine Verstärkung, die je Umgebung
  geschätzt wird. Grenzen hart setzen, wenn ein Regler dagegen läuft.
- **Wo:** `ImageConverter.Core/Imaging/Dehaze.cs` (`LimitBoost`, `Tolerate`).
- **Test:** `DehazeTests.UpTo300_GetsStrongerSteadily_ButNothingCrushes`
  (Kontrast steigt in jedem Schritt, kein Sprung, < 3 % abgesoffen).
  Sichtprüfung an beiden Panoramen bei 100, 200, 300.

## 16. Dunst: ein Luftlicht für das ganze Bild – Gegenlicht-Panorama blieb fast unverändert

- **Entdeckt:** 0.4.36 (08.10.2026), Sichtprüfung: das Panorama wurde deutlich
  besser, die Turmlandschaft noch nicht. **Behoben:** 0.4.37.
- **Was:** Bei einem Panorama mit hoch stehender Sonne erkannte das Verfahren
  links kaum Dunst, und am Horizont unter der Sonne blieb der dichteste Dunst
  ganz stehen.
- **Warum:**
  - Die Farbe und Helligkeit des Dunstes hängen von der Richtung zur Sonne ab.
    Gemessen am Horizont (linear): links 0,33–0,51, unter der Sonne bis 0,97.
    Das eine Luftlicht kam aus der Gegend der Sonne (0,78–0,88) – abseits
    davon wurde der Dunst auf etwa die Hälfte unterschätzt.
  - Die Regel „heller als das Luftlicht = Lichtquelle“ (aus Eintrag 15, gegen
    den Sonnensaum) griff deshalb am ganzen Horizont unter der Sonne.
  - Die Regel „sehr hell ab 70 % Helligkeit“ schloss hellen Dunst ebenfalls aus.
- **Wie behoben:** Luftlicht je senkrechtem Streifen (8, zwischen den Mitten
  gemittelt); Streifen ohne Himmel (nur Bäume, dunkler Kanal 0,01) fallen weich
  auf den Gesamtwert zurück, jeder Kanal bleibt bei 30–125 % davon.
  Lichtquelle erst ab 5 % über dem Luftlicht dieser Richtung, „fast weiß“ erst
  ab 85 % Helligkeit. Erkannter Dunst am Horizont: 0,13 → 0,27 und 0,33 → 0,54.
- **Bleibt offen:** Dünner Dunst über sonniger Vegetation in mittlerer Ferne
  (0,02–0,05 erkannt) – der dunkle Kanal findet dort fast schwarze
  Baumschatten. Abhilfe bräuchte ein zweites Merkmal (Kontrast-/
  Sättigungsverlust), siehe Analyse vom 08.10.2026.
- **Nicht tun:** Lichtquellen am Verhältnis zu einem einzigen Luftlicht
  erkennen; absolute Helligkeitsschwellen, die hellen Dunst mit erfassen.
- **Wo:** `ImageConverter.Core/Imaging/Dehaze.cs` (`AirLightColumns`, `Tolerate`).
- **Test:** `DehazeTests.AirLight_FollowsTheDirection_AndIgnoresStripsWithoutSky`.
  Zwischenkarten und Zeilenmittel der Durchlässigkeit an beiden Panoramen.

## 17. Dunst: Grün wurde ocker und braun, Smog blieb fast unverändert

- **Entdeckt:** 0.4.37 (08.10.2026), Sichtprüfung: grüne Flächen wurden eher
  rötlich-braun, das Bild wirkte insgesamt unnatürlich; dazu zwei Testbilder (Berge
  mit Seen, Stadt im Smog). **Behoben:** 0.4.38.
- **Was:** Felder in mittlerer Ferne kippten ins Ocker/Braun (bei 300 deutlich);
  ein Bild mit dichtem Smog über einer Stadt änderte sich kaum.
- **Warum:**
  - Das Modell rechnet den dunkelsten Kanal gegen null – bei Vegetation ist das
    Blau. Gemessen an einem Feld (linear): Blau 0,12 → 0,07 (100) → 0,02 (300),
    Rot fast gleich: Olivgrün wird bunter und dunkler, also braun. Eine
    gedämpfte Farbe des Luftlichts half nicht (eher schlimmer).
  - Smog: Das Luftlicht kam vom überbelichteten Himmel (≈ 1,0), der Smog über
    der Stadt liegt bei 0,3–0,45 – an „Weiß“ gemessen wirkte er dünn (erkannt
    1–12 %). Dazu findet der dunkle Kanal zwischen Häusern und Bäumen immer
    Schwarzes; das Modell allein bleibt bei dünnem Dunst und Smog zahm.
- **Wie behoben:**
  - Ausgabe in Oklab: Helligkeit aus dem Modell, **Farbton aus dem Original**,
    Buntheit höchstens 1 + (1/t − 1) + 0,15 je Regler-Einheit (Dunst nimmt die
    Buntheit um t – so viel zurück ist berechtigt).
  - Luftlicht nur aus der Landschaft (Himmelskarte < 0,5), nicht aus dem Himmel.
  - Zusätzlich Klarheit (lokaler Kontrast, kantentreu über Guided
    Filter), feine Schärfe (3×3), sanfte S-Kurve, Dynamik (blasse Farben mehr);
    Klarheit und Schärfe nicht im Himmel (Rauschen in Wolken).
- **Nicht tun:** Die physikalische Rückrechnung direkt als Farbe ausgeben;
  Luftlicht aus dem hellsten Bereich des ganzen Bildes nehmen.
- **Wo:** `ImageConverter.Core/Imaging/Dehaze.cs` (`Apply`, `AirLightColumns`,
  `SkyMap`).
- **Test:** `DehazeTests.ThinHaze_KeepsTheHueOfVegetation`,
  `ClearImage_GetsOnlyModeratelyCrisper`. Sichtprüfung an vier Bildern bei 100,
  200, 300. Rechenzeit 78 MP: etwa 4 s (vorher 2,5 s); Vorschau ≈ 0,2 s.

## 18. Dunst: Messumgebung mit bekannter Wahrheit – Himmelsschutz hielt den Dunst fest

- **Entdeckt:** 0.4.38 (08.10.2026), Sichtprüfung: Ziel ist ein Bild, als wäre der
  Nebel nie da gewesen; die Wiesen hinten (Turmlandschaft) waren noch bräunlich. **Behoben:** 0.4.39.
- **Messumgebung** (`<testordner>\bench`,
  `Program.labor.cs.txt`, `labor.sh`): Aus dem klaren Vordergrund von
  Turmlandschaft und Berglandschaft wird künstlicher Dunst erzeugt (Dichte nach oben,
  Luftlicht links bläulich → rechts warm, wahlweise Himmelsstreifen). Gemessen:
  ΔE (Oklab ×100) gegen die Wahrheit, Farbtonfehler auf Grün, Buntheit und
  Helligkeit relativ zur Wahrheit, geschätzte gegen wahre Dichte je Höhe,
  Luftlicht. Dazu an der echten Turmlandschaft: Farbton/Buntheit der Wiese hinten
  gegen die Wiese vorn.
- **Befunde (Fehler oben, Turmlandschaft mit Himmel, Regler 100):** Start 36 →
  12,5 nach Horizontregel → 11,8 nach niedrigem Fenster → 13 mit halbem
  Helligkeitsausgleich. Wiese hinten: Farbton 93° → 95–96° (vorn 98°),
  Buntheit 0,051 → 0,063 (vorn 0,064).
  - Farbton aus dem **dunstigen** Pixel trug den Stich des Dunstes
    (Farbtonfehler blieb −25° bei jeder Stärke) → Farbton aus der
    ungeklemmten Rückrechnung, im Himmel aus dem Original.
  - **Himmelsschutz** griff für dichten Dunst über Land (genauso glatt und
    hell) → nur, was vom oberen Rand herabhängt, ist Himmel (Horizontsuche je
    Spalte, waagerecht 12 % ausgedehnt, Wolken überbrückt, wenn darunter ein
    langer, ähnlich heller Himmelsstreifen folgt).
  - **Quadratisches Fenster** des dunklen Kanals griff nach unten in Zeilen
    mit weniger Dunst (Dichte um 0,1 unterschätzt) → senkrecht nur ein Viertel.
  - Luftlicht ohne Himmel wird unterschätzt (Mittel der Kandidaten liegt im
    endlichen Dunst) → hellste 30 % der Kandidaten; bleibt eine Schwäche.
  - Helligkeitsausgleich: 85 % → 0 % halbiert den Fehler; 50 % als Mittelweg.
- **Fehlversuche (nicht wiederholen):** Himmel über Farbe/Helligkeit gegen das
  Luftlicht erkennen (Abendhimmel abseits der Sonne ist dunkler, ähnlich warm
  → türkis); absolute Helligkeit als Himmelsmerkmal (heller dichter Dunst);
  Grau-Regel für den Farbton (dichter Dunst ist grau); höhere Struktur-Schwelle
  für Wolken (dichter Dunst hat dieselbe Struktur 0,02–0,06); Fortsetzung unter
  Wolken ab 60 % Helligkeit ohne Mindestlänge (helle Felder im Dunst).
- **Wo:** `Dehaze.cs` (`SkyMap`, `ReachFromTop`, `AirLightOf`, `Apply`).
- **Test:** DehazeTests, Sichtprüfung an 4 Bildern (Sonne, Wolken, Smog, Äste).
  Rechenzeit 78 MP: 6–7 s (vorher 4 s).
- **Zurückgenommen in 0.4.40:** In der Sichtprüfung war 0.4.39 deutlich schlechter
  als 0.4.38: Die Ferne wurde ein dunkles graubraunes Band
  (Turmlandschaft), das Tal kippte ins Türkis (Panorama), das Bild wurde dunkler.
  Ursache: Das Laborziel (klarer Vordergrund als „Wahrheit“, Luftperspektive
  null) ist nicht das Sehziel. Ein Foto soll die Belichtung behalten und die
  Ferne weich lassen; der Farbton aus der Rückrechnung ist in dichtem Dunst
  Zufall (Luftlicht abgezogen → Blaugrün). `Dehaze.cs` und `DehazeTests.cs`
  wieder auf 0.4.38 (`2ded64c`); Messumgebung bleibt als Werkzeug, aber mit
  Sichtprüfung als Maß, nicht ΔE gegen die künstliche Wahrheit.
- **Lehre:** Jede Laborverbesserung erst am echten Bild gegen den letzten
  Stand ansehen (`cropstack`), dann erst übernehmen.

## 19. Dunst (Beta 0.4.41): Durchläufe statt Stärke, Luftlicht in Bereichen, Feineinstellung

- **Anlass (08.10.2026):** So denkt sich das Auge den Dunst weg — in
  Runden (Farbe erkennen, Kontrast, Sättigung, feine Schärfe, dann Kanten),
  jede Runde auf dem Ergebnis der vorigen; und wo er weg ist, nicht noch einmal.
  Außerdem: Ring um die Sonne, Farben kippen je Bereich in andere Richtungen.
- **Messungen (Labor, Turmlandschaft und Panorama, volle Auflösung):**
  - Ungebremste Schleife 3 × 40 schlug den Einmal-Filter 100 klar (Wiese
    hinten: Farbton 93° → 95°, Buntheit 0,060 → 0,065 = Wiese vorn), 3 × 70
    ≈ das Vergleichsrezept (Dunst 211). Ab 4 Runden kippte es: Himmel
    körnig, Vordergrund heller und bunter, Ferne magenta — Kontrast, Dynamik
    und Schärfe summierten sich je Runde, und die Schätzung fand im Himmel
    immer wieder „Dunst“.
  - Harte Bremse (Dunstkarte nur einmal schätzen, je Runde den Rest anwenden):
    kippt nicht, aber zu schwach — 3 Runden schwächer als ungebremst.
  - Luftlicht je Kachel (6 × 4, bilinear) beseitigt den Ring um die Sonne;
    senkrecht nur abweichen, wo die Kachel so dichten Dunst enthält wie ihre
    Spalte am Horizont (sonst halbe Farbrückgewinnung im Labor: Kacheln im
    Tal sehen Szenenfarbe, kein Luftlicht).
- **Umgesetzt:** Durchläufe 1–10 (Regler): jeder schätzt am Zwischenstand neu;
  Luftlicht und Himmel aus dem ersten; Himmel ab dem zweiten unverändert;
  Klarheit, Schärfe, Kurve, Dynamik einmal am Schluss. Dazu die bisher festen
  Werte als Regler (Vorgaben = alte Konstanten, Durchläufe 1 → Bild wie
  0.4.40), neu „Kanten“ (Unscharfmaskierung σ 2 nach allen Durchläufen). Die
  Feinregler erscheinen nur, wenn Dunst > 0; „Vorgaben“ setzt sie zurück.
  Versionszusatz: `<Version>0.4.41-beta</Version>` → Fenstertitel aus der
  InformationalVersion („0.4.41 beta“), AssemblyVersion bleibt 0.4.41.
- **Offen:** rosa Horizont (Farbton in dichtem Dunst); Standardwerte der
  Feineinstellung werden im Programm ermittelt; Luftlicht ohne Himmel
  (Haze-Lines) noch nicht gebaut.
- **Nicht tun:** Wahrnehmungsanteile je Durchlauf anwenden; Himmel in jedem
  Durchlauf neu schätzen; Luftlicht je Kachel ohne Rückfall auf die Spalte.
- **Wo:** `Dehaze.cs` (`Apply` mit `Pass`/`Settings`, `AirLightField`),
  `Adjustments.cs` (`DehazePasses` …, `PrepareKey`), `MainViewModel.Tools.cs`,
  `MainView.axaml` (Gruppe „DUNST · BETA“), `MainWindow.axaml.cs` (Titel).
- **Test:** `DehazeTests.Passes_RemoveMoreHaze_AndDetailsOnlyCountWithDehaze`.
  Vergleichsbilder: `<testordner>\vergleich`.
- **Nachtrag 0.4.42-beta (Ring um die Sonne):** Gemessen entlang einer Linie
  durch die Sonne: Die Himmelskarte war im Lichthof 0 (Strahlen = Struktur),
  der Hof galt als Landschaft mit roher Durchlässigkeit 0,2–0,6; die
  Pixelregeln der Toleranz verdoppelten dort die Buntheit (0,023 → 0,045) —
  der pinke Ring. Abhilfe: Lichtquelle mit Hof zählt als Himmel (ausgefressene
  Pixel, Gauß σ 5 % der Kante, ab 1 %); im Himmel gelten nur die Grenzen, nicht
  die Pixelregeln; im Himmel keine zusätzliche Buntheit und keine Dynamik.
  Feinregler immer sichtbar. Der Block rechnet bei jeder
  Reglerbewegung vom Original — nichts kumuliert.
- **Nachtrag 0.4.43-beta (Durchläufe wirkten nicht, Sonne ohne Strahlen):**
  Abnahme gegen die Laborschleife (Stapel `Abnahme*` im Vergleichsordner):
  App 3 × 40 war flacher als das Labor (Wiese hinten 93° / 0,058 statt 95° /
  0,072), 6 Durchläufe brachten fast nichts. Ursache (Ausschluss-Messung über
  fünf Schleifen-Varianten): Das Labor hat je Runde Kontrast +8, Dynamik +8 und
  Schärfe über die **Tools-Kette** angewendet, die App alles nur einmal am
  Schluss. Jetzt gilt bei Durchläufen > 1 jeder Feinregler „je Durchlauf“ über
  die Tools-Kurven (Vorgaben = Laborrezept), die Dunst-eigene Wahrnehmung nur im
  ersten. Messung danach: 3 × 40 → 94° / 0,063, 6 × 40 → 97° / 0,069.
  Sonne (Strahlen weich): Messung der Schwankung über den Winkel je Radius
  (= Strahlenstärke) für Original, App 1×, App 3× und Labor. Befund: 0.4.38
  lässt die Sonne bei 1× unverändert (±13,4 wie das Original) — der Hof ist
  dort glatter Himmel ohne Klarheit, Schärfe, Dynamik; die Regel „heller als
  das Luftlicht“ gibt t = 1. Die App hatte ±7,7 (1×) / ±6,3 (3×). Ursachen und
  Abhilfen: (1) Hof galt als Landschaft → Himmelskarte trägt den Lichthof als
  Wert über 1 (auf den Scheitel normiert, damit er bei jeder Bildgröße gleich
  weit reicht; Gate gegen einzelne heiße Pixel); dort t = 1, keine Klarheit,
  Schärfe, Dynamik, kein Helligkeitsausgleich. (2) Die S-Kurve staucht die
  Strahlen um 11 % (Schulter) → nicht im Lichthof. Danach 1× = Original
  (±13,6), 3× ±11,1 (Labor ±11,3). Fehlversuche: Klarheit/Dynamik/Schärfe in
  den Hof wie vermeintlich 0.4.38 (±8,6 — falsche Annahme), Helligkeits-
  ausgleich im Hof (±7,4), Kanten-Regler (wirkungslos an der Sonne).
  Konsumenten der Himmelskarte klemmen auf 0–1 (ProtectSky, Einfrieren).
- **Lehre (Abnahme):** Vergleiche gegen das Labor immer mit demselben Code-
  stand rechnen, den das Labor hatte (`bench-0438` im Worktree `wt-0438`), und
  Strukturen (Strahlen, Wiese) messen statt Ringmittel — Ringmittel glätten
  genau das weg, was das Auge sieht. Bei Durchläufen > 1 wirkt jeder
  Feinregler je Durchlauf (so gewollt); 6 Durchläufe mit den
  Vorgaben kippen (L 0,44, Buntheit 0,085) — das ist Reglersache, 3–4 sind gut.
- **Nachtrag (Hof-Grenze):** Ein Hof nach Radius (Gauß um die ausgefressene
  Scheibe, auf den Scheitel normiert) ergab im glatten Himmel eine sichtbar
  hellere Scheibe um die Sonne – innen unverändert, außen entdunstet. Jetzt
  folgt der Hof zusätzlich der Helligkeit (SmoothStep 0,45–0,75 linear), wie
  0.4.38 pixelweise schonte; die Grenze liegt damit im eigenen Verlauf des
  Himmels und ist unsichtbar. Messung danach: 1× = Original bis r 120, bei
  r 200 ±16,6 statt 19,5; 3× ±10,7 (Labor ±11,3).
- **Treppen im Himmel (0.4.43, 0.4.44-beta):** Ursache: Jeder Durchlauf und
  jeder Schritt darin (Dunst → Tools-Kontrast/Dynamik → Unscharfmaskierung)
  rundete auf 8 Bit, und der Kontrast spreizte die übrigen Stufen — bei 3
  Durchläufen fehlten im Himmel der Turmlandschaft 18 % der Tonwerte (Original
  0,4 %), sichtbar als Konturen. Eine „Beta 2“ mit der genauen Laborschleife
  auf dem 0.4.40-Filter hatte dieselben Treppen (5–7 %) und gefiel auch sonst
  nicht – verworfen. Abhilfe 0.4.44: die ganze Dunstkette in 32-Bit-Fließkomma
  (`Pixels`), einmal am Schluss mit TPDF-Dither gerundet; dazu Entstufen
  (`Deband`, Verfahren verbreiteter Video-Entstufungsfilter mit strengerem Kriterium: jede der vier
  Proben unter der Schwelle) an der Quelle und nach jedem Durchlauf, vor der
  Schärfe. Messung 100 × 3: 1,1 % ohne, 0,6 % mit Entstufen; Detail der Wiese
  unverändert (1,36).
- **Zu kräftig je Durchlauf (0.4.43):** Volle Stärke plus Kontrast +8 und
  Dynamik +8 je Durchlauf — bei Dunst 60 waren schon 2 Durchläufe zu viel, die
  Dynamik wirkte doppelt (im Filter und über die Tools). 0.4.44: je Durchlauf
  Dunst 0,3 × Regler, Kontrast +4, Dynamik +2 bei den Vorgaben, 3 Durchläufe
  als Vorgabe. 100 × 3 liegt zwischen 0.4.43 60 × 1 und 60 × 2 (Kontrast 62,1,
  Buntheit Wiese 0,059). Die Tests für den einzelnen Schritt (bis 300, klares
  Bild) laufen deshalb ausdrücklich mit einem Durchlauf.
- **Meilenstein 0.4.45 (Referenz für den Neubau):** Stand 0.4.44 beta,
  abgenommen (3–4 Durchläufe sehen sehr gut aus, das Abschwächen je Durchlauf hat
  viel gebracht). Exe gesichert unter
  `<testordner>\publish-0445\`. Folgende Versionen bis
  zum nächsten Meilenstein tragen wieder `-beta`. Leistung als Ausgangswert in
  KONZEPT.md §6 — Speicher ist der Engpass (28,7 MP, 3 Durchläufe: 8,3 GB Spitze).
- **Tooltips unter dem Mauszeiger (bis 0.4.46):** Avalonias Vorgabe ist
  `PlacementMode.Pointer` — der Tooltip lag auf Regler oder Knopf, man klickte
  ihn an statt des Elements. Seit 0.4.47 beta global `Top` mit 6 px Abstand
  (`App.Initialize`). `OverrideDefaultValue<Control>` wirft („Metadata is
  already set for Placement on Control“, Absturz beim Start!) — darum für
  `TemplatedControl`, `TextBlock`, `Border`, `Panel`, `Image` einzeln. Neue
  Tooltip-Träger anderer Art dort ergänzen.
- **Phase 1, 32-Bit-Kette (0.4.49 beta):** Magick erwartet beim Einlesen von
  `ushort`-Pixeln `StorageType.Quantum`, nicht `Short` („Storage type should be
  Quantum“). Im Speicher erzeugte Testbilder haben 16 Bit; `Depth = 8` setzt nur
  die Angabe, die Pixel bleiben dazwischen — echte 8-Bit-Testbilder über
  `ImageOps.FromBgra`. Die Abnahme muss messen, was gespeichert wird (über
  `Encode`), seit erst das Kodieren mit Dither rundet; sonst meldet das
  Lückenmaß „Treppen“ falsche Verschlechterungen. Dieses Maß ist mit Dither
  ohnehin unzuverlässig (Dither füllt Lücken) — geurteilt wird über die
  Stufenhöhe. Ergebnis gegen 0.4.45: mittleres ΔE ≤ 0,38, alle Messwerte ≈.
- **Phase 2, Speicher und Tempo (0.4.50 beta):** Gemessen (Panorama 28,7 MP, je
  Fall frischer Prozess ohne Aufwärmlauf — ein Aufwärmlauf ließ Puffer im Pool
  liegen und verfälschte die Spitze): Dunst 100 × 3 19,5 s / 6,4 GB → 13,9 s /
  3,7 GB; Kombi 25,1 / 7,7 → 18,4 / 5,2. Maßnahmen: `PixelPool` (Rückgabe nur
  eigener Zwischenstände, nie des Eingangs — Test `PooledBuffers_NeverTouchTheInput`;
  höchstens 2 freie je Größe: mit 1 stieg die Spitze, weil weggeworfene Puffer
  neu angelegt wurden), Local Laplacian ohne neue Vollbilder je Umgebungswert,
  Entstufen mit Richtungstabelle statt sin/cos je Pixel und in Kacheln,
  Dunst-Auslesen über `Cell` (Lage einmal je Pixel statt je Karte), 16 Bit von/zu
  Magick in Streifen, `PixelPool.Trim(release)` nach dem Export. Vorschau bricht
  zwischen zwei Schritten ab (`WorkPlan` mit CancellationToken) und zeigt den
  Schritt. Wirkungslos: Exponentialfunktion im Local Laplacian als Tabelle
  (Speicherzugriff bremst, nicht die Rechnung), Helligkeitsebene für die feine
  Schärfe. Offen: Local Laplacian (6 s bei 28 MP), Farbumrechnung je Pixel im
  Dunst (1,8 s je Durchlauf), Entstufen (1 s je Aufruf, Speicherlatenz).
- **Phase 3, Szenenkarte (0.4.51 beta):** Himmel und Lichthof als eigener
  Baustein `SceneMap` (Kodierung unverändert: 0 Land, 1 Himmel, über 1 Hof),
  einmal im ersten Durchlauf bestimmt und über `Dehaze.Pass.Scene` für alle
  weiteren Schritte zugänglich. Reine Umstrukturierung — alle 48 Abnahmebilder
  byte-gleich mit 0.4.50. Was die Karte zusätzlich schonen soll (Kontrast und
  Schärfe je Durchlauf im Himmel), ändert das Bild und gehört zu Phase 4.
- **Phase 4, Physik und Look getrennt (0.4.52 beta):** Der Dunstfilter rechnet je
  Durchlauf nur noch das Modell; der Look (`DehazeLook`: Klarheit, S-Kurve,
  Dynamik vor dem Entstufen, Schärfe/Kanten danach) folgt an einer Stelle, je
  Feinregler ein Mechanismus. Abgestimmt in fünf Messrunden auf die Referenz
  0.4.45. Lehren: (1) Schärfe nur in der Landschaft nahm den Sonnenstrahlen die
  Struktur (Strahlen 1,05 statt 1,18) — die Strahlen reichen in den Himmel; voll im
  Himmel betonte sie JPEG-Blöcke (Stufen 0,79 statt 0,59) → im Himmel ein Anteil
  (0,4). (2) Die alte Tools-Kurve drehte je Kanal um sRGB 0,5 (Oklab-L ≈ 0,6), die
  Sinus-Kurve um L 0,5 — mit nur der zweiten wurden Bilder gut eine Stufe heller;
  Drehpunkt jetzt 0,56. (3) Im Lichthof halbe Kurve, ganz ohne fehlte den Strahlen
  der Kontrast. (4) Klarheit auf dem entdunsteten Bild wirkt stärker — 0,2 statt
  0,3. Luftlicht: Kacheln schätzen jetzt aus überlappenden Fenstern (halbe Kachel
  in jede Richtung) — künstlicher Dunst oben näher an der Wahrheit (27,7 → 27,4).
  Die Abnahme wertete eine Farbtonänderung beim künstlichen Dunst als schlechter,
  auch wenn sie zur Wahrheit hin ging — korrigiert (nur |neu| − |alt| > 2°).
  Nachtrag: Mehr Dynamik im Himmel (0,35), um im Smog (Photo175) die fehlende Farbe
  auszugleichen, ließ blasse bläuliche Hügel ins Türkis kippen (Berglandschaft, Kombi
  Panorama: Farbton 149° statt 115°). Die Ursache der fehlenden Farbe war eine
  andere: Die alte Tools-Kurve je Kanal hob nebenbei die Buntheit, die Kurve auf der
  Helligkeit nicht → Kopplung Buntheit an die Kurve (0,3), Dynamik im Himmel wieder
  0,12. Verbleibende Ausnahme der Abnahme: Berglandschaft mit der Panorama-Kombi
  (Dunst 211, Schärfen 1,4) 139° statt 115° — beide Fassungen dort gleich
  überzeichnet, gemessen an wenigen grünen Pixeln; im Bild kein sichtbarer Unterschied.
- **Vergleichsbilder nie als gestapeltes PNG aus dem Stapel-Hilfswerkzeug**
  (`bench-stapel`, außerhalb des Repos): Beim Schreiben als PNG reduzierte es die
  Farben — der Himmel sah nach starken Treppen aus, in beiden Fassungen, obwohl
  die Einzelbilder glatt waren. Stapel als JPEG schreiben; bei Treppen im Vergleich
  immer zuerst das Einzelbild ansehen.
- **Meilenstein 0.5.0 (09.10.2026):** Neubau der Bildkette Phasen 0–4 (32 Bit,
  Pufferpool, Szenenkarte, Dunst in Physik und Look getrennt), als
  Meilenstein abgenommen. Im Bild bei den Vorgaben bewusst wie 0.4.45. Neue Referenz:
  Exe unter `<testordner>\publish-050\`, Abnahme-Referenz
  `abnahme/0.5.0`. Linux-Bau noch offen. Hinweis zum Hook: Er zählt bei „-beta“ nur
  die Zahl hoch und verliert den Zusatz — Version immer von Hand setzen.
- **Meilenstein 0.5.2 (09.10.2026):** Vorschau-Bedienung — Knopf für das
  Auswahlwerkzeug (Vorgabe an, blau; aus = Ziehen verschiebt), Strg + Ziehen
  verschiebt immer, Leertaste + Ziehen entfernt (Strg
  reicht). Bildkette unverändert gegenüber 0.5.0. Hinweis: `dotnet test` baut die
  Desktop-Exe nicht neu — für Bildschirmfotos erst die ganze Lösung bauen (sonst
  zeigte der Testlauf noch 0.4.51).
- **Meilenstein 0.5.4 (09.10.2026):** Verschieben im Zoom nur noch mit Strg + Ziehen
  (oder Ziehen bei ausgeschaltetem Auswahlrahmen) — mittlere Maustaste und Mausrad
  entfernt. Strg + Mausrad zoomt weiter. Bildkette unverändert.
- **Dunstfarbe (0.5.5 beta):** Bis 0.5.4 blieb der Farbton des Originals stehen — samt
  Farbstich des Dunstes (künstlicher Dunst: Wiesen 16° zu blau). Der volle Farbton des
  Modells machte Felder braun (dunkelster Kanal gegen null); jetzt wird nur der Anteil
  der Luftlicht-Farbe abgezogen: (1 − t) · Y(Luft) / Y(Pixel), höchstens 0,8, je
  Durchlauf mit der Dunstmenge, nur in der Landschaft. Neuer Feinregler „Dunstfarbe“,
  Vorgabe 50 %: Smog verliert seinen Gelbstich, im Abendlicht (Panorama) nimmt viel
  davon auch Wärme weg (92° → 107° bei 100 %, 97° bei 50 %). Ein Test mit überall
  gleich dichtem Dunst zeigte keine Wirkung — ohne dunstfreien Bezug schätzt der Filter
  die Dunstfarbe aus dem Bild selbst; Testbilder brauchen nach oben zunehmenden Dunst.
- **Regler „Dunstfarbe“ mit festem Verlauf (0.5.7 beta):** 0.5.6 zeigte die geschätzte
  Dunstfarbe des Bildes und ihre Gegenfarbe — der Verlauf blieb grau, bis eine Vorschau
  mit Dunst gerechnet war, und war für den Benutzer meist grau. Jetzt fest wie
  beim Regler „Farbe“: links orange-rötlich, Mitte grau, rechts bläulich. Bei bläulichem
  Dunst wirkt der Regler umgekehrt — bewusst in Kauf genommen, die Richtung ist so sofort
  verständlich. Dichten Dunst/Smog nicht weiter verfolgen (dort ist keine
  Information mehr herzustellen). Abnahme: neuer Fall „NutzerPanorama“ (Dunst 54 × 7,
  Schärfe fein 29 %, Kanten 13 %, Dunstfarbe 48 % — in der Sichtprüfung sehr gut).
- **Meilenstein 0.5.8 (09.10.2026):** Stand 0.5.7 beta als Meilenstein — Dunst mit
  Physik/Look getrennt, Regler Dunstfarbe (Vorgabe 50 %, fester Verlauf warm → kühl),
  Auswahlwerkzeug-Knopf, Verschieben mit Strg + Ziehen. Danach: KI live mischen
  (Stärke/Hautstruktur ohne neues Rechnen), Natürlichkeit für CodeFormer, weitere
  Gesichtsmodelle; DiffBIR/SUPIR als Versuch für später mit Grafikkarte.

## 20. KI: Stärke rechnete das Modell neu, Läufe häuften sich, Vorher/Nachher gesperrt

- **Entdeckt:** 0.5.8 (09.10.2026), bei der Prüfung, ob „Stärke“ nur eine Überblendung ist
  und ob „KI anwenden“ immer vom Original beginnt, und im Test mit offenem Ergebnis.
  **Behoben:** 0.5.9 beta.
- **Was:** (1) „Stärke“ war nur eine Mischung mit dem Bild davor, wurde aber vor dem
  Lauf festgelegt — jeder andere Wert hieß: Modell noch einmal rechnen (Sekunden bis
  Minuten). (2) Jeder Lauf wirkte auf das aktuelle Bild, also auf das Ergebnis der
  vorigen KI — zweimal CodeFormer machte Gesichter immer glatter. (3) Während ein
  Ergebnis offen war (noch nicht übernommen), blieb „Vorher / Nachher“ gesperrt: der
  Vergleich kannte nur Stände aus dem Verlauf.
- **Wie:** Das Modell rechnet einmal mit voller Wirkung (`AiFaces.Run` → `FaceRun`,
  `AiEnhancer.Run` → `EnhanceRun`, beide `IAiRun`); Stärke und neue Hautstruktur mischen
  danach live (`Preview` verkleinert, `Compose` in voller Größe beim Übernehmen).
  „KI berechnen“ zeigt das Ergebnis, „Übernehmen“ macht einen Schritt daraus,
  „Verwerfen“ lässt das Bild. Ist das aktuelle Bild das Ergebnis des letzten KI-Schritts,
  rechnet der nächste Lauf auf dem Bild davor (`_lastAi` in `AiViewModel`) — das neue
  Ergebnis ersetzt es, statt darauf aufzubauen. Die Natürlichkeit (CodeFormer `weight`)
  geht ins Modell: nach 0,6 s Ruhe am Regler neu rechnen, die Gesichtersuche bleibt.
  Vorher-Seite eines offenen Ergebnisses: `MainViewModel.OverrideBeforeBitmap`, gefüllt
  mit `Preview(0, 0)` (Stärke 0 = Bild vor der KI, gleiche Größe wie die Vorschau).
- **Hautstruktur:** tauscht die feine Struktur des Modells (Ergebnis minus über etwa
  ein Bildpixel geglättet) gegen die des Bildes davor; Augen, Mund und Form bleiben vom
  Modell. Vorgabe 30 %. Beide Hochpässe müssen über dieselbe Weite im *Bild* gehen
  (Ausschnitt: Sigma = Maßstab × 1 px), sonst nimmt der Regler mehr Modelldetail weg,
  als er Original zurückbringt — das Gesicht würde weicher statt körniger.
- **Nicht tun:** Die Stärke wieder ins Modell oder in den Lauf geben; einen Lauf auf
  einem KI-Ergebnis starten; beim Übernehmen das ganze Bild neu rechnen.
- **Nachweis:** `AiTests.FaceRun_Texture_BringsFineDetailBack_AndZeroMatchesRestore`,
  `AiTests.EnhanceRun_StrengthLive_MatchesEnhance`; UI-Test an Familienfoto (lokal):
  Stärke 0 = Original (Abweichung 0), Übernommen = Vorschau, zweiter Lauf + Übernehmen
  = erster (nichts häuft sich), Vorher/Nachher bei offenem und übernommenem Ergebnis.

## 21. KI und Einstellungen: Reihenfolge wählbar, Vorschau sprang beim Übernehmen

- **Entdeckt:** 0.5.9 beta (09.10.2026). Anforderung: der KI wahlweise das fertig
  eingestellte Bild geben (Gesichter zuletzt) oder erst die KI und danach die Einstellungen —
  nichts darf doppelt angewendet werden. **Behoben:** 0.5.10 beta.
- **Was:** (1) Ein offenes KI-Ergebnis wurde ohne Einstellungen gezeigt — Dunst, Helligkeit usw.
  fehlten, bis man übernahm. (2) Beim Übernehmen sprang die Vorschau sichtbar (Laub, ~10 Stufen
  im Mittel): das offene Ergebnis war mit Flächenmittel auf höchstens 2048 px verkleinert, die normale
  Vorschau mit dem gewählten Filter (Lanczos) auf die Zielgröße — bzw. ohne Look das Bild selbst.
- **Wie:** Reihenfolge im KI-Bereich. „Erst KI“: Vorschau = Ergebnis + aktueller Look
  (`MainViewModel.RenderLookPreview`), Regler bleiben. „Erst Einstellungen“: Look in voller Größe
  (`ImageExporter.RenderLook`, dieselbe Kette wie im Export, ohne Skalieren/Profil/Metadaten) ins
  Eingangsbild, beim Übernehmen `ApplyImageEditAsync(…, lookAfter: Neutral)` — Regler im *selben*
  Rückgängig-Schritt auf null (Snapshot hat den Look davor). Für einen neuen Lauf merkt sich
  `_lastAi`, welcher Look eingerechnet ist: Lauf vom Bild davor mit diesem Look; bei „erst KI“ danach
  kommt er beim Übernehmen in die Regler zurück. Vorschaugröße und Filter wie die normale Vorschau
  (`AiPreviewSize`, `MainViewModel.PreviewSize`; ohne Look und bei Zielgröße = Bildgröße volle Größe).
- **Nicht tun:** Den Look ins Bild rechnen und die Regler stehen lassen (doppelt); bei „für alle
  Bilder“ einzeln zurücksetzen (träfe alle Bilder — deshalb gesperrt); die KI-Vorschau anders
  verkleinern als die normale Vorschau.
- **Nachweis:** `LookTests` (RenderLook = Export-Kette pixelgleich; Neutral ohne Wirkung, Feinwerte
  bleiben; Schärferadius skaliert mit der Breite). UI-Test (Foto 2012, Dunst +184, Helligkeit +54,
  CodeFormer): Hintergrund vorher/offen 0,01, offen/übernommen 0,15 („erst KI“) bzw. 0,14
  („erst Einstellungen“), Regler danach 0 / nach Strg+Z wieder +54 / +184.

## 22. Neue Bilder übernahmen die Regler des vorigen Bildes

- **Entdeckt:** 0.5.11 beta (09.10.2026), beim Benutzen bemerkt: nach dem Hineinziehen eines neuen Bildes
  standen Dunst, Helligkeit usw. noch vom vorigen Bild. **Behoben:** 0.5.12 beta.
- **Was/Warum:** `OpenAsync` ersetzt Dateien und Verlauf, ließ aber die Reglerwerte stehen — das
  erste neue Bild bekam sie wie ein „für alle“-Stand.
- **Wie:** `MainViewModel.ResetImageSliders()` in `OpenAsync`: Licht, Dunst samt Feineinstellung,
  Farbe, Schärfe (Radius 1,0), Entrauschen, Ecken auf die Vorgaben, ohne Rückgängig-Schritt; Ereignis
  `FilesReplaced` → KI: Stärke 100 %, Hautstruktur 30 %, Natürlichkeit 60 %, offenes Ergebnis weg.
  Bleiben: Format, Qualität, Größe, DPI, Metadaten, Farbraum, Ordner, Name, KI-Modell, Reihenfolge
  (Vorlieben, keine Bearbeitung). Blättern zwischen den geöffneten Bildern ändert nichts.
- **Nachweis:** `NewImagesTests`.
- **Nachtrag 0.5.13 beta:** Neu geladene Bilder beginnen jetzt *ganz* wie
  nach dem Programmstart — auch Format, Qualität, Größe (Originalauflösung), DPI aus der Datei,
  Metadaten, Farbraum, Ordner, Name, „für alle“, Auswahlwerkzeug, KI-Modell und Reihenfolge.
  `MainViewModel.ResetToStart()` stellt den beim Start gemerkten Stand (`_startSettings`) wieder her;
  gespeichert wird zwischen Programmstarts ohnehin nur die Sprache. Blättern zwischen schon
  geöffneten Bildern ändert weiterhin nichts. UI-Test über den Dateidialog: Qualität 36 → 82,
  Dunst +184 → 0, Größe 1200 × 900 (Original).
- **Nachtrag 0.5.14 beta:** „Gleiche Einstellungen für alle Bilder“ wird beim Laden neuer Bilder
  *ausgeschaltet* (nicht wie beim Start eingeschaltet) — sonst überschreibt
  eine Änderung an einem Bild, wenn man den Haken übersieht, unbemerkt die anderen. Jedes neue Bild
  beginnt beim ersten Anzeigen mit dem Startstand (`_individualTemplate = _startSettings`, DPI aus
  der Datei) — vorher hätte es im Einzelmodus den Stand des zuletzt gezeigten Bildes übernommen.
  UI-Test mit zwei Bildern: Bild 1 Qualität 36 → Bild 2 zeigt 82, 2592 × 1944, 72 dpi → zurück
  bei Bild 1 wieder 36.

## 23. Nie angezeigte Bilder: DPI der Datei ging beim Export und Druck verloren

- **Entdeckt:** 0.5.14 beta (09.10.2026), bei der Durchsicht nach dem Umstellen auf „je Bild“.
  **Behoben:** 0.5.15 beta.
- **Was:** Mehrere Bilder exportieren oder drucken, ohne jedes einmal anzuzeigen: diese Bilder bekamen
  die DPI der Vorlage (72 bzw. die des gezeigten Bildes) statt der aus ihrer Datei — falsche DPI im
  Ergebnis und falsche Druckgröße.
- **Warum:** Die DPI liest `ImageLoader` aus der Datei, aber nur `ShowFileAsync` übernahm sie (über
  `EditHistory.Dpi`); `GetImageAsync` gab sie nicht weiter, `SettingsFor` kannte sie nicht.
- **Wie:** `GetImageAsync` liefert die DPI mit, `SettingsFor(path, w, h, fileDpi)`; dieselbe Regel wie
  beim Blättern in `WithFileDpi`: aus der Datei, wenn die Vorlage der Startstand ist oder ihre DPI noch
  die der Datei des Bildes davor — selbst eingestellte DPI bleiben.
- **Durchgesehen, ohne Befund:** Drehung (EXIF) und Farbprofil macht der Loader für beide Wege gleich;
  Größe wird übergeben; Dateigröße und Formatname dienen nur der Anzeige.
- **Nachweis:** `NewImagesTests.UnseenImage_GetsTheDpiOfItsFile`.
- **Meilenstein 0.5.16 (09.10.2026):** Stand 0.5.15 beta als Meilenstein — KI live mischen
  (Stärke, Hautstruktur, Natürlichkeit), Übernehmen/Verwerfen, kein Aufhäufen, Reihenfolge KI ↔
  Einstellungen, GFPGAN 1.3 und RestoreFormer++, neue Bilder beginnen wie nach dem Start und je Bild,
  DPI aus der Datei auch für nie angezeigte Bilder. Dunst-Filter unverändert seit 0.5.8.
- **Meilenstein 0.5.18 (09.10.2026):** Stand 0.5.17 beta (Stärke-Tooltip als Deckkraft) als Meilenstein
  vor den Detailreglern „Falten & Züge“ und „Körnung angleichen“.

## 24. KI-Detailregler: Falten & Züge, Körnung, Karte — drei Fallen beim Bau

- **Gebaut:** 0.5.19 beta (09.10.2026). Anlass: Gesichter kamen zu glatt. Ziel: Regler für
  Falten und für Menge und Größe des Korns, vorher aus dem Ausgangsbild einlesen, nachher vergleichen,
  übereinanderlegen zum Anschauen. Alles wirkt live (das Modell rechnet einmal).
- **Wie:** `FaceDetails` + `AiFaces.Run`/`PasteBack`. *Vor der KI:* Gesichtsbereiche mit BiSeNet
  (Hilfsmodell „Gesichtsbereiche“, 53 MB, MIT; ohne ersatzweise Kreise um Augen und Mund) und das
  Kornprofil des Fotos (wie AV1 Film Grain: Streuung je Helligkeit in den ruhigsten 16er-Blöcken,
  Korngröße über das Verhältnis zweier Hochpässe, abgeglichen an künstlichem Korn). *Nach der KI:*
  Falten = mittlere Detailstufe (1–4 Bildpixel) Original minus Modell, nur auf Haut/Nase/Ohren/Hals,
  mit Abstand zu Augen, Lippen und Gesichtsrand, und nur wo beide übereinanderpassen (örtliche
  Korrelation) — sonst doppelte Konturen. Korn: festes Muster je Bildpixel, Gauß in Korngröße,
  in der Vorschau aus der vollen Größe verkleinert. Karte: rot = Falten kommen zurück, blau = bleibt
  vom Modell (Augen, Brauen, Lippen, Zähne).
- **Falle 1 – `new AiBlend()` war Stärke 0:** Als `record struct` ruft `new AiBlend()` den leeren
  Konstruktor auf, die Vorgaben (Stärke 1) gelten nicht — der Zwischenstand während der Rechnung und
  ein Test zeigten das Original. Jetzt `sealed record` (Klasse).
- **Falle 2 – Korn auf erfundene Struktur:** „100 % = wie im Foto“ legte das volle Korn des Fotos
  auch auf Gesichter, in die CodeFormer schon selbst feine Struktur erfunden hatte (2012er Foto:
  Original 3,0 → KI 4,4 → mit Korn 4,7 Stufen, zu körnig). Jetzt misst `GrainGain` nach der KI das
  Korn des eingesetzten Gesichts (ruhigste 8er-Blöcke auf der Haut, wie beim Foto) und füllt nur auf,
  was fehlt (Streuungen quadratisch). 2016er Foto: KI 1,9 → mit Korn 3,7 (Foto 3,3, Original 3,5).
  Erst die Gesamtstreuung der Haut zu nehmen ging schief: Konturen von Nase und Wangen zählten mit,
  es kam gar kein Korn dazu.
- **Falle 3 – Kanten an den Bereichsgrenzen:** Die Detailstufe reicht über die Grenze der Haut
  hinaus; ohne Abstand kamen Lid-, Lippen- und Gesichtsrand-Kanten aus dem unscharfen Original mit.
  Abstand drei Viertel der Stufenbreite (`FoldsKeepAway`).
- **Nachweis:** `FaceDetailsTests` (Falten auf Haut ≥ 30 % näher am Original, am Auge unverändert;
  Kornmessung weiß und grob; Körnung füllt bis zum Foto auf; nichts, wenn das Gesicht schon körnig
  ist). Vergleichsbögen an Familienfotos (lokal, nicht im Repo).
- **Meilenstein 0.5.20 (09.10.2026):** Stand 0.5.19 beta — KI-Detailregler (Falten, Körnung, Korngröße,
  Karte) in der Sichtprüfung am Foto 172251 gut: GFPGAN Stärke 80, Hautstruktur 69, Falten 48,
  Körnung 31, Korngröße ×0,46, erst KI; Dunst 47 × 6, Klarheit 29, Kontrast 12, Dynamik 20, Schärfe fein 18,
  Kanten aus, Helligkeit 72, Entstufen 50, Dunstfarbe 50.

## 25. KI: Dunst nach der KI ohne Fortschritt, Vorher zeigte gefiltertes Bild, Regler versteckt

- **Entdeckt:** 0.5.20 (09.10.2026), beim Benutzen. **Behoben:** 0.5.21 beta.
- **Was:** (1) Bei „Erst KI, dann Einstellungen“ lief nach der KI der Dunst (mehrere Durchläufe) über
  das Ergebnis, ohne dass etwas angezeigt wurde — im Debug-Build ~2,5 s je Durchlauf auf 2048 px.
  (2) „Vorher / Nachher“ zeigte bei offenem Ergebnis links das Bild *mit* Einstellungen. (3) Regler
  erschienen je nach Modell oder verschwanden; Modell- und Nachher-Regler standen gemischt.
- **Wie:** `ImageExporter.PlanLook` / `Look.Plan` liefern die Schritte des Looks; die KI-Vorschau
  zeigt sie in Fortschrittsbalken und Label („Dunst entfernen – Durchlauf 2 von 6“), danach wieder
  die Fertig-Meldung. Eine neue Reglerbewegung bricht die veraltete Rechnung zwischen zwei Schritten
  ab. Bei „Erst Einstellungen“ zeigt das Ins-Bild-Rechnen dieselben Schritte. Vorher = Bild vor der
  KI ohne Einstellungen (`setup.Base`, verkleinert wie die Vorschau). Panel: oben, was ins Modell
  geht (Modell, Natürlichkeit, Größe, Reihenfolge), dann KI berechnen und Fortschritt, ein dezenter
  Strich, darunter, was danach live wirkt (Stärke, Hautstruktur, Falten, Körnung, Korngröße,
  Karte); alle immer sichtbar, nicht passende ausgegraut (Tooltip „Nur …“ auch ausgegraut).

## 26. Liste „Bearbeitungen“: je Bearbeitung eine Zeile, Auge blendet aus Nachher und Export aus

- **Gebaut:** 0.5.23 beta (09.10.2026). Ziel: Liste mit Augensymbol, was in „Nachher“
  einfließt; nicht jede Reglerbewegung, sondern je Bearbeitung in Rechen-Reihenfolge; beim Export nur
  das Angehakte; „Neu anwenden“ schreibt die Auswahl fest. Knopf unten rechts in der Vorschau.
- **Wie:** `MainViewModel.Edits.cs`. Einstellungen: `HiddenSteps` (Flags, Teil von `SettingsState`,
  also je Bild, mit Rückgängig, beim Export über `OptionsFor`/`EffectiveTarget(s)` beachtet) — die
  Regler behalten ihre Werte, `Mask` nimmt sie nur aus der Kette (Größe, Rauschen, Dunst, Licht, Farbe,
  Gleiche Farbe, Schärfe; Gruppen wie die Überschriften im Tools-Bereich). Bildschritte: jeder
  `Snapshot` kennt jetzt seinen Schritt (`ImageStep`: Art, Name, Kurzinfo, Wiederholen); Zuschnitt,
  Drehen, Spiegeln sind wiederholbar, die KI nicht. KI ausblenden = Bild vor dem ersten KI-Schritt plus
  die späteren Schritte noch einmal (`DocumentFor`, je Datei zwischengespeichert) — nur wenn die KI die
  Größe behielt und danach nur Wiederholbares kam. Zuschnitt/Drehen selbst nicht ausblendbar (die KI
  wurde darauf gerechnet). „Neu anwenden“: ausgeblendete Regler auf null, ausgeblendete KI aus dem
  Bild — ein Schritt; danach zählt die KI vor „Auswahl angewendet“ nicht mehr (`FirstLiveAi`).
- **Grenze:** YuNet findet keine seitlich liegenden Gesichter — erst KI, dann drehen.
- **Nachweis:** `EditListTests` (Export ohne Ausgeblendetes, Regler behalten Wert; Farbgruppen getrennt;
  Neu anwenden setzt genau das Ausgeblendete zurück; Auge ist ein Rückgängig-Schritt). UI-Test:
  KI aus → Gesicht ändert sich (3,7 Stufen), Hintergrund gleich (0); drehen danach → KI bleibt
  ausblendbar; Neu anwenden → „Auswahl angewendet – ohne KI“; Rückgängig → wieder ausgeblendet.

## 27. Drehen bei offenem KI-Ergebnis, Liste nur mit Funktionen, eine Fortschrittsanzeige

- **Entdeckt:** 0.5.23 beta (09.10.2026), beim Benutzen. **Behoben:** 0.5.24 beta.
- **Was:** (1) Nach der KI gedreht: Bild schmal, Gesichter an falscher Stelle — das *offene* Ergebnis
  lag als Vorschau-Ebene im alten Querformat über dem gedrehten Bild. (2) Nach Übernehmen und Drehen
  rechnete ein neuer KI-Lauf auf dem gedrehten KI-Ergebnis (KI auf KI). (3) Die Liste zeigte jede
  Drehung als Zeile; vorgesehen ist je Funktion eine Zeile zum Aus-/Einschalten,
  dazu Haut & Details getrennt von der KI. (4) Drei Fortschrittsanzeigen (Vorschau unten rechts, KI
  unten mitte, Balken im KI-Bereich).
- **Wie:** (1) `RunSetup.Current` = Bild beim Rechnen; ändert es sich (FullBitmap), wird das offene
  Ergebnis verworfen, „Übernehmen“ prüft genau dieses Bild. (2) `MainViewModel.CurrentWithoutAi`
  (Bild vor der KI, spätere Zuschnitte/Drehungen noch einmal) ist Ausgangsbild eines neuen Laufs.
  (3) Liste: KI, Haut & Details, Größe, Rauschen, Dunst, Licht, Farbe, Gleiche Farbe, Schärfe — kein
  Drehen/Zuschnitt. Beim Übernehmen wird die KI zusätzlich ohne Haut & Details gemischt und im
  Schritt behalten (`ImageStep.Plain`, freigegeben mit dem Schritt); Ausschalten nimmt diese Fassung
  plus spätere Schritte. „Neu anwenden“ nur ohne Haut & Details = neuer KI-Schritt ohne sie.
  (4) Eine Anzeige unten mitte (`ActivityText/-Progress/-Cancel`, sonst Vorschau-Schritt mit Anteil),
  mit Balken und — bei der KI — Abbrechen; im KI-Bereich nur noch Ergebnis-Meldungen. Export behält
  seinen eigenen Fortschritt.
- **Nachweis:** UI-Test: Spiegeln bei offenem Ergebnis → verworfen mit Hinweis; KI übernommen,
  gespiegelt → Liste KI / Haut & Details / Dunst; KI an: Gesicht 3,9 Stufen, Haut & Details an:
  1,9 Stufen, Hintergrund 0,01; zentrale Anzeige mit „KI · 50 % · noch ca. 15 s“ und Abbrechen, danach
  „Dunst entfernen – Durchlauf 5 von 6“.
- **Nachtrag 0.5.25 beta:** UI-Test aller Funktionsgruppen am Familienfoto (Größe 800 × 600,
  Rauschen 0,69, Helligkeit +42, Sättigung +66, Gleiche Farbe „Farbe“ +42, Schärfen 1,05): alle sechs
  erscheinen in der Liste mit Kurzinfo; jedes Auge aus ändert das Bild, wieder an → identisch (0).
  Die Liste hat höchstens neun Zeilen (je Funktion eine); bei kleinem Fenster scrollt sie
  (`ScrollViewer`, höchstens 330 px) statt oben abgeschnitten zu werden.

## 28. Rauschen getrennt nach Helligkeit und Farbe (statt ImageMagick-Wavelet)

- **Gebaut:** 0.5.26 beta (09.10.2026). Ziel: eigene Gruppe Rauschen mit Reglern für
  normales Rauschen und Farbrauschen, Details möglichst erhalten.
- **Wie:** `Core/Imaging/Denoiser.cs` im 32-Bit-Puffer, in Y / Cb = B − Y / Cr = R − Y. Farbrauschen:
  Guided Filter (He u. a. 2010) auf Cb und Cr, Führung = Helligkeit, zwei Stufen (3 und 10 px im
  Export; feine Stufe mit der Stärke, grobe mit Stärke²), Toleranz aus der gemessenen Farb-Streuung.
  Helligkeitsrauschen: Non-Local Means (5 × 5-Umgebung, Suchfenster 9 × 9), Filterbreite je Punkt aus
  dem Kornprofil der KI-Körnung (`FaceDetails.MeasureGrain` auf genau diesem Bild) — dunkle, verrauschte
  Stellen mehr, saubere fast nichts. Radien mit dem Vorschau-Maßstab wie beim Schärfen. Ersetzt
  `ImageOps.Denoise` (Wavelet) in Export, Vorschau und KI-Look. Regler 0…100 % in der neuen Gruppe
  RAUSCHEN oben in den Tools (vorher „Schärfen & Rauschen“ im Format-Bereich, jetzt nur „Schärfen“);
  Liste „Bearbeitungen“: Rauschen und Farbrauschen getrennt ausschaltbar.
- **Messung** (Foto 2012, 2592 × 1944, Release): Rauschen ~3,7 s, Farbrauschen ~0,6 s, Vorschau 2048 px
  beides ~2,4 s. Optisch: Korn auf Haut und Hintergrund weg, Wimpern, Augen, Mützenrand scharf; bei
  100 % Rauschen wirkt Haut glatter — um 50 % für Handyfotos.
- **Nachweis:** `DenoiserTests` (eben: Rauschen < halb, feine Streifen näher am Original; Farbe:
  Farbrauschen < 30 %, Helligkeit unverändert; 0 = unverändert). UI-Test: beide Zeilen in der Liste,
  Auge aus ändert das Bild, wieder an → identisch.
- **Offen:** Helligkeits-NLM beschleunigen (gleiche Differenzen für ±Verschiebung teilen).

## 29. Reihenfolge der Kette: Gleiche Farbe vor der Kurve, Entrauschen vor dem Vergrößern

- **Gebaut:** 0.5.27 beta (09.10.2026), Prüfung, ob alle Filter in der bestmöglichen
  Reihenfolge laufen (Beispiel: erst schärfen, dann entrauschen wäre falsch — das war schon richtig).
- **Was falsch war:**
  1. Gleiche Farbe (Ausgleichen, Farbe, Luminanz) lief in `Adjustments.Apply` nach der
     Helligkeit/Kontrast-Kurve. Ein Farbstich wird von der S-Kurve je Kanal verbogen; danach lässt er
     sich nicht mehr sauber neutralisieren. Jetzt: Tiefen/Lichter → Gleiche Farbe → Kurve →
     Dynamik/Sättigung → Färben (wie Weißabgleich vor der Tonkurve in RAW-Programmen).
  2. Beim Vergrößern wurde erst vergrößert, dann entrauscht — das Korn war dann breiter als die
     NLM-Umgebung. Jetzt `ImageExporter.NoiseFirst`: bei Rauschen > 0 und Zielgröße > Original zuerst
     entrauschen (Maßstab 1), dann vergrößern, danach der übrige Look. Beim Verkleinern bleibt es wie
     bisher (kleiner = schneller). Vorschau Stufe 2 und `Plan()` folgen derselben Regel.
  3. Tools-Tab und Liste „Bearbeitungen“ in der Reihenfolge der Kette: Rauschen → Dunst →
     Gleiche Farbe → Licht → Farbe (Schärfen bleibt im Format-Bereich, läuft zuletzt).
- **Nachweis:** `ChainOrderTests` (grauer Farbstich mit Kontrast 60 + Ausgleichen 100 bleibt neutral;
  Vergrößern = erst `RenderLook`, dann `Resize`). Abnahme 0.5.27-beta gegen 0.5.0: ToolsOhneDunst
  (Wärme + Kontrast) ΔE 0,04–0,05, sonst ≈. Die ✗ bei RauschenSchaerfen (Stufen) kommen vom neuen
  Entrauscher aus 0.5.26 (glättet flache Stellen stärker), die bei KombiPanorama (Ferne) aus den
  Dunst-Änderungen seit 0.5.0 — beide Fälle nutzen weder Gleiche Farbe noch Vergrößern.
- **Meilenstein 0.5.28 (09.10.2026):** Stand 0.5.27 beta — Rauschen und Farbrauschen (Non-Local Means,
  helligkeitsgeführter Farbfilter) und die neue Reihenfolge der Kette als gut abgenommen.
  Hinweis aus der Prüfung: Die Vorschau rechnet höchstens 2048 px; beim Hineinzoomen (120 %) wirkt schon
  ein kleiner Reglerwert wie Weichzeichnen, weil die Anzeige vom Original auf die Vorschau wechselt —
  nicht der Filter. Angeboten: sichtbaren Ausschnitt beim Zoomen in voller Auflösung rechnen.

## 30. Frei drehen: drei Fallen beim Bau (Rahmen schrumpfte, Winkel nach Rückgängig, Regler weg)

- **Entdeckt:** beim Bau von 0.5.29 beta (10.10.2026, auf 0.5.28 `fa9aa32`), im unsichtbaren Testfenster.
  **Behoben:** 0.5.29 beta, vor der Auslieferung.
- **Funktion:** Neues Symbol neben dem Auswahlrahmen, Regler unten (−180 … +180°, Zehntelgrad). Die
  Vorschau dreht live; der Rahmen ist bei jedem Winkel das größte Rechteck im Seitenverhältnis des Bildes,
  das ganz im gedrehten Bild liegt (`RotationGeometry.LargestInside`), danach verschieb- und verkleinerbar,
  stößt aber an die schrägen Kanten. „Drehen und zuschneiden“ (Enter, Doppelklick) = ein Schritt
  `ImageOps.RotateAndCrop`; Esc / „0°“ verwerfen. Kurz eingeblendetes Gitter beim Drehen.
- **Falle 1 – Rahmen wurde beim Verschieben schmaler:** Stieß der Rahmen an die schräge Kante, wurde bei
  jedem Mausschritt auf ganze Pixel *nach innen* gerundet (links aufrunden, rechts abrunden) – jedes Mal
  1 px weniger (617 → 597 px nach einem Zug). Behoben: Verschieben rundet nur die Position, und zwar zurück
  zur gültigen Lage (`CropView.MoveInRotated`); dazwischen liegt alles im konvexen gedrehten Bild.
  **Nicht tun:** beim Verschieben `RoundInside` benutzen.
- **Falle 2 – Winkel und Rahmen nach Rückgängig:** Der Winkel steht im `SettingsState` (Gruppe „Auswahl“),
  damit Strg+Z auf „Drehen und zuschneiden“ Bild, Winkel *und* Rahmen zurückholt. `ApplySettings` setzt den
  Winkel **vor** der Auswahl – umgekehrt setzt die Winkeländerung danach den automatischen Rahmen und
  überschreibt den wiederhergestellten. `ApplySourceSize` (neuer Bildstand) setzt Winkel 0 vor `CropSelection = null`.
- **Falle 3 – Regler nach Rückgängig unsichtbar:** Das Werkzeug wird beim Übernehmen geschlossen; nach Strg+Z
  stand die Drehung wieder an, aber ohne Regler. Behoben: Steht ein Winkel an, öffnet sich das Werkzeug
  (`OnRotationAngleChanged`).
- **Weitere Regeln:** Positiver Winkel = im Uhrzeigersinn, in Vorschau (Avalonia `Matrix.CreateRotation`) und
  ImageMagick gleich – Test `RotateAndCrop_PositiveIsClockwise`. Der Rahmen gilt im ungedrehten
  Koordinatensystem um die Bildmitte; `RotateAndCrop` rechnet ihn auf die nach dem Drehen größere Fläche
  um (Mitte bleibt Mitte). Automatischer Rahmen mit 1 px Abstand (Kantenpixel sind beim Drehen geglättet).
  Ohne Transparenz geladene Bilder kommen ohne Alphakanal zurück. Vorher/Nachher wird nur ungedreht gezeichnet.
- **Wo:** `Core/Imaging/RotationGeometry.cs`, `Core/Imaging/ImageOps.cs` (`RotateAndCrop`),
  `Ui/Controls/CropView.cs` (`RotationAngle`, `AutoFrame`, `KeepInRotated`, `MoveInRotated`, `RenderGrid`),
  `Ui/ViewModels/MainViewModel.Editing.cs` (`RotationTool`, `RotationAngle`, `CropToSelection`),
  `MainViewModel.History.cs` (`SettingsState.RotationAngle`), `Views/MainView.axaml`.
- **Test/Nachweis:** `RotationTests` (Rahmen passt genau und 1 % größer nicht mehr, schrumpft und wächst
  wieder, Ecken ohne leeren Hintergrund – mit Gegenprobe, Drehrichtung). Unsichtbares Testfenster mit
  Testbild 1200 × 800 (schiefer Horizont): −8° → Rahmen 998 × 664, übernommen → Bild 998 × 664, alle vier
  Ecken Bildfarbe; Strg+Z → Bild, −8°, Rahmen und Regler zurück; Rahmen per Testmaus verkleinert (617),
  verschoben (bleibt 617, stößt an), links aufgezogen bis zur Kante – immer ganz im gedrehten Bild.

## 31. Entzerren: Viereck mit freien Ecken – Bauweise und Fallen

- **Neu in:** 0.5.31 beta (10.10.2026). Kein gemeldeter Fehler; Entscheidungen und Fallen beim Bau.
- **Funktion:** Symbol neben „Frei drehen“. Der Rahmen hat vier frei verschiebbare Ecken (Griffe auch an den
  Kantenmitten, Innenfläche verschiebt das Ganze), außen abgedunkelt – man sieht gleich, wo die Ränder des
  Ergebnisses liegen (bewusst statt eines zweiten Schritts mit automatischem Rahmen). Man legt die
  Ecken auf etwas, das rechteckig ist (Blatt, Bild an der Wand, Fenster); „Entzerren und zuschneiden“
  (Enter, Doppelklick) macht genau den Inhalt des Vierecks zum geraden Rechteck – ein Schritt, Strg+Z.
  Lupe beim Ziehen einer Ecke, Pfeiltasten verschieben die zuletzt gezogene Ecke, Esc bricht ab.
- **Rechnen:** `ImageOps.Straighten` = ImageMagick `Distort Perspective` mit den vier Paaren Ecke → Rechteckecke
  und `Viewport` genau in Zielgröße (keine große Zwischenfläche). Zielgröße = Mittel der gegenüberliegenden
  Kanten (`PerspectiveGeometry.TargetSize`) – das wahre Seitenverhältnis lässt sich aus vier Punkten allein nicht
  bestimmen. Das Drittel-Gitter im Viereck ist perspektivisch richtig (`PointAt`, Homographie Einheitsquadrat →
  Viereck), nicht linear gemittelt.
- **Falle – gespiegeltes Ergebnis:** Ein Viereck, dessen Ecken andersherum umlaufen (z. B. links und rechts
  vertauscht, aber nicht überkreuzt), ist konvex – ImageMagick hätte daraus ein *gespiegeltes* Bild gemacht.
  `PerspectiveGeometry.IsValid` verlangt deshalb den Uhrzeigersinn (Bildschirm, y nach unten: Kreuzprodukt
  aller Ecken positiv); sonst rote Rahmenlinie und Hinweis in der Leiste, Übernehmen gesperrt.
- **Falle – Test ohne Alphakanal:** `Drawables.Draw` legt am Testbild einen Alphakanal an; „ohne Transparenz
  geladen → ohne Alphakanal zurück“ lässt sich nur mit `Alpha(Off)` am Testbild prüfen.
- **Vorschau perspektivisch zeichnen geht:** Avalonia/Skia zeichnet Bitmaps mit perspektivischer Matrix
  (`new Matrix(m11, m12, m13, …, m33)` mit M13/M23 ≠ 0) – im unsichtbaren Test geprüft. Für die Viereck-Bedienung
  nicht nötig, aber die Möglichkeit für eine spätere Live-Vorschau des Ergebnisses.
- **Werkzeuge schließen sich gegenseitig aus:** Drehen an → Entzerren aus und umgekehrt; ein neuer Bildstand
  (`ApplySourceSize`) schließt Entzerren, die Ecken gehören zum Bild davor.
- **Wo:** `Core/Imaging/PerspectiveGeometry.cs`, `Core/Imaging/ImageOps.cs` (`Straighten`),
  `Ui/Controls/CropView.cs` (`Quad`, `HitQuad`, `ShiftQuad`, `RenderQuad`, `DrawLoupe`, `OnQuadKey`),
  `Ui/ViewModels/MainViewModel.Editing.cs` (`PerspectiveTool`, `PerspectiveQuad`, `CropToSelection`),
  `Views/MainView.axaml`.
- **Test/Nachweis:** `PerspectiveTests` (Viereck-Prüfung inkl. gespiegelt/überkreuzt/eingedellt, Zielgröße,
  Homographie, schräges Blatt füllt das Ergebnis und die Markierung liegt oben links, Gegenprobe mit zu großem
  Viereck). Unsichtbares Testfenster: Blatt auf Holztisch 1200 × 800, Ecke unten links per Testmaus auf die
  Blattecke gezogen (Lupe sichtbar) → Ergebnis 528 × 427, Linien waagerecht, alle Ecken Papierfarbe; Strg+Z →
  Original.

## 32. Standardformate (A4 …) und zwei Fallen an kleinen Knöpfen

- **Neu in:** 0.5.32 beta (10.10.2026). **Fehler:** Winkel-Symbol ragte über den runden Knopf (beim Benutzen
  gesehen, eingeführt 0.5.29 beta `cdcc02f`), behoben 0.5.32 beta.
- **Funktion:** Knopf mit Blatt-Symbol über der Kette (Größe → Einheit). Menü mit DIN-Formaten, Fotoabzügen und
  US-Formaten. Auswahl: Einheit mm, Hoch-/Querformat wie das Bild, bei geschlossener Kette ganz hinein
  (eine Kante füllt das Format, `PaperFormats.Fit`), sonst genau das Format. Ziel: gleich passend
  drucken, z. B. 65 × 110 mm → A4 = 175,2 × 297 mm. Die DPI bleibt; bei „Nur Metadaten ändern“ ändert sich die
  DPI statt der Pixel. Muss das Bild dafür größer werden, wird „Nicht vergrößern“ ausgeschaltet – sonst käme
  ein kleines Bild nie auf das Format. Ein Klick = ein Rückgängig-Schritt (Turns im Verlauf).
- **Hinweis Druck:** Der Druckdialog lässt standardmäßig 5 mm Rand; ein Bild, das A4 ganz ausfüllt, wird dort
  um diese Millimeter verkleinert (sonst würde es angeschnitten). Randlos: Rand im Druckdialog auf 0.
- **Falle 1 – Symbol zu groß:** Der Winkel war als Pfad mit Bogenbefehl `A` gezeichnet; trotz `Width/Height = 18`
  und `Stretch = Uniform` ragte er über den 38-px-Knopf. Neu mit Kurve `Q` und kompakt um die Mitte (4…20).
  **Nicht tun:** in den runden Knöpfen Pfade mit `A` (Bogen) – nach Symboländerungen den Knopf vergrößert
  ansehen.
- **Falle 2 – „genauso groß wie die Kette“:** Die Kette ist im Einstellungsbereich kleiner als im Grundstil
  (`.settings ToggleButton.chain`: 34 × 26 statt 42 × 36). Der Format-Knopf braucht dieselbe Regel
  (`.settings Button.paper`), sonst steht ein größerer Knopf über der Kette. Maße im Testfenster ausgelesen
  (`Bounds`), nicht geschätzt.
- **Wo:** `Core/Imaging/PaperFormats.cs`, `Ui/ViewModels/MainViewModel.Size.cs` (`ApplyPaperFormat`),
  `Views/MainView.axaml` (Größe → Einheit), `Styles/Controls.axaml` (`Button.paper`).
- **Test/Nachweis:** `PaperFormatTests` (quer/hoch/quadratisch, schlank/breit, Kette offen, Liste eindeutig).
  Unsichtbares Testfenster: Bild 184 × 312 px bei 72 DPI (64,9 × 110,1 mm) → A4: 175,2 × 297 mm,
  496 × 842 px, „Nicht vergrößern“ aus; Knöpfe Kette und Format beide 34 × 26.
- **Nachtrag 0.5.33:** Standardformate um A2, A1 und A0 erweitert (Menü jetzt A0 … A7, DIN lang, Fotoabzüge,
  US); Test `Din_GoesFromA0ToA7`.
- **Meilenstein 0.5.33 (10.10.2026):** Stand 0.5.32 beta plus A0–A2 – Frei drehen mit automatischem Rahmen,
  Entzerren mit frei verschiebbaren Ecken und Standardformate als gut abgenommen. Tag `v0.5.33`,
  Sicherung `../ImageConverter-0.5.33-Sicherung.zip`.

## 33. Weißabgleich mit drei Pipetten (Neutral, Schwarz, Weiß)

- **Neu in:** 0.5.34 beta (10.10.2026). Kein gemeldeter Fehler; Bauweise und eine Falle beim Testen.
- **Funktion:** Gruppe „Weißabgleich“ in der Rubrik Standard unter Schärfen. Drei Pipetten, jede allein oder
  zusammen; jeder weitere Klick mit derselben Pipette wird gemittelt (Mittel in linearem Licht, nach Anzahl
  gewichtet – `WbSample.Add`), die Pipette bleibt dafür an (Esc beendet). Strg+Z nimmt den letzten Klick zurück,
  × löscht eine Pipette, „Zurücksetzen“ alle. Messstellen als kleine Markierung (N, S, W), beim Zielen die Lupe
  vom Entzerren mit eingezeichnetem Messfeld. Hinweistext je Pipette, was man anklicken soll.
- **Rechnen (`WhiteBalance`):** in linearem Licht, je Kanal. Schwarz/Weiß setzen die Tonwert-Enden (die Stelle wird
  ganz schwarz bzw. weiß, Stich in Schatten/Lichtern weg). Neutral macht die Stelle farblos bei gleicher
  Helligkeit (Rec. 709): mit Weißpunkt über den Exponenten je Kanal (Weiß bleibt weiß, wie die Grau-Pipette in
  „Tonwerte“), ohne Weißpunkt über eine Verstärkung je Kanal (physikalisch: anderes Licht). Gemessen wird ein
  Feld von ±max(4, kurze Seite/300) Pixeln; ausgefressene Pixel (≥ 0,985) zählen bei Neutral und Weiß nicht –
  ist alles ausgefressen, Hinweis statt Messung.
- **Stelle in der Kette:** ganz am Anfang von `Adjust.Prepare` (vor Dunst, Licht, Farbe) – er wirkt auf dasselbe
  Bild, an dem die Pipetten messen (`CurrentImage`), und alles Weitere arbeitet mit richtigen Farben. Weil die
  Vorschau `Prepare` zwischenspeichert, stehen die Messungen im `PrepareKey`.
- **Überall mitgeführt:** `Adjustments` (WbNeutral/WbBlack/WbWhite), `SettingsState` (Rückgängig, für alle/einzeln –
  die Messwerte gelten auch für andere Bilder, gleiches Licht), Ausblenden (`EditSteps.WhiteBalance`, Zeile
  „Weißabgleich“ in der Liste vor Dunst), Look (KI rechnet ihn ein → danach neutral). Markierungen gehören zum
  Bild: neuer Bildstand (`ApplySourceSize`) räumt sie ab, die Messwerte bleiben. Pipette an → Drehen und Entzerren
  aus (gemessen wird am ungedrehten Bild).
- **Falle beim Testen:** Ein Testbild mit verschieden starken Stichen auf Grau, Schwarz und Weiß ist kein Foto –
  dann kann Neutral allein das Weiß nicht neutral machen und der Test „scheitert“ an falschen Daten. Testbilder
  deshalb als neutrale Flächen unter *einer* Lichtfarbe erzeugen (gleicher Faktor je Kanal in linearem Licht).
- **Wo:** `Core/Imaging/WhiteBalance.cs`, `Core/Imaging/Adjustments.cs` (Felder, `PrepareKey`, `Prepare`),
  `Ui/ViewModels/MainViewModel.WhiteBalance.cs`, `MainViewModel.History.cs`, `.Tools.cs`, `.PerImage.cs`, `.Edits.cs`,
  `.Look.cs`, `.Size.cs`; `Ui/Controls/CropView.cs` (`PickActive`, `PickCommand`, `PickMarkers`, `DrawLoupe`),
  `Ui/Controls/PickMarker.cs`; `Views/MainView.axaml`.
- **Test/Nachweis:** `WhiteBalanceTests` (Neutral allein: Grau, Weiß und Schwarz farblos, Helligkeit bleibt;
  Schwarz+Weiß; alle drei; nur Weiß; Ausgefressenes; Mitteln nach Anzahl; durch die ganze Kette). Unsichtbares
  Testfenster mit Testmaus: Zimmer unter warmem Licht, Neutral 2×, Schwarz, Weiß → Wand 161/161/160, Weiß 255,
  Schwarz 0; Liste „Neutral 2× · Schwarz · Weiß“; Strg+Z Klick für Klick samt Markierungen; × schaltet ab.
- **Nachtrag 0.5.35:** Hinweis und Tooltip zu „Neutral“ verständlicher (unklar war, welches Grau gemeint ist):
  Es kommt nicht auf hell oder dunkel an, sondern darauf, dass die Stelle in Wirklichkeit farblos ist; genannt
  sind gute (Asphalt, Beton, graue Wolke, weißes Papier im Schatten) und ungeeignete Stellen (grelles Weiß, fast
  Schwarzes, Beige, Holz).
- **Meilenstein 0.5.35 (10.10.2026):** Stand 0.5.34 beta plus Hinweistext – Weißabgleich mit drei Pipetten als
  passend abgenommen. Tag `v0.5.35`, Sicherung `../ImageConverter-0.5.35-Sicherung.zip`.

## 34. Luminanz mit Schwellwert (Gleiche Farbe)

- **Neu in:** 0.5.36 beta (10.10.2026, Commit „Luminanz mit Schwellwert“). Kein gemeldeter Fehler; Bauweise
  und eine Falle beim Testen.
- **Ziel:** Beim Aufhellen mit Luminanz dunkle Bereiche (Vordergrund) heller machen, ohne dass helle Bereiche
  (Himmel) weiter aufhellen – Regler „Schwellwert“ unter Luminanz.
- **Rechnen:** `Adjust.Limited`: unterhalb der Grenze dieselbe weiche Schulter wie ohne Grenze, nur auf die Grenze
  statt auf Weiß gestaucht (`limit · Shoulder(L · k / limit)`), darüber unverändert; das Maximum mit dem
  Ausgangswert hält die Kurve stetig und steigend (keine Umkehr der Tonwerte). 100 % = keine Grenze = genau die
  alte Rechnung. Wirkt nur beim Aufhellen (Regler sonst gesperrt, `Normalized` setzt ihn auf 100).
- **Grenze der Lösung:** Rein je Pixel – Töne knapp unter der Grenze rücken zusammen (wirkt dort flacher), und ein
  helles Detail im dunklen Vordergrund wird wie der Himmel behandelt. Im Praxistest ließ es sich so nicht auf die Bäume
  allein begrenzen → bereichsbezogene Lösung geplant (nach dem Entfernen, eigene Beta).
- **Falle beim Testen:** `Adjust.Apply(byte[] …)` rundet mit Dither (±1 Stufe Rauschen) – ein Test auf „steigend“
  über die 8-Bit-Ausgabe meldete scheinbare Umkehrungen. Monotonie auf den Float-Werten prüfen.
- **Wo:** `Core/Imaging/Adjustments.cs` (`MatchLimit`, `Limited`, `Normalized`), `Ui/ViewModels/MainViewModel.Tools.cs`,
  `.History.cs`, `.Edits.cs`, `.Look.cs`, `.PerImage.cs`; `Views/MainView.axaml` (Gleiche Farbe).
- **Test/Nachweis:** `AdjustTests.MatchLimit_BrightensOnlyBelowThreshold_AndStaysMonotonic`; Probe an einem
  Panorama mit dunklem Vordergrund (Luminanz 180 %, Grenze 40–50 %: Himmel bleibt, Vordergrund heller).

## 35. Entfernen (Wasserzeichen, Schrift, Störendes) mit LaMa und MI-GAN

- **Neu in:** 0.5.37 beta (10.10.2026). Kein gemeldeter Fehler; Bauweise und vier Fallen beim Bau.
- **Funktion:** Eigene Rubrik „Entfernen“ unter „KI“. Mit dem Pinsel (Größe in Bildschirmpixeln, bleibt beim Zoomen
  gleich) über das Störende malen, „Entfernen“ – ein Füllmodell malt die Stellen passend zur Umgebung neu. Jedes
  Entfernen ist ein Rückgängig-Schritt (`ImageStepKind.Retouch`, Zeile „Entfernt“ in der Liste, nicht
  ausschaltbar). Die Markierung bleibt danach stehen (ausgeblendet): Ein neuer Versuch mit anderem Modell oder
  ergänzter Markierung rechnet vom Bild vor dem letzten Entfernen und ersetzt die Zeile;
  Strg+Z führt zum vorigen Ergebnis. „Neue Markierung“ beginnt beim aktuellen Bild. Modelle: LaMa (Apache-2.0,
  208 MB, gründlich) und MI-GAN (MIT, 28 MB, schnell), Download in den Einstellungen, dort jetzt in Gruppen
  (Bilder verbessern, Gesichter, Gesichtserkennung, Entfernen).
- **Rechnen (`Inpainter`):** Striche → Maske, um `Grow` (≥ 3 px) vergrößert. Stücke: je Strich ein Rahmen, nahe
  zusammengefasst, lange schmale geteilt (höchstens doppelt so lang wie breit). Je Stück ein Ausschnitt etwa
  doppelt so groß, auf 512 × 512 skaliert, gefüllt, zurückskaliert und mit weichem Rand eingesetzt; außerhalb der
  Markierung bleibt jeder Pixel exakt (volle Tiefe, Alpha, Profile). LaMa braucht die Lücke im Eingang
  geschwärzt (sonst malt es das Alte durchscheinend nach); MI-GAN-Pipeline: Bytes, Maske 255 = bleibt.
- **Falle 1 – Kopie wird schwarz:** In eine frische Kopie (`Clone`) geschriebene Pixel (Pixel-API, sicher wie
  unsafe) machten in Magick.NET 14.17.2 alles außerhalb des geschriebenen Bereichs schwarz – die Kopie teilt ihre
  Pixel noch mit dem Original. Abhilfe: nach dem Kopieren `Evaluate(Add, 0)` (jeder Pixel einmal durchgerechnet),
  danach schreiben. **Nicht tun:** direkt in eine frische Kopie Pixel schreiben. Gegenprobe: ohne `Evaluate`
  schlägt `FillsMarkedArea_AndLeavesEverythingElseUntouched` fehl (Pixel 1,0 → schwarz).
- **Falle 2 – Composite ändert Unberührtes:** `Composite(…, Copy/SrcAtop)` veränderte auch Pixel mit Deckkraft 0
  um ±2 Stufen. Deshalb über die Pixel-API mischen.
- **Falle 3 – Nähte und Reste an Stückgrenzen:** Füllte ein Stück auch die Markierung direkt am Rand seines
  Ausschnitts, fehlte dort die Umgebung (Naht); schmale ungefüllte Streifen malte MI-GAN ins Innere weiter.
  Jetzt übernimmt jedes Stück nur den inneren Teil (¼ der kurzen Seite Abstand, außer am Bildrand); den Rand füllt
  das Nachbarstück.
- **Falle 4 – heller Saum:** Lanczos verschmiert beim Verkleinern das Zeichen bis zu drei Modellpixel über den
  Maskenrand; dieser Saum lag ungelöscht neben der Lücke, LaMa setzte ihn als Band fort (Rest eines Balkens im
  Ergebnis). Abhilfe: Modellmaske um die Filterreichweite vergrößern (`Dilate`, 3 Modellpixel, beim Vergrößern
  entsprechend mehr). Gefunden über gespeicherte Ein-/Ausgaben je Stück.
- **Wo:** `Core/Ai/Inpainter.cs`, `Core/Ai/OnnxModels.cs` (`OnnxInpaintModel`, `RunBytes`), `Core/Ai/AiModels.cs`
  (`Lama`, `Migan`, `AiModelKind.Inpaint`); `Ui/Ai/RetouchViewModel.cs`, `RetouchPanel.axaml`, `AiModelsView.axaml`
  (Gruppen), `AiViewModel.cs` (`ModelGroups`, geteilte Sitzungen); `Ui/Controls/CropView.cs` (Pinsel);
  `MainViewModel.Editing.cs` (`ApplyRetouchAsync`), `.Edits.cs` (Zeile „Entfernt“); `Views/MainView.axaml`.
- **Test/Nachweis:** `InpaintTests` (Unberührtes exakt gleich, 16 Bit; jeder markierte Pixel gefüllt auch über
  Stückgrenzen; Stücke zusammenfassen/teilen; Ausschnitt im Bild; dünne Linien in der Maske; Alpha bleibt).
  Unsichtbares Testfenster ohne Netz mit Testmaus: zwei „Wasserzeichen“ übermalt, LaMa (≈ 15 s, 7 Stücke) entfernt
  beide sauber, MI-GAN (≈ 3 s) vom Bild davor, Liste ersetzt die Zeile, Strg+Z → LaMa-Ergebnis, Strg+Z → Original.

## 36. Luminanz: Schwellwert nach Bereichen und „Ferne schonen“

- **Neu in:** 0.5.38 beta (10.10.2026). Folgt auf #34: Praxistest mit 0.5.36 – mit 200 % und ohne
  Schwellwert sind die Bäume gut zu sehen, aber hinten im Bild ist alles überstrahlt; der Schwellwert ließ sich
  nicht so einstellen, dass nur die Bäume heller werden.
- **Warum der alte Schwellwert nicht reichte:** Er entschied je Pixel. Dunkles durfte nur bis zur Grenze hell
  werden (Bäume blieben dunkler als ohne Grenze), und alles gleich Dunkle (Talgrund, Hang) wurde gleich behandelt.
- **Untersucht** (Testprogramm, Panorama mit dunklem Vordergrund, Luminanz 200 %; Messwert: Aufhellung heller
  Pixel neben dunklen, Oklab-L): ohne Grenze +0,31; Maske aus weichgezeichneter Helligkeit +0,19 (Hof am Himmel);
  dieselbe kantentreu nachgeführt +0,18; mehrere Durchläufe grob → fein +0,20; Rolling Guidance (Durchläufe wie
  beim Dunst) +0,16, Maske klumpig; **Helligkeit kantentreu eingeebnet (selbstgeführter Guided Filter) +0,003** –
  gewählt. Dazu Schutz sehr heller Pixel (Himmel zwischen Ästen).
- **Ferne schonen:** Helligkeit allein trennt dunkle Ferne nicht vom dunklen Vordergrund. Dunstkarte wie beim
  Dunst-Regler (dunkelster Farbkanal in der Umgebung): Vordergrund hat wirklich dunkle Farbanteile, dunstige Ferne
  nicht. Regler 0–100 %, Vorgabe aus. **Grenze:** Wo Ferne und Vordergrund gleich hell aneinanderstoßen, bleibt ein
  schmaler heller Saum (Übergang der Karte). Kleinere Radien machten ihn schmaler; die fertige Karte noch einmal
  kantentreu nachzuführen machte ihn breiter (dort gibt es keine Kante zum Ausrichten) – verworfen.
- **Bauweise:** Die Karten (Bereichshelligkeit, Dunst) rechnen einmal in kleiner Auflösung (längste Kante 1200) im
  teuren, zwischengespeicherten Teil (`Adjust.Prepare` → `Prepared.Regions`); im `PrepareKey` steht nur, *ob* sie
  gebraucht werden – Schwellwert und Ferne wirken erst in `Apply` und bleiben flüssig. 28 MP: Karten 88 ms,
  Anwenden 189 ms. `Adjust.Limited` (Grenze je Pixel) entfallen.
- **Wo:** `Core/Imaging/LuminanceRegions.cs`, `Core/Imaging/Adjustments.cs` (`MatchDistance`, `NeedsRegions`,
  `PrepareKey`, `Prepared`, `Apply`); `Ui/ViewModels/MainViewModel.Tools.cs`, `.History.cs`, `.Edits.cs`, `.Look.cs`,
  `.PerImage.cs`; `Views/MainView.axaml` (Gleiche Farbe: Schwellwert, Ferne).
- **Test/Nachweis:** `AdjustTests.MatchLimit_LiftsDarkRegionsFully_AndLeavesBrightOnesIncludingTheEdge`,
  `MatchLimit_ProtectsBrightGapsInsideDarkRegions`, `MatchDistance_SparesHazyRegions_ButLiftsSaturatedForeground` –
  Gegenprobe: ohne Bereichskarten schlagen alle drei fehl. Unsichtbares Testfenster: Regler, Liste
  („Schwellwert 40 % · Ferne schonen 100 % · Luminanz +80“), Rückgängig.

## 37. Luminanz: heller Saum am Übergang Ferne → Vordergrund (Pyramide, Dunstkarte ohne Minimumfilter)

- **Entdeckt in:** 0.5.38 beta (Commit `4ef443b`, 10.10.2026), beim eigenen Test am Panorama; bei der
  Übergabe als offen vermerkt. **Behoben in:** 0.5.39 beta.
- **Was:** Mit „Ferne schonen“ hoch lag um Büsche und Baumkanten vor dem dunstigen Tal ein heller Saum.
- **Recherche (Stand der Technik):** Belichtungsverschmelzung nach Mertens über eine Laplace-Pyramide; für ein einzelnes
  Bild mit künstlichen Belichtungen (Extended Exposure Fusion, WACV 2020). Entfernung per KI-Tiefenkarte (Tiefenmaske
  für jedes Foto).
- **Ursache (zwei Teile):** (1) Gemischt wurde Pixel für Pixel in einer Größenstufe – ein weicher Maskenrand wird so
  als Saum sichtbar. (2) Hauptursache: Die Dunstkarte nahm den dunkelsten Kanal *in der Umgebung* (Minimumfilter wie
  beim Dark Channel). Der trug die dunklen Werte der Büsche ins Tal; dort galt das Tal als nah und wurde aufgehellt.
- **Behoben:** Original und aufgehellte Fassung werden über eine Laplace-Pyramide gemischt (`PyramidBlend`), gröbste
  Stufe 1/24 der längsten Kante (relativ → Vorschau und Export gleich). Weil die Pyramide grobe Helligkeit auch über
  echte Kanten mischt (der Himmel neben dem Baum wurde im Test weiß – bekannter großflächiger Hof der Verschmelzung),
  sind Schwellwert und Schutz heller Pixel eine **Obergrenze**; frei weich gemischt wird nur „Ferne schonen“. Dunstkarte
  ohne Minimumfilter (dunkelster Kanal je Pixel, kantentreu geglättet). Der Saum ist danach am Baum und am Hang deutlich
  schwächer, über den Büschen bleibt ein leichter Schimmer – die eigentliche Lösung ist eine Tiefenkarte (#38).
- **Nicht tun:** Dunst-/Entfernungskarte mit Minimumfilter für scharfe Übergänge benutzen; Pyramide ohne Obergrenze
  (Himmel hellt neben dunklen Bereichen auf); Pyramide bis zur kleinsten Stufe (Maske über das halbe Bild gemittelt).
- **Kosten:** 28 MP: Karten ≈ 80 ms, Anwenden ≈ 0,6 s (vorher 0,2 s).
- **Wo:** `Core/Imaging/PyramidBlend.cs`, `Core/Imaging/LuminanceRegions.cs` (`Weight` liefert Gesamt und Obergrenze,
  Dunstkarte), `Core/Imaging/Adjustments.cs` (`LiftByRegions`, `Apply`).
- **Test/Nachweis:** `AdjustTests.PyramidBlend_GivesSoftTransition_ButKeepsImageEdgesSharp`; die drei Tests aus #36
  (Himmel bis an die Kante unverändert – schlug mit Pyramide ohne Obergrenze fehl). Sichtvergleich Ausschnitt Tal
  0.5.38 ↔ 0.5.39.

## 38. Luminanz: „Ferne schonen“ mit KI-Tiefenkarte (Depth Anything V2)

- **Neu in:** 0.5.40 beta (10.10.2026). Folgt auf #37 (nach der Recherche entschieden: beide Teile umsetzen).
- **Funktion:** Ist das Modell „Tiefenkarte – Depth Anything V2 (klein)“ geladen (Einstellungen → KI-Modelle, Gruppe
  Tiefenkarte, 99 MB, Apache-2.0), nimmt „Ferne schonen“ die geschätzte Entfernung statt des Dunstes; ohne Modell
  wie bisher der Dunst, unter dem Regler ein Hinweis mit „Laden …“.
- **Bauweise:** `IDepthEstimator` (Core.Imaging) und `OnnxDepthEstimator` (Core.Ai, lange Seite 518, Vielfaches von 14,
  ImageNet-Normierung, Ausgang 2 %/98 % auf 0 fern … 1 nah). Das KI-Modul meldet es an (`LuminanceRegions.Depth`),
  sobald das Modell im Ordner liegt; der `PrepareKey` enthält, ob eine Tiefenkarte da ist → nach dem Laden rechnet
  die Vorschau neu. Die Karte wird kantentreu an das Bild angelegt (Guided Filter) und ist Teil der **Obergrenze**
  (echte Kanten); der Dunst nicht. Tiefenmodell bleibt offen und schließt keine anderen (`OnnxSessions.StaysOpen`) –
  es rechnet in der Vorschau, auch während ein KI-Lauf sein Modell benutzt. Rechnet immer aus dem Bild vor den
  Einstellungen (Regler, kein Knopf) – nichts häuft sich an; das Modell läuft einmal je Bild.
- **Falle (im eigenen Test gefunden, vor der Auslieferung behoben):** Mit Schwellwert „aus“ und nur „Ferne“ leuchtete
  ein Hof um den Baum in den Himmel – die Obergrenze kam nur vom Schwellwert, die Pyramide mischte die Aufhellung über
  die Kante. Jetzt gehört die Tiefenkarte zur Obergrenze. Gegenprobe: mit der alten Regel schlägt
  `WithDepthMap_DistanceFollowsDepth_AndKeepsFarSideUpToTheEdge` fehl.
- **Durchläufe geprüft:** zwei bzw. drei schwächere Durchläufe hintereinander, Bereiche jedes
  Mal neu aus dem Zwischenstand – kaum Unterschied zu einem Durchlauf, eher weniger Aufhellung im Vordergrund (er ist
  nach dem ersten schon heller als die Grenze), nur mehr Rechenzeit. Wie schon Rolling Guidance (#36): **keine
  Durchläufe**. Nicht wieder vorschlagen ohne neuen Befund.
- **Modell gewählt:** volle Fassung (fp32, 99 MB, 0,14 s je Bild); die gerundete (int8, 27 MB) gab eine sichtbar
  körnige Karte. Größere Fassungen (Base/Large) sind nur nicht-kommerziell lizenziert.
- **Wo:** `Core/Ai/DepthEstimator.cs`, `Core/Ai/AiModels.cs` (`DepthMap`, `AiModelKind.Depth`), `Core/Ai/OnnxModels.cs`
  (`StaysOpen`), `Core/Imaging/LuminanceRegions.cs` (`IDepthEstimator`, `Depth`, `Weight`), `Core/Imaging/Adjustments.cs`
  (`PrepareKey`); `Ui/Ai/AiViewModel.cs` (`UpdateDepth`, Gruppe), `Ui/ViewModels/MainViewModel.Tools.cs`
  (`ShowDepthHint`), `.Preview.cs` (`RefreshPreview`); `Views/MainView.axaml`.
- **Test/Nachweis:** `LuminanceDistanceTests` (eigene Sammlung, nicht parallel – die Tiefenkarte ist global
  angemeldet): Dunst-Fall und Ersatz-Tiefenkarte (links nah, rechts fern: nur links heller, rechts bis an die Kante
  unverändert; `PrepareKey` ändert sich mit dem Modell). Panorama mit echtem Modell (ohne Netz): Tal und Hang bleiben
  natürlich, Vordergrund heller. Unsichtbares Testfenster: Hinweis ohne Modell an, mit Modell aus; Gruppe in den
  Einstellungen.

## 39. Luminanz: weiße Ränder um Bäume, weißlicher Himmel zwischen Ästen (Durchblicke erkennen)

- **Entdeckt in:** 0.5.40 beta (Commit `5a68ba1`), beim Benutzen bemerkt: Überstrahlungen, weiße Ränder und
  Säume um die Bäume; bestätigt mit Lupe (3×) am Panorama. **Behoben in:** 0.5.41 beta.
- **Was:** Zwischen den Nadeln am Baumrand wurde der Himmel weißlich, über dem Tal lag zwischen den Ästen ein
  grauweißer Schleier.
- **Warum:** Die Karten sind bewusst grob (Bereiche 1200 px, Tiefe 518 px). Für sie ist ein Baum ein dunkler, naher
  Fleck *samt seiner Lücken* – was durchscheint, wurde mit aufgehellt. Der feste Schutz heller Pixel (ab Oklab-L 0,62)
  griff beim etwas dunkleren Abendhimmel nicht, beim Tal gar nicht.
- **Wie behoben:** Karte „was liegt dahinter“: Farbe und Helligkeit der nicht aufgehellten Flächen (Himmel, Ferne)
  per normierter Faltung ein Stück in die aufgehellten Bereiche fortgesetzt (Reichweite 1/50 der längsten Kante – je
  Reglerstand einmal in kleiner Auflösung). Ein Pixel ist Durchblick, wenn er (a) heller als sein Bereich ist,
  (b) nicht heller als der Hintergrund (eine Mischung aus Ast und Hintergrund liegt immer dazwischen) und (c) dessen
  Farbe hat (Oklab a/b nah). Nur dieser Anteil bleibt unverändert, auch als Obergrenze in der Pyramide.
- **Verworfen / Fallen:** Einfaches Matting („heller als die lokale Umgebung = Durchblick“) hätte auch sonnige Nadeln
  und Blätter für Durchblicke gehalten – der Busch wäre flach geworden. Erster Entwurf mit Reichweite 1/20 und ohne
  Bedingung (b): Mit Tiefenkarte wurde der ganze sonnige Vordergrund zu wenig aufgehellt, weil die Blätter dieselbe
  grüne Farbe hatten wie die Wiesen im Tal dahinter. **Nicht tun:** Durchblicke nur über Helligkeit erkennen;
  Hintergrund tief ins Innere von Büschen fortsetzen.
- **Kosten:** 28 MP: Karten ≈ 90 ms, Anwenden ≈ 0,8 s (vorher 0,6 s).
- **Wo:** `Core/Imaging/LuminanceRegions.cs` (`For`, `Weighting.Weight`, `AreaWeight`, `BehindReach`, `ChromaSame/Other`),
  `Core/Imaging/Adjustments.cs` (`LiftByRegions`: Gewichtung je Reglerstand, Oklab a/b je Pixel).
- **Test/Nachweis:** `AdjustTests.MatchLimit_KeepsSkyGapsAtTreeEdge_ButLiftsSunlitLeaves` (Himmelslücken dunkler als
  der feste Schutz bleiben, gleich helle gelbgrüne Sonnenflecken werden heller) – Gegenprobe: ohne Erkennung schlägt
  er fehl. Lupe am Panorama vorher/nachher (Baumrand vor Himmel, Ast vor dem Tal), Gesamtbild mit und ohne Tiefenkarte.

## 40. Luminanz: Regler „Zielwert“ (Aufhellen bis zu einer Helligkeit statt mit festem Faktor)

- **Neu in:** 0.5.42 beta (10.10.2026). Anlass: Überstrahlung z. B. der Wiesen links.
- **Warum:** Luminanz 200 % verdoppelt alles in den gewählten Bereichen – ein Mittelton (Wiese, sonniger Busch) wird
  fast so stark angehoben wie ein dunkler Baum und strahlt über.
- **Wie:** Faktor **je Bereich** (eingeebnete Helligkeit, nicht je Pixel – die Struktur im Baum bleibt):
  `Ziel / Bereichshelligkeit`, begrenzt auf 1 … Luminanz-Faktor. Ein Baum bei 20 % bekommt viel, eine Wiese bei 45 % mit
  Ziel 40 % nichts. „Luminanz“ bleibt unverändert (entschieden: eigener Regler statt
  Umdeuten); Zielwert ganz links = aus.
- **Falle:** Der Regler sollte „Ziel“ heißen – den deutschen Text gab es schon („Ziel“ = Speicherort beim Export,
  englisch „Destination“). Die englische Tabelle wird über den Indexer gefüllt, ein zweiter Eintrag überschreibt den
  ersten **still**; die Export-Beschriftung wäre englisch zu „Target“ geworden, kein Test hätte es gemerkt. Regler heißt
  jetzt „Zielwert“, neuer Test `LocalizationTests.English_HasNoDuplicateKeys` (Gegenprobe: mit doppeltem „Ziel“ rot).
  **Nicht tun:** einen deutschen Text, den es schon gibt, für etwas anderes verwenden.
- **Wo:** `Core/Imaging/Adjustments.cs` (`MatchTarget`, `NeedsRegions`, `LiftByRegions`), `Core/Imaging/LuminanceRegions.cs`
  (`AreaBrightness`); `Ui/ViewModels/MainViewModel.Tools.cs`, `.History.cs`, `.Edits.cs`, `.Look.cs`, `.PerImage.cs`;
  `Views/MainView.axaml` (unter Luminanz).
- **Test/Nachweis:** `AdjustTests.MatchTarget_LiftsDarkAreasToTarget_AndLeavesMidtonesAlone` (Gegenprobe: ohne Zielwert
  rot); Panorama mit Tiefenkarte: sonnige Büsche nicht mehr grell, dunkler Vordergrund gleichmäßig angehoben.
- **Nachtrag 0.5.43:** Luminanz bis 400 % (vorher höchstens 200 %). Sinnvoll vor
  allem mit Zielwert – der Faktor ist dann nur die Obergrenze, tiefe Schatten (8 %) brauchen ×5 bis 40 %. Ohne Zielwert
  wird bei 400 % fast alles weiß, und Rauschen in tiefen Schatten wird stark sichtbar (Tooltip sagt es).
  Test `MatchLuminance_UpTo400_LetsDeepShadowsReachTheTarget` (Gegenprobe: mit Grenze 200 % rot).
- **Nachtrag 0.5.44:** Regler „Gesamt“ oben in „Gleiche Farbe“, durch einen Strich abgesetzt:
  Luminanz für das ganze Bild ohne Masken (0–200 %, weiche Schulter), gerechnet **nach** der Bereichs-Luminanz –
  die gleicht mit Zielwert und Ferne die Bereiche an, macht das Bild insgesamt aber nicht heller. Kein Einfluss auf
  den teuren Teil (`PrepareKey` unverändert). Test `MatchGlobal_BrightensWholeImage_AfterRegionalLuminance`
  (Gegenprobe: ohne den Regler rot).
- **Nachtrag 0.5.45:** Luminanz wieder höchstens 300 % – insgesamt heller macht jetzt „Gesamt“,
  die Bereichs-Luminanz braucht über 300 % nicht mehr. Test `MatchLuminance_UpTo300_LetsDeepShadowsReachTheTarget`
  (prüft auch, dass Werte darüber begrenzt werden).
- **Meilenstein 0.5.46 (10.10.2026):** Stand 0.5.45 beta – Entfernen mit LaMa/MI-GAN (#35) und Luminanz mit Bereichen,
  Zielwert, Ferne (Tiefenkarte), Durchblicken und „Gesamt“ (#34, #36–#40) als passend abgenommen. Tag
  `v0.5.46`, Sicherung `../ImageConverter-0.5.46-Sicherung.zip`; Windows-Stand einmalig in den Ablageordner der
  Windows-Fassung übertragen (`KI-Modelle/` dort unverändert).

## 41. Luminanz „Ferne“ (ohne Tiefenmodell) schonte zu wenig, wenn der Dunst-Regler aktiv war

- **Entdeckt in:** 0.5.46 (Commit `566d177`) beim Durchdenken der Reihenfolge (Frage, ob die Masken
  auf Dunst wirken); kein Bericht. **Behoben in:** 0.5.47 beta.
- **Was:** Ohne Tiefenmodell erkennt „Ferne“ die Ferne am Dunst (dunkelster Farbkanal). Die Karte wurde aus dem Bild
  *nach* dem Dunst-Regler berechnet – hatte er den Dunst entfernt, sah die Ferne aus wie Vordergrund und wurde
  aufgehellt: die beiden Regler arbeiteten gegeneinander.
- **Wie behoben:** Die Dunstkarte kommt aus dem Bild vor dem Dunst-Regler (nach dem Weißabgleich); alle anderen
  Karten (Bereiche, „was liegt dahinter“, Tiefenkarte) weiter aus dem Bild nach dem Dunst – aufgehellt wird, was man
  nach dem Dunst sieht. Mit Tiefenmodell ändert sich nichts.
- **Reihenfolge der Kette (zur Erinnerung):** Weißabgleich → Dunst → Tiefen/Lichter → Gleiche Farbe (Luminanz mit
  Bereichen, dann „Gesamt“) → Helligkeit/Kontrast → Dynamik/Sättigung/Färben. Dunst nutzt keine Luminanz-Masken.
- **Wo:** `Core/Imaging/Adjustments.cs` (`Prepare`: `beforeDehaze`), `Core/Imaging/LuminanceRegions.cs` (`Compute`
  mit `hazeFrom`, `Shrink`).
- **Test/Nachweis:** `LuminanceDistanceTests.Distance_UsesHazeFromBeforeDehaze` (enthält die Gegenprobe: ohne
  Vorher-Bild wird die Ferne aufgehellt).

## 42. Ausrichten als Rezept (Entzerren, Gerade richten, Zuschnitt, Drehen/Spiegeln)

- **Neu in:** 0.5.48 beta (Kern) und 0.5.49 beta (Einbau), 10.10.2026. Anlass (ganzes Ausrichten als Rezept):
  Entzerren und Drehen fehlten in der Liste „Bearbeitungen“; dreimal 90° sollte als 270° zurückzunehmen sein, freies
  Drehen ist die Feinkorrektur.
- **Vorher:** Jede Geometrie-Aktion rechnete sofort in die Pixel (ein Bild je Schritt im Verlauf). Rückgängig ging,
  aber keine Stufe ließ sich nachträglich ausschalten, und eine KI oder ein Entfernen danach ließ sich nicht mehr
  „entdrehen“.
- **Jetzt:** Je Bild ein `GeometryRecipe` im Bildverlauf (`EditHistory.Recipe`, **nicht** in den Einstellungen — ein
  Zuschnitt gilt nie für alle Bilder). Das Pixelbild (`EditHistory.Current`: Original + KI + Entfernen) bleibt ungedreht
  und unbeschnitten; angezeigt, exportiert und gedruckt wird Pixelbild + Rezept (`DocumentFor` = `WithGeometry(PixelsFor …)`).
  Feste Reihenfolge Entzerren → Gerade richten (mit Zuschnitt) → Drehen/Spiegeln, egal in welcher Reihenfolge man die
  Werkzeuge benutzt. Koordinaten relativ (Viereck zum Pixelbild, Zuschnitt zum entzerrten Bild): eine spätere Stufe
  bleibt ungefähr an ihrer Stelle, wenn eine frühere ausgeschaltet wird, und das Rezept passt auf verkleinerte Fassungen.
- **Liste:** je Stufe eine Zeile mit Auge („Entzerrt“, „Gerade gerichtet“, „Zuschnitt“, „Gedreht 270° · gespiegelt“ —
  netto, ein Auge für alle Vierteldrehungen). „Neu anwenden“ entfernt ausgeschaltete Stufen aus dem Rezept.
  Rückgängig weiter je Aktion (Snapshot mit `Recipe` davor).
- **Werkzeuge:** „Frei drehen“ zeigt das Bild ohne freie Drehung und Zuschnitt, Winkel und Rahmen vorbelegt (ein
  Zuschnitt lässt sich so wieder erweitern) und ersetzt beide; „Entzerren“ zeigt das Pixelbild nur gedreht/gespiegelt
  mit dem bisherigen Viereck; ein Zuschnitt im fertigen Bild schneidet enger — ist der Zuschnitt ausgeschaltet, ersetzt
  er ihn. Drehen/Spiegeln: `Rotated`/`Flipped` verknüpfen netto (nach dem Spiegeln dreht „rechts“ intern links herum).
- **Umrechnen:** Pipette (Weißabgleich) und Pinsel (Entfernen, samt Radius) rechnen vom angezeigten Bild ins
  Pixelbild (`ShownToPixels`, `ShownLengthToPixels`). Die KI bekommt das Pixelbild **nur gedreht/gespiegelt** (Gesichter
  aufrecht — liegende Gesichter findet die Erkennung schlecht), das Ergebnis wird exakt zurückgedreht; Zwischenstände und
  Vorschau werden für die Anzeige zurückgedreht und mit dem Rezept gezeigt (`ShowWithGeometry`). Export, Größe und Druck
  nehmen immer das fertige Bild (`ResultDocument`), nie die Ansicht eines Werkzeugs (`ShownDocument`).
- **Fallen:** (1) `ApplySourceSize` setzt Werkzeuge zurück — beim Umschalten in die Ansicht eines Werkzeugs darf es nicht
  laufen (sonst schließt sich das Werkzeug sofort); Ein-/Ausschalten einer Stufe passt nur Quelle (und unveränderte
  Zielgröße) an (`FollowSourceSize`). (2) Fassungen werden im Hintergrund gerechnet (Entzerren großer Bilder dauert);
  verdrängte erst freigeben, wenn die Vorschau steht (`EmptyGeometryTrash`). (3) „Neu anwenden“ prüfte „angezeigtes Bild
  ≠ Pixelbild“ — mit Rezept immer wahr; jetzt wird das Pixelbild mit/ohne KI verglichen.
- **Bewusst so:** Beim Zuschneiden mit ausgeschaltetem Gerade-richten fällt die (unsichtbare) Drehung weg — der neue
  Rahmen gilt im ungedrehten Bild. „Frei drehen“ setzt den Rahmen bei jeder Winkeländerung neu (wie bisher, so
  abgenommen). Speicher: höchstens drei Fassungen je Bild, andere Bilder beim Wechsel freigegeben.
- **Wo:** `Core/Imaging/GeometryRecipe.cs`; `Ui/ViewModels/MainViewModel.Editing.cs` (`EditHistory`, `Snapshot`,
  `CropToSelection`, `CommitRecipeAsync`, `Orient`, Werkzeug-Ansichten, `RestoreAsync`, `ShowCurrentAsync`),
  `.Edits.cs` (`EditSteps.Straighten/Level/CropStep/Orient`, `DocumentFor`, `WithGeometry`, Zeilen, „Neu anwenden“,
  KI-Hilfen), `.Preview.cs` (Vorher mit Rezept), `.Size.cs` (`FollowSourceSize`), `.WhiteBalance.cs`, `.Export.cs`,
  `.PerImage.cs`, `.Look.cs`; `Ui/Ai/AiViewModel.cs`, `Ui/Ai/RetouchViewModel.cs`.
- **Test/Nachweis:** `GeometryRecipeTests` (dreimal rechts = 270° und pixelgleich wie nacheinander gedreht; Drehen/
  Spiegeln in beliebiger Reihenfolge pixelgleich; Umrechnen hin und zurück; Umrechnen trifft einen markierten Punkt im
  gerechneten Bild; Stufe aus behält die anderen; Gerade richten ohne Zuschnitt ohne leere Ecken — Gegenprobe ohne
  automatischen Rahmen rot; Zuschnitt im gedrehten Bild; Werkzeug-Ansichten hin und zurück, auch gespiegelt).
  Unsichtbares Testfenster: 3× rechts → „Gedreht 270°“, Strg+Z → 180°; Zuschnitt, Auge aus/an mit Größe; Frei drehen mit
  vorbelegtem Rahmen; Entzerren; Export-Größe; Pipette im gedrehten Bild misst Grau; zehnmal Strg+Z → Original;
  Entfernen im gedrehten Bild trifft die Stelle im Pixelbild; KI auf gedrehtes Bild: Ergebnis ungedreht im Pixelbild,
  Vorschau richtig gedreht über dem Bild.

## 43. Luminanz: „Ferne schonen“ und KI-Tiefenkarte wieder entfernt

- **Entschieden in:** 0.5.50 beta (10.10.2026), nach dem Praxistest mit 0.5.49: Mit Tiefenmodell griff die Schonung zu
  stark — und grundsätzlich soll Luminanz nach Helligkeit gehen, nicht nach Ferne und Nähe; Sonne und Helles können auch
  nah sein (anderer Winkel, Reflexionen mitten im Bild).
- **Warum es weg ist:** Nähe/Ferne ist für eine Helligkeitsanpassung das falsche Merkmal. Den Mittelton (dunstiges Tal),
  für den „Ferne“ einst gebaut wurde (#36), hält inzwischen der Zielwert (#40) ruhig — am Panorama mit den
  Praxiswerten (Luminanz 173 %, Zielwert 45–52 %, Schwellwert aus) sieht das Tal ohne „Ferne“ fast so natürlich aus wie mit
  Tiefenkarte, entschieden wird aber rein nach Helligkeit.
- **Was entfiel:** Regler „Ferne“ samt Hinweis, Dunstkarte (#36, #37, #41), Tiefenkarte (#38: `IDepthEstimator`,
  `OnnxDepthEstimator`, Modell „Depth Anything V2“ im Katalog und in der Verwaltung, `AiModelKind.Depth`),
  `MatchDistance` in Einstellungen und Verlauf. Die Einträge #36–#41 bleiben als Geschichte stehen.
  **Nicht wieder einbauen** ohne neuen Grund: Ferne/Nähe als Auswahl für Luminanz.
- **Angepasst:** „Was liegt dahinter“ (Durchblicke, #39) richtete sich nach Schwellwert und Ferne — ohne beides gab es
  mit nur Zielwert keine Durchblick-Erkennung. Jetzt zählen auch Bereiche, die der Zielwert kaum anhebt, als „dahinter“.
  Beobachtung beim Test: Mit Zielwert werden Mischpixel am Baumrand ohnehin höchstens bis zum Ziel angehoben — die weißen
  Ränder entstehen dort kaum.
- **Wo:** `Core/Imaging/LuminanceRegions.cs` (neu geschrieben, schlanker; `TargetGain`, `For(limit, target, luminance)`),
  `Core/Imaging/Adjustments.cs`, `Core/Ai/AiModels.cs`, `Core/Ai/OnnxModels.cs`; UI: `.Tools.cs`, `.History.cs`,
  `.Edits.cs`, `.Look.cs`, `.PerImage.cs`, `MainViewModel.cs`, `Ai/AiViewModel.cs`, `Views/MainView.axaml`.
- **Test/Nachweis:** `AdjustTests.MatchTarget_Alone_LiftsTree_AndLeavesSkyAndGaps`; die übrigen Luminanz-Tests
  unverändert grün; `LuminanceDistanceTests` mit der Funktion entfallen. Panorama-Vergleich mit und ohne „Ferne“.

## 44. Neue Gruppe „Luminanzmaske“

- **Neu in:** 0.5.51 beta (11.10.2026). Ziel: Dunkles stärker anheben als Helles, um die Sonne nichts,
  Felder etwas, Himmel dezent — eine feine Maske darüber: was dunkler ist, bekommt mehr, zu den hellen
  Bereichen hin läuft sie aus. Das Blau zwischen den Zweigen wurde mit „Gleiche Farbe“ zu hell (Saum).
- **Ursache des Saums (gemessen, Lupe):** Richtig blaue Lücken erkannte schon die Durchblick-Erkennung; der Saum kam von
  Mischpixeln (halb Nadel, halb Himmel), die die grobe Bereichskarte als Baum sah und voll anhob.
- **Bewusst als eigene Gruppe** neben „Gleiche Farbe“ (entschieden): das Erreichte bleibt unangetastet,
  die Gruppe lässt sich einfach wieder entfernen (`LumMask.cs`, Felder `Mask*`, eine Gruppe in der XAML, Zeile in der Liste).
- **Rechnen (`LumMask`):** Gewicht = (1 − Helligkeit/Auslaufen)^p, Helligkeit zu 70 % die des Pixels (pixelgenau, kein
  Hof, Mischpixel bekommen nur anteilig) und zu 30 % die eingeebnete des Bereichs (sonst hebt die Maske im Baum dunkle
  Nadeln stärker als sonnige — die Struktur würde flach). Aufhellen in Oklab wie Luminanz (Helligkeit und Buntheit im
  selben Verhältnis, weiche Schulter). Läuft nach „Gleiche Farbe“, vor Helligkeit/Kontrast.
- **Umkehr der Tonwerte ausgeschlossen:** L + (k·L − L)·(1 − L/E)^p bleibt steigend, solange
  1 + (k − 1)·min[(1 − u)^p − p·u·(1 − u)^(p−1)] ≥ 0 — für p ≥ 1,5 bis k = 3 erfüllt; p = 1 nur bis k = 2, p &lt; 1 nie
  (am Auslaufpunkt fällt die Kurve). Deshalb Verlauf p = 1,5 („weich“) … 4 („steil“), Stärke bis +200 %.
  **Nicht tun:** den Verlauf weicher als p = 1,5 zulassen.
- **„Maske zeigen“:** nur Ansicht (Graustufen weiß = volle Stärke, schwarz = nichts), kein Rückgängig-Schritt, nie im
  Export (`MaskPreview` setzt nur der Vorschau-Auftrag).
- **Weitere Wege abgewogen:** Mischpixel aufteilen (Matting) wäre am Baumrand genauer, hängt aber an Schätzungen — als
  Verfeinerung in dieser Gruppe vorgemerkt, falls nach dem Test noch ein Schleier stört. Belichtungsverschmelzung (Mertens)
  wirkt großflächiger, aber weniger fein an Zweigen. Mehrere Durchläufe (wie Dunst) helfen nicht: Jeder Durchlauf sieht
  dieselbe grobe Karte, Mischpixel würden wieder angehoben; „unter dem Schwellwert wieder berücksichtigen“ läuft auf eine
  feste Kurve je Pixel hinaus (siehe #36, #38).
- **Am Panorama:** Mit Maske (Stärke 100–150 %, Auslaufen 70–75 %, Verlauf 30–50) Nadeln so hell wie mit „Gleiche Farbe“,
  Blau zwischen den Nadeln natürlicher (weniger weißliche Sprenkel), Felder und Tal ruhiger; offener Himmel +0,01.
- **Wo:** `Core/Imaging/LumMask.cs`, `Core/Imaging/Adjustments.cs` (`MaskAmount`, `MaskEnd`, `MaskCurve`, `MaskPreview`,
  `HasLumMask`, `NeedsRegions`, `Apply`); UI `.Tools.cs`, `.History.cs`, `.Edits.cs` (`EditSteps.LumMask`), `.Look.cs`,
  `.PerImage.cs`, `.Preview.cs`; `Views/MainView.axaml` (Gruppe nach „Gleiche Farbe“).
- **Test/Nachweis:** `AdjustTests.LumMask_WeightsDarkMost_AndFadesOutAtTheEnd`, `LumMask_NeverReversesTones` (4 Fälle,
  Gegenprobe: mit p = 0,5 erlaubt schlagen zwei fehl), `LumMask_Preview_ShowsTheMaskInGrey`. Unsichtbares Testfenster:
  Gruppe, Liste („Luminanzmaske: +100 % · bis 70 % · Verlauf 30“), Maske zeigen.
- **Nachtrag 0.5.51 (Himmel „gräulicher“, gemessen, nichts geändert):** Mit Praxiswerten (Stärke +49 %,
  Auslaufen 87 %, Verlauf 49, dazu Dunst, Gleiche Farbe und Kontrast +45) nimmt die Maske dem Himmel keine Farbe:
  Helligkeit und Buntheit steigen im selben Verhältnis (Blau oben L 0,48 → 0,52, C 0,036 → 0,039; insgesamt hat der
  Himmel mehr Farbe als das Original, vor allem durch Kontrast und Dunst). Gräulich wirkt es, weil das dunkle, satte
  Blau oben und an den Bäumen heller wird und sich dem fast grauen Himmel in der Mitte angleicht. Abhilfe ohne Umbau:
  Auslaufen auf ca. 55–60 %, Stärke etwas höher. Vorgemerkt, falls es doch stört: beim Aufhellen mehr Farbe mitnehmen
  oder Regler „Blau schonen“ (schützt auch das Blau zwischen den Zweigen). Bleibt so – das Ergebnis ist in der Sichtprüfung gut.
- **Meilenstein 0.5.52 (11.10.2026):** Stand 0.5.51 beta – Ausrichten als Rezept (#42), Luminanz nur nach Helligkeit
  ohne Ferne (#43) und Gruppe Luminanzmaske (#44) als passend abgenommen. Tag `v0.5.52`, Sicherung
  `../ImageConverter-0.5.52-Sicherung.zip`; Windows-Stand in den Ablageordner der Windows-Fassung übertragen
  (`KI-Modelle/` dort unverändert).

## 45. Neue Gruppe „Körnung“ (Filmkorn über das fertige Bild)

- **Neu in:** 0.5.53 beta (12.10.2026). Ziel: Körnung wie bei „Haut & Details“, aber als eigene Gruppe
  bei den Reglern, unabhängig davon und nicht an die Luminanzmaske gebunden; Knopf „Aus dem Foto ermitteln“, danach
  von Hand nachbessern. Konzept: `KONZEPT.md` §1 K.
- **Immer der letzte Schritt:** nach Entrauschen und Schärfen, auch nach KI und „Haut & Details“ — gleich, welche
  Reihenfolge KI ↔ Einstellungen gewählt ist. Deshalb gehört das Korn **nicht** zum `Look` (der bei „Erst
  Einstellungen, dann KI“ ins Bild gerechnet und danach auf null gesetzt wird): eigene Felder `ExportOptions.Grain`
  / `GrainScale`, `RenderLook(…, grain)` (die KI ruft es ohne Korn), Stufe 5 der Vorschau, über dem offenen
  KI-Ergebnis in `RenderLookPreview`. **Nicht tun:** das Korn in `Adjustments` oder `Look` packen — dann käme es vor
  der KI ins Bild und das Modell glättet es weg.
- **Rechnen (`Core/Imaging/Grain.cs`):** Gauß-gefiltertes weißes Rauschen fest je Bildpixel (Hash, 4 × gleichverteilt
  statt Box-Muller), in Streifen zu 256 Zeilen mit Rand — gleiches Ergebnis wie am Stück, ohne Ebenen in voller
  Bildgröße; Streuung analytisch auf 1 gebracht (Σk² des Kerns bzw. der drei Boxen von `Blur.Gauss`). Stärke im
  Mittelton 0,12 · (Regler/100)², je Helligkeit √(4Y(1 − Y)) wie Film (Schwarz und Weiß nichts — auf weißem Papier
  sieht man deshalb kaum Korn). Rauheit: gröbere Stufe (2,5 ×) dazu und großflächige Schwankung der Stärke
  (6 ×, tanh). Farbanteil f: je Kanal √(1 − f) gemeinsames + √f eigenes Korn (Korrelation der Kanäle = 1 − f).
  Korngröße 0,25 px · 2^(Regler/20) in Pixeln der Ausgabe.
- **Vorschau und verkleinerter Druck:** Korn so, wie es nach dem Verkleinern des Exports aussähe (`Grain.AtScale`:
  Verkleinern ≈ Gauß 0,28 / Maßstab, gefiltertes Rauschen ∝ 1/Sigma). Abgeglichen an Lanczos 3: Vorschau/Export
  1 px 1,00, 2,8 px 0,92. Erst 0,42 angenommen — Vorschau 22 % zu schwach. Größenschätzung rechnet das Korn
  bewusst **ohne** Abschwächung (die Proben sollen je Pixel so körnig sein wie die echte Datei).
- **Ermitteln:** am Pixelbild vor der KI (`CurrentWithoutAi`), ohne Einstellungen (also vor dem Entrauschen), Mitte
  höchstens 12 MP. Stärke/Größe aus `FaceDetails.MeasureGrain` (Kurve √(4Y(1 − Y)) per kleinsten Quadraten ans
  Profil), Farbanteil aus der Korrelation der Kanäle im Hochpass der ruhigsten 20 % der Blöcke; auf die Ausgabegröße
  umgerechnet; Rauheit 0 (nicht messbar). Ein Rückgängig-Schritt.
- **Liste „Bearbeitungen“:** Zeile „Körnung“ als letzte (`EditSteps.Grain`), „Neu anwenden“ setzt die Stärke auf 0.
- **Test/Nachweis:** `GrainTests` (aus = Puffer selbst; Mittelton = Stärke, 0,1 → 0,6, Schwarz 0; fest je Pixel;
  Streifen = am Stück für echten Gauß und Boxen; Farbanteil 0/50/100 → Korrelation 1/0,5/0; Vorschau wie
  verkleinerter Export; Messen findet 40 %/1 px/50 % wieder, halbe Ausgabe schwächer, glattes Bild kein Korn; im
  Export nach dem Schärfen; Auge aus). Sichtprüfung am Grauverlauf (`<testordner>/werkzeuge/korn`).

## 46. Gewölbtes Blatt gerade ziehen (Schritt 1: Linien von Hand)

- **Neu in:** 0.5.54 beta (12.10.2026). Konzept und Recherche: `KONZEPT.md` §1 L. Schritt 2 (Vorschläge ohne Modell) und
  3 (Vorschläge mit UVDoc) folgen; „Doppelseite trennen“ (§1 M) ist noch offen.
- **Rechnen (`Core/Imaging/Dewarp.cs`, Daten `WarpLines.cs`):** Linien relativ zum Pixelbild, Richtung waagerecht /
  senkrecht / Falz. (1) Blattmodell im Raum: Kamera (Brennweite aus EXIF `FocalLengthIn35mmFilm`, sonst 28 mm KB),
  Blatt z = h(x) als natürlicher kubischer Spline (8 Abschnitte, Ränder 0; Doppelseite je Seite 6, am Falz verbunden,
  dort Knick), Levenberg-Marquardt über Lage, Biegung, je Linie die Konstante und je Punkt die Stelle entlang der
  Linie; Biegung entlang x und entlang y wird beides gerechnet, das Bessere gilt. Anfangslage: Homographie aus den
  äußersten Linien mit bekannter Brennweite zerlegt (gibt schon ein Seitenverhältnis), sonst frontal. (2) Abwickeln
  nach Bogenlänge; Vierteldrehung so, dass das Ergebnis wie das Pixelbild liegt (gedreht wird danach im Rezept);
  Auflösung wie in der Blattmitte. (3) DIN: nur wenn je zwei waagerechte und senkrechte Linien das Blatt umranden,
  ≤ 3 % neben 1 : √2 → eingerastet (Doppelseite: je Seite). (4) Gitter (160 Zellen) über das Ergebnis, Feinkorrektur
  als glattes Verschiebungsfeld (kleinste Quadrate, CG), bis jeder Punkt auf seiner Geraden liegt. (5) Größtes
  Rechteck aus Zellen, deren Ecken alle im Bild liegen. Zu wenig Linien oder Modell unplausibel: nur das Feld (eine
  waagerechte Linie verschiebt ganze Spalten), Seitenverhältnis bleibt. Abbildung relativ, Zwischenspeicher je Linien
  und Seitenverhältnis (Vorschau und volle Größe teilen sie). Pixel bikubisch (Catmull-Rom).
- **Abgleich (DewarpTests):** Glättung 300 → 100 und Doppelseite 4 → 6 Abschnitte je Seite: Am Falz steigt das Papier
  steil an (√d); vorher blieben nicht nachgezeichnete Zeilen der Doppelseite um 4–7 ‰ gebogen, jetzt ≤ 1,6 ‰.
- **Rezept:** neue erste Stufe `GeometryStages.Dewarp` (`GeometryRecipe.Dewarp`), Reihenfolge Wölbung → Entzerren →
  Gerade richten → Zuschnitt → Drehen/Spiegeln. Das Viereck des Entzerrens gilt jetzt relativ zum Bild **nach** der
  Wölbung (`QuadInView`/`StraightenedInView` mit den angezeigten Stufen), `LevelView` und `StraightenView` enthalten
  die Wölbung. `ToSource`/`ToResult` rechnen durch die Abbildung (Pipette, Pinsel). **Nicht tun:** `GeometryStages.All`
  in Tests als „alle vorhandenen Stufen“ erwarten — `Present` enthält `Dewarp` nur mit Linien.
- **Bedienung:** Symbol oben in der Vorschau (vierter Knopf), Ansicht `DewarpView` = Pixelbild nur gedreht/gespiegelt.
  `CropView.WarpLines`: Klick setzt Punkt auf die aktive Linie (sonst neue), Enter/Doppelklick/N/„Neue Linie“ beendet
  sie, Punkt ziehen mit Lupe, Klick auf eine Linie fügt ein, Rechtsklick wechselt die Richtung (sonst aus dem Verlauf
  geraten), Entf / Umschalt+Entf, Pfeiltasten. Leiste unten mit Ergebnisgröße und Seitenverhältnis (im Hintergrund
  gerechnet), „Gerade ziehen“ = ein Rückgängig-Schritt. Liste „Bearbeitungen“: Zeile „Gerade gezogen“ (`EditSteps.Dewarp`).
- **Probelauf an den Testbildern** (`TestBilder/`, Linien genau auf Kanten und Mitte gesetzt): Einzelblatt flach,
  Fehler 0,09 ‰, DIN eingerastet, 1546 × 2483; Doppelseite flach, Seite 1 : 1,46 (wahr 1,41 — 3,5 %, nicht eingerastet);
  welliges Blatt: gesetzte Linien gerade, dazwischen Welle (mehr Linien setzen). Lösen ≈ 0,7 s, Rechnen ≈ 0,9 s bei
  1800 × 2400. Das ganze Bild bleibt — unten bleibt viel Tisch stehen (zuschneiden mit dem Zuschnitt).
- **Test/Nachweis:** `DewarpTests` (gewölbt: auch nicht gezeichnete Zeilen ≤ 1 ‰ gebogen; umrandet: DIN eingerastet,
  1,2 auf ± 5 % gefunden; Doppelseite; wellig nur mit Gitter; eine Linie: nur sie, Größe bleibt; Rezept: Stufe zuerst,
  Punkte hin und zurück < 0,5 px, ausschaltbar, Größe beim Anwenden). Die Bedienung in der Vorschau ist nicht
  automatisch getestet (kein unsichtbares Testfenster unter Windows) — von Hand zu prüfen.

## 47. Gewölbtes Blatt: Linien vorschlagen (Schritt 2, ohne Modell)

- **Neu in:** 0.5.55 beta (12.10.2026). Knopf „Linien vorschlagen“ im Werkzeug; Vorschläge gestrichelt, Klick wählt ab
  (grau) oder wieder an, Ziehen an einem Punkt übernimmt den Vorschlag als normale Linie, „Vorschläge verwerfen“. Nur
  angewählte Linien zählen (`WarpLineShape.Counts`); ins Rezept kommen sie als gewöhnliche Linien.
- **Erkennen (`Core/Imaging/LineFinder.cs`, auf höchstens 1600 px verkleinert, ≈ 0,5–0,8 s):**
  Textzeilen — dunkel gegen den örtlichen Hintergrund, Flecken als Buchstaben (Größe aus dem Median), Schreibrichtung
  aus den Richtungen zum nächsten Nachbarn, Ketten von vorn nach hinten mit langsam drehender Richtung, Lücken (Spalten)
  wieder zusammengesetzt; Grundlinie als **eine robuste glatte Kurve über die ganze Zeile** (Knoten alle 5
  Buchstabenhöhen, zweite Differenzen, Unterlängen als Ausreißer in 5 Durchgängen). Auswahl: bis zu 8 Zeilen
  gleichmäßig, bei einer Doppelseite je Seite 6. Blattrand — Otsu, außen = dunkel und mit dem Bildrand verbunden,
  **Blattfläche geschlossen** (Quadrat ± 1/90 der Bildgröße), Moore-Umriss an den vier Ecken (im Rahmen der Schrift)
  geteilt, je 9 Punkte auf den stärksten Sprung geschoben und durch eine robuste kubische Kurve geglättet; Kanten am
  Fotorand fallen weg. Falz — schmales dunkles Tal im mittleren Drittel, in ≥ 6 von 9 Höhen an derselben Stelle.
- **Falle 1 – Grundlinie mit Median je Fenster:** Die Schreibrichtung wird bei gebogenen Zeilen leicht schräg geschätzt
  (≈ −4°); im gedrehten Rahmen steigt die Grundlinie im Fenster an, und wo sich Unterlängen häufen, kippt der Median auf
  sie — 5–6 px daneben. Ausgleichsgerade je Fenster und Nachbar-Abgleich halfen nur teilweise; erst die glatte Kurve über
  die ganze Zeile (gemessen ≤ 0,4 px) trifft überall.
- **Falle 2 – Zickzack-Kante:** Dünne dunkle Rahmenlinien, die den Blattrand berühren, sind mit dem Untergrund verbunden;
  die Blattfläche bekam tiefe Schlitze, der Umriss lief hinein. Ebenso trennte der Schatten am Falz eine Doppelseite in
  zwei Blätter (nur die rechte Seite, kein Falz). Abhilfe: Schließen der Blattfläche; zusätzlich gilt eine Kante nur,
  wenn ihr Umriss höchstens 30 % (+ 8 % Pixeltreppen) länger ist als die Verbindung.
- **Grenze:** Ist der Blattrand selbst nicht gerade (Testbild Arbeitsblatt: handgezeichneter schwarzer Rahmen), passt das Modell
  schlechter (3 ‰) — die Kante abwählen.
- **Test/Nachweis:** `LineFinderTests` (künstliche Seite ohne Schriftart: gebogene Zeilen aus Kästchen mit Ober-/Unterlängen
  ≤ 1 px auf der Grundlinie; vier Kanten ≤ 2 px; kein Falz auf einem Blatt; Falz einer Doppelseite ± 5 px; Blatt füllt
  das Foto: keine Kanten). Sichtprüfung an `TestBilder/` (`<testordner>/werkzeuge/vorschlag`): Schulbuch-Blatt
  8 Zeilen + 4 Kanten, Fehler 0,33 ‰, DIN; Doppelseiten 12 Zeilen + 4 Kanten + Falz, 0,3–0,7 ‰.

## 48. Gewölbtes Blatt: Vorschläge genauer, senkrechte Linien, Fehlerbild gegen das Original

- **Neu in:** 0.5.56 beta (12.10.2026). Anlass: Linien lagen teils daneben, unten wellig (Testbild Schulbuch-Blatt),
  auch senkrechte Linien erkennen.
- **Messen statt schätzen — Fehlerbild** (`<testordner>/werkzeuge/fehlerbild/Fehlerbild.cs`): Für die
  Testbilder ist die wahre Form bekannt (Woelbung.cs). Ergebnis → Bild → Blatt (Umkehrung), ideal affin; Abweichung je
  Stelle in Pixeln (Mittel, 95 %, max), dazu je Linie die Streuung quer zur wahren Linie und ein Wärmebild. **Nicht
  tun:** Verbesserungen nach Augenschein beurteilen — erst das Fehlerbild zeigte, dass die Rechnung selbst stimmte
  (exakte Linien: 0,3 px) und die Wellen von zwei falschen Vorschlägen kamen.
- **Gefundene Ursachen und Abhilfe (Mittel / Max, automatisch):** Schulbuch-Blatt 1,5 / 9,0 → 0,4 / 3,6 px; Schulbuch-Doppelseite
  14,3 / 55 → 2,0 / 11 px; Arbeitsblatt-Doppelseite 13,9 / 51 → 1,1 / 15 px; Arbeitsblatt 9,2 / 44 → 2,0 / 22 px.
  1. Fußzeile (kleine Schrift) sprang in die Nachbarzeile — Toleranzen der Kette jetzt in der Schriftgröße **der Zeile**.
  2. Untere Kante an der eingerollten Ecke 5 px daneben — kubische Glättung zu steif: 15 Punkte, Kurve 5. Grades.
  3. Doppelseite selbst mit exakten Linien 10 px daneben: Am Falz steigt das Papier wie √d an (Spline kann das nicht),
     und die Glättung bestrafte den Knick am Falz. Jetzt je Seite ein Anteil √u · (1 − u), Falz aus der Glättung genommen.
  4. Ober-/Unterkante der Doppelseite (knickt am Falz) bis 49 px daneben — am Falz geteilt, je Seite eine Kante.
  5. Falsche Vorschläge (handgezeichneter Rand des Arbeitsblatts, Würfelkanten als „senkrecht“, Aufgabennummern als
     Textrand) — `Dewarp.RejectOutliers`: die am schlechtesten passende Linie fällt heraus, wenn sie über dem 2,5-Fachen
     des Medians **der ersten Runde** liegt (mind. 0,8 ‰) und das Modell ohne sie trägt und ≥ 10 % besser passt; bis zu
     viermal; nur Vorschläge, nie Linien von Hand. In der Oberfläche grau (abgewählt), wieder anwählbar.
     **Falle:** Mit dem Median der laufenden Runde blieb die zweite schlechte Kante drin (sie verbiegt das Modell, alle
     passen schlechter); ohne die Prüfung „trägt ohne sie“ wurde bei der Doppelseite eine richtige Kante abgewählt und
     das Modell fiel aus.
  6. Halber Pixel daneben beim Nachschärfen (Pixelmitte vs. -ecke verwechselt) — `LineFinderTests.Refine_…` fand es.
- **Schneller:** Variable Projection (Golub/Pereyra) — die Stelle jedes Punkts entlang seiner Linie ist keine Unbekannte
  des Lösers mehr, sondern wird je Auswertung bestimmt (nächster Punkt der projizierten Linie, Gauß-Newton, nach jedem
  Schritt als Startwert nachgeführt). Prüfen von 22 Linien 28 s → 1,9 s.
- **Neu erkannt:** gezeichnete Linien waagerecht und senkrecht (dünne Querstücke von Spalte zu Spalte verfolgt,
  Kreuzungen überbrückt, Schräge und Kurzes verworfen) und Textränder (RANSAC über Zeilenanfänge/-enden, ≥ 5 Zeilen).
  Nachschärfen im Original (`LineFinder.Refine`: Kanten auf den Sprung, Falz/gezeichnete Linien auf die dunkelste Stelle,
  Unterpixel). Vorschau zeichnet Linien glatt (Catmull-Rom).
- **Entfernen:** an der Linie unter der Maus (bzw. der aktiven/angefassten) ein × neben der Mitte —
  Klick entfernt die ganze Linie, Vorschlag oder eigene; Entf auf einem Vorschlag entfernt ihn ganz; „Abgewählte entfernen“.
- **Grenze:** Das wellige Testbild dehnt das Papier (nicht abwickelbar) — dort bleibt die Abweichung hoch, echtes Papier
  kann das nicht; nicht danach abgleichen.
- **Test/Nachweis:** `DewarpTests.Outliers_OnlyWrongSuggestionsAreDeselected`, `LineFinderTests.FindsDrawnLines_AlsoVertical`,
  `LineFinderTests.Refine_PutsAnEdgeOnTheStepInFullResolution`; alle 356 Tests grün.

## 49. Gewölbtes Blatt: Absturz beim Klick auf eine vorgeschlagene Linie (oder neben das ×)

- **Entdeckt:** 0.5.56 beta (12.10.2026), beim Benutzen: ein Klick über das × beendete die App. **Behoben:** im selben Stand.
- **Was:** `ArgumentOutOfRangeException` in `CropView.RenderWarpLines` (Ereignisanzeige, Quelle „.NET Runtime“, auch schon um
  12:27 vor dem ×). Ein Klick auf den *Verlauf* eines Vorschlags (nicht auf einen Punkt) merkt sich die Linie mit Punkt −1
  (`PressSuggestion(…, -1)`), der Ziehmodus läuft — die Lupe zeichnete `Points[-1]`. Beim × kam dazu: Es verschwand, sobald
  die Maus die Linie Richtung × verließ (Hover nur auf der Linie), der Klick traf dann den Verlauf.
- **Wie behoben:** Lupe und Pfeiltasten nur mit Punkt ≥ 0; das × bleibt auf dem Weg dorthin stehen (Hover hält, solange
  die Maus höchstens 30 px vom × entfernt ist). **Nicht tun:** `_warpSel.Point` ohne Prüfung auf −1 als Index benutzen.
- **Hinweis zur Fehlersuche unter Windows:** Abstürze stehen mit Stapel in der Ereignisanzeige
  (`Get-WinEvent -FilterHashtable @{LogName='Application'; ProviderName='.NET Runtime'}`).

## 50. Lupe auch beim Zuschnitt, Fadenkreuz in Negativfarbe, Verschieben über den Rand, Zeichenmodus

- **Neu in:** 0.5.56 beta (12.10.2026), Verbesserungen der Bedienung.
- **Lupe beim Zuschnitt:** beim Aufziehen und beim Ziehen an Ecken/Kanten (Stelle: gezogene Ecke bzw. Punkt der gezogenen
  Kante unter der Maus, `_dragImage`), Rahmen als Linie darin; nicht beim Frei drehen (Bild dort gedreht gezeichnet).
- **Fadenkreuz:** alle Lupen laufen über `CropView.DrawLoupe` (eine Stelle für alle: Entzerren, Pipette, Linien, Zuschnitt).
  Farbe = Negativ des Bildes darunter (`CrossColor`: Mittel 5 × 5 Pixel der Bitmap über `Bitmap.CopyPixels`), bei fast
  mittlerem Grau Schwarz/Weiß; dünner Schatten darunter. Vorher weiß — auf weißem Papier unsichtbar.
- **Verschieben über den Rand:** `ClampPan` lässt das Bild so weit, dass jede Stelle bis zur Mitte der Vorschau kommt, auch
  eingepasst (Verschieben schaltet `_fitMode` aus; `UpdateGeometry` passt nur noch ein, wenn `_fitMode` an ist oder der
  Maßstab unter „Einpassen“ liegt). Grund: Ränder eines knapp zugeschnittenen Blatts lagen unter der Werkzeugleiste.
- **Gewölbtes Blatt, Bedienung neu:** Vorgabe „Ansehen“ — Ziehen verschiebt das Bild, Ziehen an einem Punkt den Punkt,
  Klick (ohne Ziehen) auf eine Linie markiert sie bzw. wählt einen Vorschlag ab/an (`ReleaseWarpClick`). „Linien zeichnen“
  ist ein Schalter (`CropView.DrawLines` ↔ `DewarpDrawing`, Taste N): Klick setzt Punkte, Enter/Doppelklick beginnt die
  nächste Linie, Esc beendet den Modus. Entf auf einer markierten Linie entfernt sie ganz.
- **Nachtrag:** Linie verlängern — eine angeklickte (markierte) Linie wird beim Einschalten von „Linien zeichnen“
  die aktive; jeder Klick kommt an ihr **näheres Ende** (vorn oder hinten), ein Vorschlag wird dabei zur normalen Linie.
  Im Zeichenmodus folgt die Lupe der Maus schon vor dem Klick, dazu gestrichelt das nächste Stück vom näheren Ende.
- **Meilenstein 0.5.57 (12.10.2026):** Stand 0.5.56 beta — Körnung (#45), gewölbtes Blatt gerade ziehen von Hand (#46), Linien
  vorschlagen samt senkrechten Linien, Abwählen unpassender Vorschläge und Nachschärfen (#47, #48), Absturz beim Klick auf
  eine Linie behoben (#49), Lupe beim Zuschnitt, Fadenkreuz in Negativfarbe, Verschieben über den Rand, Zeichenmodus und
  Verlängern (#50) — als passend abgenommen. Tag `v0.5.57`; schlanke Sicherung in
  `published/ImageConverter-0.5.57-Sicherung.zip` (mit `.git` samt Hooks und der lokalen Anweisungsdatei; ohne `bin/`, `obj/`, `published/`,
  `KI-Modelle/`, `TestBilder/`).

## 51. Gewölbtes Blatt: Linienfindung — schwache Striche, Flächenkanten, Auswahl (0.5.58 beta)

- **Neu in:** 0.5.58 beta (12.10.2026). Ziel: klare, präzisere Linien, mehr senkrechte und waagerechte,
  insbesondere Überschriftenbalken, farbige Kästen und das Karoraster, die 0.5.57 nicht fand.
- **Befund vorher** (`Fehlerbild.cs`, Streuung je Linie quer zur wahren Linie, Schulbuch-Blatt): Textzeilen und Blattkanten
  0,1–0,7 px, gezeichnete waagerechte nur 4 (alle am Fußende, nach Länge gewählt), senkrechte: zwei Würfelkanten aus den
  Zeichnungen 12–13 px daneben (Schrägen bis 19° erlaubt, an Ecken mit der Diagonalen verbunden), Balken und grüne Box
  gar nicht (keine dünnen dunklen Striche), Karoraster nicht (hellgrau auf Grün unter der Tintenschwelle).
- **Umbau in `LineFinder`:**
  - `ThinDark`: schwache Striche = Schließen (Max/Min-Filter) minus Bild über 4 σ Rauschen (mind. 0,025), nur im Innern
    des Blatts (1,5 Buchstabenhöhen vom Rand: Schatten, Heftrücken, Kantensaum gaben sonst parallele Falschlinien — DocUNet
    1_1 kippte das Modell). `RuledLines` bekommt dazu die echte Tinte: Breite und Mitte eines Stücks aus seinem Tintenkern,
    sonst gilt ein dunkler Strich samt Saum als zu dick (das Arbeitsblatt verlor so seine Kastenränder).
  - Spuren: Verbinden nur bei gleicher Steigung (±0,15), `Smooth` (Sehne unter 14°, Parabelrest ≤ 2,5 px), `Spread`:
    längste zuerst, dann die am weitesten entfernte (Karoraster gäbe sonst 8 Nachbarn), bis 8 je Richtung, Mindestabstand
    0,6 Buchstabenhöhen (1,5 warf beim Arbeitsblatt den doppelten Kastenrand weg).
  - `BoxEdges` (neue Quelle `FoundLineSource.Box`, Status „Flächenkanten“): Abstand zur örtlichen Papierfarbe je Kanal
    (weit geglättet nur über papierähnliche Pixel — ein dunkler Balken zog die Schätzung sonst zu sich, und das Papier galt
    als Fläche), buchstabengroße und dünne Tinte ausgeschlossen (fette Überschriften verschmolzen sonst mit dem Balken),
    Löcher gefüllt, Füllung im Rahmen der Schrift (schräg liegt ein Balken in einem zu großen Bildachsen-Rechteck), Kanten
    wie beim Blattrand über `EdgesOf` auf dem Abstandsbild (Hellgrün neben Weiß ist in der Helligkeit kein Sprung), mit
    Mindestsprung 0,04. `Refine` behandelt `Box` wie `Edge`.
  - Textränder: Toleranz 0,4 statt 0,6 Buchstabenhöhen.
- **`Dewarp`:** Seitenverhältnis nur, wenn die senkrechten Linien 60 % der Höhe und die waagerechten 60 % der Breite
  überspannen (acht kurze Rasterstriche im Kasten sagten sonst 1,314 statt DIN). `DewarpSpec.GridOnly` (nur Gitter) und
  `Dewarp.LineErrors` (Modellrest je Linie) für Werkzeuge und einen späteren zweiten Durchgang.
- **Messung** (echter Fehler gegen den Generator, Mittel/max px): Schulbuch-Blatt 0,4/4,5 → 0,5/2,8 · Schulbuch-Doppelseite 2,0 →
  1,4 · Schulbuch wellig 6,7 → 5,9 · Arbeitsblatt 2,0 → 1,9 · Arbeitsblatt-Doppelseite 1,1 → 1,9 (schlechter; mit 6 statt 8 Linien
  je Richtung sogar 6,6 — die Auswahl ist dort empfindlich). 130 echte DocUNet-Fotos: in der Stichprobe 3 besser, 6
  gleich, keins schlechter; die schweren Fälle (Bon in der Hand, Heftrücken) scheitern in beiden Fassungen am Blattmodell.
- **Zweiter Durchgang** (Linien im Ergebnis erneut suchen, nur Gitter nachziehen): auf dem Generator ±0,1 px, beim
  zerknitterten Faltblatt 60_1 sichtbar geradere Ränder. Nur im Werkzeug (`Stapel.neu.cs`, `ZWEITER=1`), nicht in der App.
- **Verworfen am selben Tag:** KI-Modelle UVDoc, Flattener (13–25 px direkt), SyntheticDoc (13 px direkt auf
  Arbeitsblättern, aber klar besser als wir bei Bon in der Hand und Knitter — ONNX müsste selbst gebaut und gehostet
  werden, Export-Skript außerhalb des Projekts) und DvD (AGPL, ~800 MB, kein ONNX). Entschieden: keine KI.
- **Werkzeuge** (außerhalb des Projekts, `<testordner>/werkzeuge/`): `vergleich-alle.sh` (alt gegen
  neu mit echtem Fehler), `stapel/` (viele Bilder in einem Prozess, 0.5.57 aus einem `git worktree`), `ki/` (KI-Modelle),
  `raster/`, `vergleich/`. Jedes Werkzeug braucht einen eigenen `ArtifactsPath`, sonst überschreiben sie sich gegenseitig.

## 52. „KI begradigen“ mit SyntheticDoc (0.5.59 beta, erst einmal nur lokal)

- **Neu in:** 0.5.59 beta (12.10.2026), nach dem Test entschieden: SyntheticDoc (ECCV 2026, Nachfolger von
  UVDoc vom selben Autor, 8,45 Mio. Parameter) als **eigene Option** neben „Gewölbtes Blatt“ — eigenes Symbol in der Vorschau,
  beide Symbole in einem Rahmen, weil es zwei Begradigungen derselben Stufe sind. Andere Modelle (UVDoc, Flattener, DvD)
  bleiben verworfen (#51).
- **Modell:** Beim Autor gibt es nur den PyTorch-Checkpoint (`highres_121x177.ckpt`, 97 MB, davon Optimierer). Die ONNX-Datei
  (31 MB) baut `werkzeuge/ki/export_syntheticdoc.py` (außerhalb des Projekts, Python über `uv`, Torch CPU): nur der Ausgang
  `bm_map` (1 × 2 × 121 × 177), Eingabe 1 × 3 × 1440 × 1024 RGB, normalisiert (x − 0,5) / 0,5, Opset 17. Die 31 × 45-Fassung
  ist durchweg schlechter. **Kein Download-Ziel:** im Katalog steht eine leere Adresse, die Datei liegt von Hand unter
  `KI-Modelle/syntheticdoc/syntheticdoc_121x177.onnx` (Programmordner oder `%LOCALAPPDATA%\ImageConverter\KI-Modelle`);
  `AiModelItem.ShowDownload` blendet den Knopf ohne Adresse aus. Hosten (Git-Release oder Hugging Face) ist offen.
- **Rechnung (`AiDewarp`):** Bild verkleinert auf 1600 px, Verkleinern aufs Modellmaß mit Flächenmittel (wie verbreitete
  Implementierungen mit Vorfilter — bilinear ohne Filter lag daneben); zwei Läufe, der zweite auf dem Ausschnitt um das gefundene Blatt (+ 4 %);
  Gitterwerte mit align_corners = True (±1 = Mitten der äußersten Pixel des Ausschnitts — mit Pixelkanten gerechnet lag es
  um ein halbes Pixel daneben). Das Modell kennt kein Seitenverhältnis (es gibt in der Originalpipeline einfach das
  Eingabeformat zurück): wir nehmen 9 Gitterzeilen und 4 -spalten als Linien für unser Blattmodell → `PageAspect`, DIN;
  ersatzweise Bogenlängen des Gitters. Ergebnisbreite = längste Gitterzeile in Bildpixeln.
- **Rezept:** `DewarpSpec.Grid` (`DewarpGrid`, relativ, mit Gleichheit über die Werte für den Zwischenspeicher) — dann
  zählen keine Linien; `Dewarp.Solve` liefert daraus die `DewarpMap` (`Ai = true`). `GeometryRecipe.AiDewarpedInView` dreht das
  Gitter der (gedrehten/gespiegelten) Ansicht ins Pixelbild zurück: Knoten über `OrientPoint` auf dem Einheitsquadrat und
  `UnOrientPoint`, bei einer Vierteldrehung Nx/Ny und Breite/Höhe getauscht, Seitenverhältnis gestürzt (Test
  `AiDewarpTests`).
- **Oberfläche:** `StraightenWithAiCommand` (MainViewModel.Dewarp.cs): Ansicht `DewarpView` holen, Modell über
  `Ai.Sessions.Get`, Gitter rechnen, `CommitRecipeAsync` als ein Schritt („KI begradigt · 1234 × 1700 px · Seite 1 : 1,41
  (DIN)“); Symbol gedrückt, solange `CurrentRecipe.Dewarp.Grid` da ist (`AiStraightenActive`, nach jedem Umbau der
  Bearbeitungsliste gemeldet), zweiter Klick nimmt die Stufe heraus. Bearbeitungsliste: „KI begradigt · KI (SyntheticDoc)“.
  Fehlt das Modell, sagt die Fehlermeldung, wohin die Datei gehört.
- **Messung** (`werkzeuge/ki/Ki.cs`, echter Fehler gegen den Generator): Arbeitsblätter 13–18 px (Linienverfahren 0,4–2 px),
  Doppelseiten 31 px; echte Fotos: Bon in der Hand und zerknittertes Faltblatt sichtbar besser als das Linienverfahren,
  Fotobuch brauchbar. 1,6–1,8 s je Bild auf der CPU.

## 53. SyntheticDoc ohne Python: Checkpoint → ONNX in C#, Download vom Autor, schneller, Training im Projekt (0.5.61 beta)

- **Neu in:** 0.5.61 beta (13.10.2026). Ziel: das Bauen der ONNX-Datei im eigenen Quellcode, kein
  Hosting, unabhängig vom Original-Repository, selbst trainieren können, leicht wieder entfernbar. Beschreibung, Ablauf
  des Trainings und **Entfernen-Liste**: `docs/KI-BEGRADIGEN.md`.
- **Umwandler** (`ImageConverter.Core/Ai/SyntheticDoc/`): `TorchCheckpoint` (Zip + Pickle-Protokoll 2 — der Checkpoint
  nutzt nur OrderedDict, `_rebuild_tensor_v2`, Float-/LongStorage; Tensoren über Schritte zusammenhängend gelesen),
  `OnnxGraph` (Protobuf von Hand: ModelProto, Graph, Knoten, Initialisierer; ir 8, Opset 17), `SyntheticDocNet`
  (Netz nach `model.py`, BatchNorm gefaltet, gespiegeltes Polster als `Pad`+`Conv`, `Resize` linear `half_pixel` wie
  `align_corners=False`). Gegen den PyTorch-Export: größte Abweichung 4,8 · 10⁻⁷. **Falle:** die Methode hieß erst
  `Convert` und verdeckte `System.Convert` (CS0119) — heißt jetzt `ToOnnx`.
- **Falle Rechenzeit:** ONNX Runtime rechnet alle Knoten, auch wenn nur `bm_map` abgefragt wird — mit Schatten-Zweig
  1,2 s statt 0,6 s. Die App baut ohne (`shadow: false`); `tools/SyntheticDocUmwandeln.cs --schatten` baut mit.
- **Download:** Katalog lädt jetzt den Original-Checkpoint (`igl.ethz.ch/projects/SyntheticDoc/highres_121x177.ckpt`,
  97 MB, SHA-256 a9b69148…a91d, `MainFile` = der Checkpoint); `SyntheticDocModel.OnnxFor` baut `syntheticdoc.onnx`
  daneben beim ersten Gebrauch und neu, wenn der Checkpoint jünger ist (eigenes Training: Datei ersetzen). Die frühere
  Python-ONNX-Datei (feste Größe 1440 × 1024, `syntheticdoc_121x177.onnx`) wird nicht mehr benutzt — mit offener
  Größe braucht es einen neuen Dateinamen, sonst hätte die App die alte Datei mit fester Größe weiterbenutzt.
- **Schneller:** erster Lauf auf 720 × 512 (0,3 s, nur um das Blatt zu finden), zweiter auf 1440 × 1024 auf dem
  Ausschnitt; Ausschnitte und Verkleinern über Magick (`ResampleFilter.Bilinear` = Dreieck mit Vorfilter) aus dem
  vollen Bild statt der 1600-px-Fassung. 1,2–1,4 s je Bild statt 3,5–5 s.
- **Gemessen und verworfen:** Rand 2 % (wie im Training) statt 4 %, dritter Lauf, gespiegelt mitteln: ±1–3 px. Kombination
  „KI, dann unsere Linien im Ergebnis“: nur Gitter ±0,5 px, mit Blattmodell Schulbuch wellig 19,7 → 11,8, aber Schulbuch gewölbt
  13,2 → 16,2 und Arbeitsblatt-Doppelseite kaputt (192 px). Andere Modelle: D2Dewarp hat Gewichte (CC BY-NC-ND), aber DocUNet
  MS-SSIM 0,50 < SyntheticDoc 0,558; AADD weiter ohne Gewichte.
- **Training im Projekt:** `extern/SyntheticDoc/` (MIT, ohne `media/`), eigene Ergänzungen mit „ImageConverter:“
  gekennzeichnet (`IMAGECONVERTER.md`): `train.py --init-weights` (nur Gewichte als Start) und `--accelerator`,
  `generation/pack_shards.py` (gerenderte Beispiele → Zip-Pakete). Trainingsschritt auf dem Entwicklungsrechner (CPU):
  5,6 s je Bild in voller Auflösung → Nachtrainieren mit 20 000 Beispielen × 5 Epochen ≈ 6,5 Tage; auf einer
  NVIDIA-GPU geschätzt Stunden. Zum Trainieren braucht es nur flache Originale; die Verformung wird simuliert (ARCSim,
  nur nicht-kommerziell — für die private App in Ordnung), die Rückabbildung fällt dabei ab. Echte Fotos taugen nur zum Prüfen.

## 54. Start dauerte 3 s und mehr — ReadyToRun; SyntheticDoc fehlte im KI-Tab (0.5.63 beta)

- **Gemessen** (13.10.2026, zweite Instanz bis zum Fenster mit Titel): aus `published` in OneDrive 2,9–3,6 s, lokal
  2,3 s; der **erste** Start nach jedem Bau 6–13 s (Windows prüft die neue Datei, je größer, desto länger). Im Code
  nichts Schweres beim Start — die Zeit ging in das Entpacken der komprimierten Einzeldatei und das Übersetzen (JIT).
- **Varianten** (lokal, warm): heute 2,3 s / 51 MB · ohne Kompression 2,1 s / 109 MB · **ReadyToRun komprimiert
  1,2 s / 70 MB** · ReadyToRun ohne Kompression 0,9 s / 161 MB (erster Start 12,8 s). Genommen: `PublishReadyToRun`
  in `ImageConverter.Desktop.csproj` (Release, gilt auch für `publish.sh`). Danach aus `published` 1,0–1,3 s.
- **KI-Tab:** `AiViewModel.ModelGroups` kannte die Art `Dewarp` nicht — SyntheticDoc war nicht zu sehen und nicht zu
  laden, obwohl die Fehlermeldung von „KI begradigen“ dorthin verweist. Neue Gruppe „BEGRADIGEN“. Bei einer neuen
  `AiModelKind` immer auch eine Gruppe anlegen.

## 55. KI begradigen: Schatten entfernen; Feld „Gewölbtes Blatt“ im kleinen Fenster abgeschnitten (0.5.64 beta)

- **Schatten:** SyntheticDoc sagt eine Schattenkarte voraus, die App nutzte sie nicht. Jetzt rechnet der
  genaue Lauf sie mit (zweite Datei `syntheticdoc-schatten.onnx`, +0,55 s), sie kommt gerade gezogen (256 × 360 × RGB,
  `DewarpShading`) ins Rezept und wird in `DewarpMap.Render` herausgerechnet wie bei den Autoren (÷ Licht · Stärke +
  1 − Stärke, Stärke = min(1, 0,4 / Helligkeit)). Rechtsklick auf das KI-Symbol → „Schatten entfernen“, gemerkt in
  `AppSettings.AiRemoveShadows`; Umschalten ohne neuen KI-Lauf. Einzelheiten: `docs/KI-BEGRADIGEN.md`.
- **Falle:** `OnnxSessions.Get` schloss beim Öffnen einer Datei alle anderen großen Modelle — die zwei Dateien von
  SyntheticDoc hätten sich bei jedem Lauf gegenseitig geschlossen und neu geladen. Jetzt merkt es sich je Pfad das
  Modell und schließt nur andere Modelle.
- **Feld „Gewölbtes Blatt“:** eine feste Zeile mit sechs Knöpfen, Infotext (mindestens 200 px) und der Bedienhilfe
  darüber — über 1000 px breit, in kleinen Fenstern rechts abgeschnitten. Jetzt höchstens 560 px: Bedienhilfe hinter
  „?“, kurze Beschriftungen („Vorschlagen“, „Zeichnen“, „Graue weg“ …), kleine Knöpfe (`Button.compact`) in einem
  `WrapPanel`, das umbricht; seitlich 58 px frei für das Symbol „Bearbeitungen“. Geprüft bei kleinster Fenstergröße.
- **Werkzeug-Falle (PowerShell):** Variablen unterscheiden keine Groß-/Kleinschreibung — `$h` (Fenster) überschrieb
  den Parameter `$H` (Höhe) im Bildschirmfoto-Skript.

## 56. Dunst rechnete bei Tiefen/Lichtern und in der Größenschätzung neu; Korn feiner als ein Pixel, Härte (0.5.66 beta)

- **Frage:** Muss der Dunst neu gerechnet werden, wenn sich nur Spätere in der Kette ändern? Licht und
  Farbe, Schärfen, Körnung nutzten den Zwischenstand schon. Aber: Tiefen/Lichter (nach dem Dunst) steckten im selben
  Schlüssel (`PrepareKey`) — jeder Zug an Tiefen oder Lichtern rechnete alle Dunst-Durchläufe neu, ebenso „Maske
  zeigen“ und die Luminanz-Schwelle (Bereichskarten). Und die Größenschätzung rechnete nach **jeder** Änderung (auch
  Qualität, Format, Schärfen, Körnung) die ganze Kette zweimal ohne Zwischenspeicher, Abbruch erst zwischen den Proben.
- **Lösung:** `Adjust.Prepare` = `Dehazed` (Weißabgleich + Dunst, Schlüssel `Adjustments.DehazeKey`) → `Finish`
  (Tiefen/Lichter, Bereichskarten). Vorschau: eigene Stufe `_dehazedCache`. Schätzung: `LookCache` (skaliert +
  entrauscht → Dunst → Tiefen/Lichter → Licht und Farbe; Schärfen und Körnung jedes Mal), über
  `ImageExporter.Render(…, cache)`, dasselbe Ergebnis wie ohne (`LookCacheTests` vergleicht Pixel und Stufenzahl);
  ein `WorkPlan` nur mit dem Abbruch bricht jetzt auch zwischen den Dunst-Durchläufen ab.
- **Korn 0,1 px:** Bis 0,3 px wurde das Korn gar nicht weichgezeichnet — 0,25 px war schon weißes Rauschen
  (jedes Pixel für sich), ein längerer Regler allein hätte nichts geändert. Feiner als ein Pixel heißt deshalb: weißes
  Rauschen minus ein Teil seiner Gauß-Fassung (1 px), Anteil 0 bei 0,25 px bis 1 bei 0,1 px, Streuung analytisch auf 1
  (1 − 2a·g₀² + a²·(Σg²)²) — grobe Häufungen fallen weg, Nachbarn laufen gegeneinander. Regler −27 … 100
  (`GrainSettings.MinSize`), Anzeige unter 1 px mit zwei Stellen (0,25 statt „0,3“). Messen bleibt bei ≥ 0,25 px.
- **Härte:** tanh(k · Korn), k = 4 · Härte/100, Streuung zurück auf 1 — aus weichen Gauß-Tupfen werden scharf
  begrenzte Körner. Auf feines, grobes und Farbkorn, nicht auf die Klumpen. 0 = wie bisher.

## 57. Mehrere Tooltips gleichzeitig offen beim Ziehen eines Reglers (0.5.67 beta)

- **Fehlerbild (beim Benutzen bemerkt):** Regler mit gedrückter linker Taste ziehen und dabei nach unten auf den nächsten rutschen —
  beide Tooltips offen. Avalonia öffnet Tooltips auch bei gedrückter Taste und schließt den alten nicht, solange der
  Regler den Zeiger festhält.
- **Lösung (`App.TooltipsOnlyWhenIdle`, für alle Fenster):** Klassen-Handler auf `TopLevel` (Tunnel, auch behandelte
  Ereignisse) merken, ob eine Maustaste gedrückt ist; ein Druck schließt den offenen Tooltip. `ToolTip.ToolTipOpening`
  wird bei gedrückter Taste abgebrochen, öffnet einer, schließt der vorige — höchstens einer offen. Nach dem Loslassen
  kommt der Tooltip erst wieder beim nächsten Element (Avalonia startet die Wartezeit nur beim Hineinfahren).
- **Geprüft** am Fenster (Bildschirmfotos): Darüberfahren öffnet, gedrückt ziehen über zwei Regler öffnet keinen,
  danach öffnet der nächste Regler normal.

## 58. Gewölbtes Blatt: Linie blieb nach Esc aktiv, Esc warf aus dem Werkzeug, Abwählen statt Weiterzeichnen; Infozeile blieb stehen (0.5.68 beta)

- **Fehlerbilder (beim Benutzen bemerkt):** Nach Esc blieb die zuletzt gezeichnete Linie markiert, und „Zeichnen“ machte an ihr weiter
  (Ursache: Esc beendete nur das Zeichnen, `_warpSel` blieb, und das Einschalten machte eine markierte Linie zur aktiven —
  das Verlängern aus #50). Mehrmals Esc verließ das Werkzeug (`WarpLines = null`) — alle Linien weg. Ein Klick auf einen
  Vorschlag wählte ihn ab (grau), statt etwas Nützliches zu tun; „Vorschlagen“ verwarf angepasste Vorschläge, die nur per
  Rechtsklick oder Pfeiltasten geändert waren.
- **Neu:** Esc beendet das Zeichnen und hebt die Markierung auf, verlässt das Werkzeug nie (nur das Symbol oben). „Zeichnen“
  (Knopf, N) beginnt immer eine neue Linie. Klick auf eine Linie oder einen Punkt ohne Ziehen (`BeginDrawingOn`) schaltet
  das Zeichnen ein und lässt sie am näheren Ende weiterwachsen; Ziehen erst ab 3 px (`WarpDragThreshold`). Kein
  `Enabled` mehr in `WarpLineShape` — kein Grau, Knopf „Graue weg“ entfallen. `ChangeWarpLine` macht jeden geänderten
  Vorschlag zur eigenen Linie (Punkte oder Richtung). „Vorschlagen“: unpassende Vorschläge (`Dewarp.RejectOutliers`)
  werden weggelassen statt abgewählt; Vorschläge, die auf einer eigenen Linie liegen (`WarpLineShape.Overlaps`, 60 % der
  Punkte innerhalb max(6 px, 0,6 % der langen Seite), unabhängig von der Richtung), kommen nicht noch einmal.
- **Nebenbei gefunden:** Die Infozeile („2 Linien · Ergebnis …“) blieb ab der zweiten Änderung stehen:
  `using var cts = _dewarpInfoCts = new …` entsorgte das Signal, der nächste Aufruf rief `Cancel()` darauf auf → Ausnahme
  im Hintergrund (fire-and-forget), die Zeile wurde nie mehr neu. **Nicht tun:** ein Feld-CTS mit `using` anlegen, das
  von außen abgebrochen wird — ohne Dispose oder nach Gebrauch auf null setzen (wie `AiViewModel._previewCts`).
- **Meldung unten:** stand in einem waagerechten StackPanel (unendlich Platz, kein Umbruch) und lief unter „Ziel“ und die
  Knöpfe — jetzt Grid mit Umbruch, höchstens drei Zeilen, ganzer Text als Tooltip.
- **Geprüft** am Fenster: zwei Linien, Esc, neue Linie getrennt; 4× Esc, Werkzeug bleibt; Klick auf Linie/Vorschlag
  zeichnet weiter, Vorschlag wird durchgezogen; Rechtsklick-geänderter Vorschlag bleibt, „2 Vorschläge lagen auf eigenen
  Linien“. `WarpLineShapeTests`.

## 59. Gewölbtes Blatt: nach „Gerade ziehen“ justieren statt Rückgängig (0.5.69 beta)

- **Ziel:** die verwendeten Linien nach dem Geradeziehen nacharbeiten können — nicht über Rückgängig
  (das bleibt ein gewöhnlicher Schritt), sondern im Werkzeug.
- **Umsetzung:** `ApplyDewarpAsync` schließt das Werkzeug nicht mehr: `DewarpShowsResult` = Ergebnis zeigen
  (`ToolView` = alle Stufen), unten Info (`DescribeDewarp`) und „Justieren“ (`AdjustDewarpCommand` → Original mit den
  Linien aus dem Rezept, `EnterDewarpViewAsync`). Das Symbol öffnet immer beim Justieren (`OnDewarpToolChanged` setzt
  `DewarpShowsResult` zurück), ein Punkt am Symbol (`HasAppliedDewarpLines`, nur Linien, nicht KI) zeigt, dass Linien im
  Bild stecken; Stift an der Zeile „Gerade gezogen“ in „Bearbeitungen“ (`EditRow.Edit` = `EditDewarpLinesCommand`).
- **Falle:** `CommitRecipeAsync` → `ShowCurrentAsync` → `ApplySourceSize` schließt das Werkzeug („die Linien gelten nur
  für den Stand davor“) — beim eigenen Übernehmen per `_keepDewarpTool` übersprungen. Reihenfolge beim Umschalten:
  erst `DewarpShowsResult = true`, dann `DewarpLines = null`, sonst schließt `OnDewarpLinesChanged` das Werkzeug.
- **Geprüft** am Fenster: Vorschlagen → Gerade ziehen (Ergebnis, „Justieren“, Punkt) → Justieren (Original mit den
  Linien) → Symbol verlässt → Symbol öffnet direkt beim Justieren → Stift in „Bearbeitungen“ ebenso.

## 60. 16 Bit je Kanal: wirkte scheinbar nicht; jetzt Empfehlung und automatisch an (0.5.71 beta)

- **Beobachtung:** Der Haken änderte die Dateigröße nicht. Gemessen (PNG, `Bild(2).jpg`): unbearbeitet 0,86 MB
  mit und ohne — der PNG-Kodierer speichert 8-Bit-Inhalt ohne Rechnung verlustfrei mit 8 Bit, die 16 Bit trügen nichts.
  Helligkeit +10: 1,22 → 2,37 MB, verkleinert 70 %: 0,61 → 1,96 MB; die Schätzung traf jedes Mal die echte Datei.
  Quellen mit mehr als 8 Bit werden ohnehin immer mit 16 Bit gespeichert.
- **Ziel:** automatisch an, wenn es Treppen beim Weiterbearbeiten vermeidet. In der Datei selbst verhindert schon das
  Dither beim Runden auf 8 Bit sichtbare Stufen; es geht um kräftig gespreizte Tonwerte. Regel `Adjustments.SpreadsTones`:
  Dunst ≥ 20, |Kontrast|, |Tiefen|, |Lichter| ≥ 25, |Helligkeit| ≥ 30, Luminanz/Maske ≥ 20, |Luminanz Gesamt| ≥ 25.
- **Verhalten:** Nach jeder Änderung einer Einstellung über der Schwelle setzt die App den Haken (`OnSettingChanged` →
  `TickHighBitDepthIfRecommended`), auch wenn er von Hand heraus war — Grundsatz: lieber an als vergessen; herausnehmen geht
  jederzeit. Fällt die Empfehlung weg, nimmt sie nur einen selbst gesetzten wieder heraus. Still (`SuppressHistory`):
  Rückgängig des Reglers nimmt den Haken mit. Daneben orange „empfohlen“ (`RecommendBrush`), Tooltip um „etwa doppelt
  so groß“ und „wirkt nur bei Rechnung“ erweitert.
- **Nicht tun:** das Setzen an `RequestPreview` hängen — die läuft auch beim Laden, Zoomen usw.; dann käme der Haken nach
  dem Herausnehmen ohne Zutun zurück. Nur an echte Änderungen von Einstellungen.
- **Test:** `HighBitDepthTests`. Standardformat seit 0.5.70 PNG (vorher WebP).

- **Meilenstein 0.5.72 (13.10.2026):** Stand 0.5.71 beta — Linienfindung (#51), „KI begradigen“ mit SyntheticDoc ohne
  Python, Schatten entfernen, Update-Prüfung (#52–#55), Start mit ReadyToRun (#54), Dunst nur noch neu, wenn nötig, und
  Größenschätzung mit Zwischenspeicher, Korn bis 0,1 px und „Härte“ (#56), Tooltips nur ohne gedrückte Maustaste (#57),
  Gewölbtes Blatt: Esc, Weiterzeichnen, kein Abwählen, Justieren nach „Gerade ziehen“ (#58, #59), Standardformat PNG,
  16 Bit automatisch bei kräftiger Bearbeitung (#60) — als Meilenstein abgenommen. Tag `v0.5.72`; schlanke
  Sicherung `../ImageConverter-0.5.72-Sicherung.zip` (Kopie in `published/`), mit `.git` samt Hooks, der lokalen Anweisungsdatei und
  `KI-Modelle/syntheticdoc/` (Checkpoint, ARCSim), ohne ONNX-Dateien, `TestBilder/`, `bin/`, `obj/`, `published/`.

## 61. Upscaling mit KI: Gruppe unter „Größe“, PiSA-SR ohne Python (0.5.76 beta)

- **Ziel:** Vergrößern auf dem Stand der Technik, lokal und so, dass das Original erkennbar bleibt; drei Stufen
  (x4v3 · UltraSharpV2 · PiSA-SR), Knopf statt Rechnen bei jeder Änderung, Fortschritt mit Restzeit, fertige Kacheln
  sofort sichtbar, Vorher/Nachher und richtig hineinzoomen — auch schon während der Rechnung. Konzept `KONZEPT.md` §1 N,
  Doku `docs/KI-UPSCALING.md` (mit Liste zum Entfernen).
- **PiSA-SR nachgebaut** (`PiSaSrNet`): drei ONNX-Teile aus SD 2.1 + LoRA, gegen PyTorch höchstens 1,5 · 10⁻⁵ daneben.
  Fallen: (1) Im Modus „Standard“ sind pix *und* sem eingerechnet (`set_weights_and_activate_adapters` mit allen drei
  Adaptern, α/r = 8/4 = 2). (2) UNet über 2 GB → Gewichte ab 4 KB gleich beim Anlegen in `.data` (Protobuf-Grenze),
  64 Byte ausgerichtet. (3) Aufmerksamkeit als MatMul + Softmax hält 5 × N² Werte: Latentkacheln 64 (wie trainiert), nicht
  96 wie im Original (bei 96 wären es 1,7 GB je Schicht). (4) Der Decoder kostet am meisten (60 % der Zeit), nicht das UNet.
- **Kachelränder:** Gewichte, die sich überall zu 1 ergänzen (`TileAxis`), statt Summe und Gewicht in voller Größe —
  direkt ins 16-Bit-Ergebnis addiert. Treue (Rückprojektion) braucht 16 Quellpixel Rand: während der Rechnung ist das
  Roh-Ergebnis daneben noch leer → helle Linien an den Kachelgrenzen der Prüfansicht (die Datei war sauber).
  Abhilfe: `ComposeRegion(known:)` begrenzt den Rand auf die fertige Fläche, nach dem Ende wird die Ansicht einmal ganz
  neu gesetzt.
- **Fortschritt:** `Progress<T>` ohne Synchronisationskontext meldet über den Threadpool, also ungeordnet — in Core für
  Teilschritte `PiSaSrNet.Part` (direkt weitergereicht).
- **Nicht tun:** in der Oberfläche eine Eigenschaft wie eine Klasse aus Core nennen (`Upscalers` → `UpscaleOptions`);
  PiSA-SR als fehlend melden, nur weil der Text-Encoder fehlt — die leere Beschreibung reicht (`PiSaSrModel.Find`).
- **Geprüft:** `UpscaleTests` (13), Undo der drei Einstellungen; Prüfstand ohne Fenster (Avalonia headless, außerhalb des
  Projekts): Bild öffnen → ×4 → „KI schnell“ (Kacheln live, Prüfansicht 2000 × 1200, Vorher/Nachher, Treue neu) →
  Speichern ohne Rückfrage → „KI mittel“ mit Rückfrage und Ausschnitt → Speichern fragt → PiSA-SR mit Umwandeln beim
  ersten Mal. Am Fenster nicht geklickt (der Rechner war gerade in anderer Benutzung).

## 62. Gruppe „Größe“ neu: Verfahren je Richtung, „Skalieren“, DPI über die Einheit (0.5.77 beta)

- **Ziel:** Der Upscaler soll nichts im KI-Tab voraussetzen; alles zur Größe in eine Gruppe: Einheit und
  Formate, Maße mit Kette, DPI (nur das Feld), eine Liste „Verfahren“ (beim Verkleinern nur Filter dafür, beim Vergrößern
  oben die Filter inkl. Lanczos und Spline, unter einer Linie „KI-Scaler“), Treue/Details, Knopf „Skalieren“ auch für die
  Filter (vorher sah man eine reine Pixeländerung in der 2048-px-Vorschau nicht), Druckgröße. Weg: „Nicht vergrößern“,
  DPI-Regler und Radioknöpfe, Prüfansicht als Schalter, Größe (2×/4×) im KI-Tab.
- **DPI:** die Einheit entscheidet — Pixel: DPI ändert nur die Druckgröße (Pixel bleiben, früher „Nur Metadaten“); mm: die
  Druckgröße bleibt, die Pixel folgen. `DpiMetadataOnly` ist jetzt `!IsMillimeter`, nicht mehr im Einstellungsstand.
- **Falle (ComboBox):** Die Liste je Richtung auszutauschen (`ItemsSource` neu) setzt die Auswahl auf null; danach blieb das
  Feld leer, obwohl im ViewModel Lanczos galt — auch mit erneutem PropertyChanged. Lösung: feste Liste je ViewModel,
  Einträge per `IsOffered` ausblenden (`ComboBoxItem.IsVisible`), Überschrift mit `IsEnabled = false`.
- **Speichern:** Filter und KI-Wahl getrennt im Stand (`SelectedFilter`, `Upscaler`); die KI-Wahl bleibt beim
  Verkleinern erhalten. Ein Filter, den die neue Richtung nicht anbietet (Box beim Vergrößern), wird zu Lanczos.
- **Ansicht in voller Größe:** „Skalieren“ zeigt das Ergebnis (Filter: Zielgröße bis 64 MP, Vorher = Bild selbst; KI wie
  #61); jede andere Einstellung (alles aus `TrackedSettings` außer Treue/Details) führt zur normalen Vorschau zurück, erneut
  „Skalieren“ zeigt ein schon gerechnetes KI-Ergebnis ohne neue Rechnung.
- **Geprüft:** alle Tests; Prüfstand ohne Fenster (Liste je Richtung, Box → Lanczos, Skalieren Filter klein/groß, KI mit
  Kacheln, Rückkehr nach Helligkeit, erneut Skalieren 1,4 s, KI-Wahl gemerkt, Speichern, DPI bei Pixel und mm) und die
  Oberfläche headless gerendert (Gruppe, aufgeklappte Liste mit Trennlinie). Am echten Fenster nicht geklickt.

## 63. KI auf der Grafikkarte: DirectML unter Windows, automatisch (0.5.79 beta)

- **Ziel:** AMD- und NVIDIA-Grafikkarten nutzen, ohne Schalter — ist eine da, wird sie genommen.
  Was noch fehlt (Linux mit der eigenen AMD-Karte des Debian-Rechners, NVIDIA unter Linux, fp16, größere Kacheln): `docs/KI-GRAFIKKARTE.md`.
- **Umsetzung:** Paket `Microsoft.ML.OnnxRuntime.DirectML` für Windows (nach Zielplattform in `ImageConverter.Core.csproj`),
  `OnnxSessions` wählt die erste vorhandene Anbindung (DirectML, MIGraphX, ROCm, CUDA, WebGPU) und fällt beim Öffnen auf
  die CPU zurück (`GpuProblem`); Anzeige in Einstellungen › KI-Modelle. Zeitschätzung getrennt für CPU und Grafikkarte.
- **Fallen:** (1) DirectML gibt es nur bis 1.24.4 — die Programmschnittstelle muss zur nativen Laufzeit passen, deshalb
  überall 1.24.4 statt 1.30 (sonst findet die Anbindung ihre API-Fassung nicht). (2) `DirectML.dll` kopiert das Paket nur bei
  fester x64-Plattform; ohne sie nähme Windows die zu alte aus System32 — von Hand kopiert und vor `onnxruntime.dll` geladen.
  (3) DirectML braucht `EnableMemoryPattern = false` und Ausführung der Reihe nach.
- **Gemessen** (Laptop-Prozessor mit 8 Kernen, eingebaute Grafik, gemeinsamer Speicher; 500 × 300 → 2000 × 1200): x4v3 3,2 → 2,0 s,
  UltraSharpV2 120 → 80 s, PiSA-SR 355 → 137 s, Ergebnis jeweils gleich (PSNR identisch). Eine eingebaute Grafik teilt sich
  den langsamen Arbeitsspeicher mit der CPU — mehr als Faktor 2–3 ist da nicht drin; eigene Karten sind viel schneller.

## 64. Halbe Genauigkeit auf der Grafikkarte (0.5.81 beta)

- **Frage:** auswählbar? Entschieden: nein, automatisch — Grafikkarte fp16, CPU fp32.
- **Falle:** Normierungen in fp16 (Mittelwert/Streuung über viele Werte) und Softmax laufen über — dort vorher nach fp32
  wandeln, danach zurück. Konstanten in Mul/Add müssen den Typ des Graphen haben (`Net.Const`), Resize-Skalen und die
  Skalen der InstanceNormalization bleiben fp32.
- **Gemessen:** PiSA-SR 137 → 97 s auf der eingebauten Grafik, Ergebnis gegen fp32 53 dB (im Mittel 0,2 Stufen).

## 65. PiSA-SR: Kacheln erst am Ende sichtbar; Grafikkarte/CPU nicht zu sehen (0.5.83 beta)

- **Beim Benutzen bemerkt:** bei PiSA-SR keine Kacheln, und nicht erkennbar, ob Grafikkarte oder CPU rechnet.
- **Ursache:** PiSA-SR lief in drei Durchgängen über das ganze Bild (Encoder, UNet, Decoder) — fertige Bildteile gab es erst
  im letzten. Jetzt streifenweise: je Zeile Decoder-Kacheln nur so viel Encoder und UNet, wie die Zeilen darüber brauchen
  (eine Latentzeile ist fertig, wenn alle Kacheln mit Anfang davor gerechnet sind). Ergebnis bitgleich (0 Stufen
  Unterschied), Kacheln über die ganze Rechnung verteilt.
- **Anzeige:** Fortschritt „Upscaling auf der Grafikkarte · … / auf der CPU · …“, in der Gruppe „KI rechnet auf der
  Grafikkarte (DirectML).“ (`ComputeDeviceText`).
- **Zeitangaben** kommen nicht von der KI: vorab Schätzung (gemessene Werte je Megapixel, nach jedem Lauf an diesen Rechner
  angepasst, nur bis zum Schließen), während der Rechnung aus dem Fortschritt.

## 66. Während des Upscalings weiterbearbeitet (0.5.84 beta)

- **Beim Benutzen bemerkt:** Man konnte während der Rechnung weiter einstellen. Jetzt gesperrt (`IsIdle` = !`IsUpscaling`):
  Kopf- und Fußleiste, Einstellungen, Drehen/Entzerren/Gewölbtes Blatt/KI begradigen, Rahmen aufziehen (`SelectionActive`),
  Rückgängig, Bildwechsel, Speichern, Drucken — auch die Tastenkürzel (CanExecute). Frei: Zoom, Verschieben, Vorher/Nachher,
  Abbrechen. „Zurücksetzen“ als Symbol ↺, sonst war „Skalieren (≈ 2 min)“ abgeschnitten.

## 67. Absturz bei „Gesichter“ nach DirectML; weggeschnittene Gesichter mitgezählt (0.5.85 beta)

- **Beim Benutzen bemerkt:** Familienfoto auf ein Gesicht zugeschnitten, RestoreFormer++ — Meldung „2 Gesichter gefunden“, Ergebnis
  deutlich schlechter, danach Absturz. Ereignisanzeige: Zugriffsverletzung in `InferenceSession.Run` im Gesichtsbereichsmodell
  (BiSeNet) auf DirectML — ein Speicherfehler der Laufzeit, den .NET nicht abfangen kann.
- **Abhilfe:** Grafikkarte nur für Modelle, die dort geprüft sind (`AiModel.Gpu`: x4v3, UltraSharpV2, PiSA-SR); Gesichter,
  Entfernen und KI begradigen wieder auf der CPU. Allein nachgestellt lief BiSeNet auf DirectML — der Fehler tritt erst im
  Zusammenspiel auf, deshalb lieber nicht freigeben, bevor jedes Modell einzeln geprüft ist.
- **Zweites Problem:** Die KI im KI-Tab bekommt das Pixelbild ohne Zuschnitt (nur gedreht/gespiegelt) — die Gesichtserkennung
  fand auch Gesichter außerhalb. Jetzt nur Gesichter, deren Mitte im angezeigten Bild liegt (`VisibleFaces`: Mitte über
  Drehen zurück ins Pixelbild, mit dem Rezept ins angezeigte Bild). Geprüft am selben Foto: „1 Gesicht gefunden“, Ergebnis
  klarer als vorher, kein Absturz.

## 68. Über 4× nur ein KI-Durchgang (0.5.87 beta)

- **Beim Benutzen bemerkt:** Ausschnitt 300 px auf 4000 px — die KI rechnete nur ×4, die restlichen 3,3× machte Lanczos,
  das Ergebnis war weich. Dazu vorgesehen: Meldung mit voraussichtlicher Dauer.
- **Test (docs/KI-UPSCALING.md):** erst Lanczos, dann KI ist am schlechtesten (die KI hält die Unschärfe für gewollt);
  zweimal KI am schärfsten. Eingebaut: zwei Durchgänge, das Zwischenbild vorher auf ein Viertel des Ziels verkleinert
  (genauso scharf, schneller).
- **Fallstricke:** Das Ergebnis gehört jetzt auch zur Zielgröße (Basis des zweiten Durchgangs steht im `UpscaleKey`) —
  andere Maße heißt neu rechnen. Die Prüfansicht misst an der Basis des letzten Durchgangs, nicht am Bild (`ToBase` für
  den Ausschnitt). Lange Antworten der Rückfrage wurden abgeschnitten — `ChoiceWindow` bricht jetzt um.

## 69. Absturz bei Gesichtern war die Speicherbereinigung, nicht die Grafikkarte (0.5.89 beta)

- **Beim Benutzen bemerkt:** Familienfoto, mehrere Gesichtsmodelle nacheinander — öfter Absturz, auch nach 0.5.85 (dort
  auf die CPU verlegt). Ereignisanzeige: wieder Zugriffsverletzung in `InferenceSession.Run` aus `OnnxFaceParser.Parse`.
- **Ursache:** `session.Run(new RunOptions(), …)` — die Laufoptionen hatten außer dem Aufruf keinen Halter. Im Release-Bau
  darf die Speicherbereinigung sie freigeben, sobald ihr Zeiger übergeben ist; ihr Finalizer gibt die nativen Optionen frei,
  während ONNX noch rechnet. Nachgestellt (`gc-probe`: Schleife + ständig GC): alter Code nach ~60 Durchläufen 0xC0000005,
  neuer 400 Durchläufe ohne Absturz. Im Debug-Bau tritt es nicht auf (Variablen leben bis zum Methodenende).
- **Regel:** `RunOptions` immer mit `using var` anlegen (oder `OnnxSessions.Run`); nie als Temporärobjekt im Aufruf.
  Vermutlich war auch der Absturz aus #67 dieser — Gesichter könnten wieder auf die Grafikkarte, erst nach eigenem Test.
- **Dazu:** Regler „Natürlichkeit“ (CodeFormer) rechnet nicht mehr von selbst neu, erst „KI berechnen“ (dann mit denselben
  Gesichtern, schneller). Eigenes Log `ImageConverter.log` neben dem Programm (`AppLog`): Abstürze vom letzten Mal mit der
  letzten Tätigkeit und den Einträgen der Ereignisanzeige (über wevtutil, ANSI-Codepage), unbehandelte Fehler.

## 70. Vorschau beschleunigen: messen, nicht raten (0.5.91–0.5.95 beta)

- **Anlass:** Regler reagierten verzögert. Ziel: Berechnungen auf die Grafikkarte; Ergebnis muss gleich bleiben,
  jeder Schritt ein Commit. Messung und Ergebnis: docs/TEMPO.md.
- **Messfalle:** Der Laptop taktet unter Dauerlast herunter — eine Messung „vorher“ und eine spätere „nachher“ zeigte
  Verbesserungen und Verschlechterungen bei Stufen, die sich nicht geändert hatten. Nur abwechselnd messen (alter Stand
  im Arbeitsbaum `<testordner>/alt`, `gleich-probe/ab.sh`), bester von mehreren Läufen.
- **Gleichheit:** Referenz der CPU-Ergebnisse speichern, jede Fassung dagegen vergleichen. CPU-Umbauten bitgleich halten
  (gleiche Reihenfolge der Additionen je Spalte/Zeile). Grafikkarte: nie bitgleich; winzige Unterschiede kippen an
  einzelnen Pixeln Schwellen (Entstufen) — das ist normal, nicht ein Fehler im Kernel.
- **Grafikkarte im Prozessor:** gut für viel Rechnung je Pixel (Non-Local Means ×3,4), schlecht für laufende Summen
  (Kastenfilter, Guided Filter: langsamer als die CPU). Kopieren hin und zurück ≈ 30 ms je 3 MP — kleine Stufen lohnen nicht.
- **Tests:** Grafikkarte nie global abschalten — parallel laufende Tests rechnen dann einmal mit, einmal ohne und finden
  „Abweichungen“. `GpuFilters.CpuOnly()` gilt nur für den eigenen Ablauf (AsyncLocal).
- **ILGPU:** keine statischen Tabellen im Kernel (hochladen), kein Cbrt (Potenz ⅓ + Newton), Einzeldatei-Veröffentlichung
  geht. Kernel-Übersetzung beim ersten Gebrauch ≈ 3 s — `WarmUpAsync` beim Start.

## 71. Entfernen: Vorher/Nachher-Linie ließ sich nicht ziehen, Markierung erschien wieder (0.5.96 beta)

- **Beim Benutzen bemerkt:** Im Tab „Entfernen“ ließ sich die Trennlinie von Vorher/Nachher nicht ziehen (die Maus malt),
  und die roten Markierungen standen nach dem letzten Versuch wieder da, obwohl das Markierte entfernt war.
- **Ursache:** In `CropView.OnPointerPressed` kam der Pinsel (und die Pipette) vor der Trennlinie. Der Versuch, sie zu
  ziehen, malte einen Strich — und ein neuer Strich blendet die ganze Markierung wieder ein (`StrokesApplied = false`).
- **Abhilfe:** Die Trennlinie geht vor Pinsel und Pipette, auch beim Mauszeiger (kein Pinselkreis über der Linie).
  Geprüft ohne Fenster mit simulierter Maus (`linie-probe`): Linie wandert, kein Strich; daneben malt der Pinsel.

## 72. Anfällige Fassung von System.Security.Cryptography.Pkcs über PDFsharp (0.5.98 beta)

- **Entdeckt in:** 0.5.96 beta (18.10.2026) als Warnung NU1902/NU1903 beim Bauen; **behoben in:** 0.5.98 beta.
- **Was:** PDFsharp 6.2.4 (Drucken, „Als PDF speichern“) zieht `System.Security.Cryptography.Pkcs` 8.0.1 nach. Dafür gibt
  es zwei Hinweise auf Denial of Service (CVE-2026-84008, CVE-2026-70162; behoben in 8.0.2, 9.0.21, 10.0.13). Auch
  PDFsharp 6.5.0 verlangt noch 8.0.1 — ein Update von PDFsharp hilft also nicht.
- **Wie behoben:** Fassung 10.0.13 zentral festgelegt (`Directory.Packages.props`) und in `ImageConverter.Core.csproj`
  direkt eingebunden; NuGet nimmt dann die höhere statt der aus PDFsharp.
- **Nicht tun:** den Eintrag entfernen, solange PDFsharp eine anfällige Fassung verlangt (`dotnet nuget why
  ImageConverter.sln System.Security.Cryptography.Pkcs`).
- **Nachweis:** `dotnet list ImageConverter.sln package --vulnerable --include-transitive` meldet nichts mehr; alle
  Tests grün (u. a. `PrintDocumentTests`).

## 73. Upscaler-Zeitschätzung nach jedem Start wieder mit den Werten des Laptops (0.5.104 beta)

- **Entdeckt in:** 0.5.103 beta (18.10.2026), beim Benutzen auf dem Debian-Rechner: die Schätzung zeigte für PiSA-SR ×4 34 Minuten;
  **behoben in:** 0.5.104 beta.
- **Was:** Die Schätzung („Skalieren (≈ …)“) rechnet mit festen Sekunden je Megapixel, gemessen auf dem Laptop (8 Kerne).
  Der Debian-Rechner (16 Kerne) ist bei PiSA-SR auf der CPU etwa 6× so schnell (58 s statt 355 s am selben Ausschnitt) — angezeigt
  wurde also rund das Sechsfache.
- **Warum:** `Upscalers.Measured` verfeinerte die Werte nach jedem Lauf, aber nur im Speicher; nach dem Neustart galten
  wieder die Vorgaben. Außerdem zählte ein kleiner erster Lauf nur anteilig (0,15 MP → halbes Gewicht), obwohl die Vorgabe
  von einem anderen Rechner stammt.
- **Wie behoben:** Gemessene Werte in `settings.json` (`UpscaleTimes`, mit Kennung des Rechners aus
  `SpeedTest.AiMachine`); beim Start übernommen, wenn die Kennung passt. Die erste Messung eines Rechners ersetzt die
  Vorgabe ganz, danach gleitend wie bisher.
- **Nicht tun:** feste Zeiten eines Rechners als einzige Grundlage nehmen; gelernte Werte nur im Speicher halten.
- **Wo:** `Core/Ai/Upscale/Upscalers.cs` (`Measured`, `Learned`, `Restore`), `Core/Platform/AppSettings.cs`
  (`UpscaleTimes`), `Ui/ViewModels/MainViewModel.Upscale.cs` (`SaveUpscaleTimes`, `RestoreUpscaleTimes`),
  `Ui/Ai/AiViewModel.cs` (Start).
- **Test:** `SpeedTestTests.UpscaleTimes_FirstMeasurementReplacesTheDefault_AndSurvivesARestart` (mit dem alten Gewicht
  läge die Schätzung bei rund 1380 statt 387 s je MP; `Learned`/`Restore` gab es nicht).

## 74. Windows-Fassung vom Linux-Rechner ohne DirectML.dll (0.5.106 beta)

- **Entdeckt in:** 0.5.105 beta (18.10.2026) beim ersten Windows-Bau auf dem Debian-Rechner nach dem Abgleich mit GitHub;
  vermutlich seit DirectML (0.5.79 beta) in jeder unter Linux gebauten Windows-Fassung. **Behoben in:** 0.5.106 beta.
- **Was:** In `Tools/OnnxRuntime` lag die Laufzeit mit DirectML, aber keine `DirectML.dll`. Windows hätte die ältere
  aus System32 genommen, die zu dieser Laufzeit nicht passt — die KI wäre auf dem Laptop nur auf der CPU gelaufen.
  Unter Windows gebaut (Rider, `publish.ps1`) fiel es nicht auf.
- **Warum:** `ImageConverter.Core` legt `DirectML.dll` nur bei, wenn es selbst für Windows gebaut wird. Beim
  Veröffentlichen (`-r win-x64`) kennt aber nur das Hauptprojekt die Plattform; die Bibliothek wird ohne Plattform gebaut
  und richtet sich dann nach dem System, auf dem gebaut wird — unter Linux also „nicht Windows“. Die Laufzeit selbst kam
  über die Pakete des Hauptprojekts trotzdem in der DirectML-Fassung.
- **Wie behoben:** `ImageConverter.Desktop.csproj` (Target `ForeignNativeLibrariesBesideProgram`) ergänzt beim
  Windows-Ziel `DirectML.dll` aus dem Paket `Microsoft.AI.DirectML` (Fassung `DirectMLVersion` in
  `Directory.Packages.props`), wenn sie noch fehlt. `publish.sh` bricht ab, wenn sie in der Windows-Ausgabe fehlt.
  Verworfen: den Pfad im Bibliotheksprojekt über `GeneratePathProperty` holen — die Bibliothek wird beim Veröffentlichen
  ja gar nicht für Windows gebaut.
- **Nicht tun:** Windows-Bestandteile an `RuntimeIdentifier` in Bibliotheksprojekten knüpfen; eine Windows-Fassung
  weitergeben, ohne `Tools/OnnxRuntime/DirectML.dll` zu prüfen.
- **Nachweis:** `published/windows-x64/Tools/OnnxRuntime/DirectML.dll` byte-gleich mit der aus dem Paket (1.15.4),
  Lizenz daneben; die Prüfung in `publish.sh` schlug vor der Behebung an.
- **Meilenstein 0.6.0 (18.10.2026):** Stand 0.5.106 beta — Tempo der Vorschau und Bildfilter auf der Grafikkarte
  (0.5.91–0.5.95, #70), Geschwindigkeitstest Grafikkarte/CPU samt Upscalern und Zeitschätzung nach Kachelaufwand je
  Rechner (#73), niedrige Priorität und CPU-Obergrenze, Einstellungen neu gegliedert (Leistung, Allgemein, KI mit je
  einer Seite pro Anwendung), ROCm-OpenCL unter Linux mit Wahl der Karte nach Recheneinheiten, Pkcs-Lücke (#72),
  DirectML.dll in der unter Linux gebauten Windows-Fassung (#74), Orts- und Fotonamen entfernt; WebGPU gemessen und
  verworfen (docs/KI-GRAFIKKARTE.md). Als Meilenstein abgenommen. Tag `v0.6.0`, schlanke Sicherung
  `../ImageConverter-0.6.0-Sicherung.zip`; Windows-Fassung in den Ablageordner der Windows-Fassung übertragen.

## 75. Nach dem Export blieben 7 GB Arbeitsspeicher belegt (0.6.1 beta)

- **Entdeckt in:** 0.6.0 (18.10.2026) bei der gezielten Speicher-Analyse (keine formelle Runde);
  **behoben in:** 0.6.1 beta.
- **Was:** Export des Panoramas (7895 × 3544, 28 MP) mit typischen Reglern (Dunst 9 Durchläufe, Gleiche Farbe,
  Luminanzmaske, Licht): Spitze 7,6 GB, **danach blieben 7,0 GB belegt** — bis zum nächsten großen Schritt. Auf einem
  Rechner mit 16 GB drängt das andere Programme in die Auslagerung.
- **Warum:** `PixelPool.Trim(release: true)` lief schon *im* Export (Zwischenpuffer noch erreichbar) und mit einer
  normalen Sammlung. Die gibt zugesagten Speicher nicht ans System zurück (4,1 GB „zugesagt“ bei 0,16 GB belegt), und ein
  Teil wird erst nach Finalizern/Rückrufen frei, also bei einer zweiten Sammlung.
- **Wie behoben:** Rückgabe erst nach der Rückkehr aus `ImageExporter.Export` (in `MainViewModel.Export` und
  `ExportFileAsync`), mit `GCCollectionMode.Aggressive`, `WaitForPendingFinalizers` und einer zweiten Sammlung; unter
  Linux dazu `malloc_trim(0)`. Kostet rund 0,1 s Pause je Export. Danach 1,1 GB.
- **Nicht tun:** die große Rückgabe innerhalb einer Rechnung aufrufen; mit `GC.Collect()` ohne `Aggressive` rechnen.
- **Wo:** `Core/Imaging/PixelPool.cs` (`Trim`), `Core/Imaging/ImageExporter.cs` (`Export`), `Ui/ViewModels/MainViewModel.Export.cs`,
  `MainViewModel.PerImage.cs`.
- **Nachweis:** Messprogramm im Testordner (unsichtbares Fenster, `/proc/self/status`): nach dem Export 7,0 GB → 1,1 GB.
  Pixel unberührt (nur Speicherbereinigung).
- **Nachtrag 0.6.2 beta (Leistung 2):** `System.GC.ConserveMemory = 9` (`ImageConverter.Desktop.csproj`,
  `RuntimeHostConfigurationOption`). Die Speicherbereinigung verdichtet öfter: beim Bearbeiten des Panoramas 2,6 → 1,2 GB,
  Spitze beim Export 7,2 → 6,2 GB, Exportzeit gleich (35 s), Pausen zusammen etwa 0,2 s mehr. Gemessen mit 0, 5 und 9
  (5: 1,4 GB / 6,9 GB). Gilt nur für das Programm, nicht für Tests und Messprogramme (dort per `DOTNET_GCConserveMemory`).
- **Nachtrag 0.6.3 beta (Leistung 3):** Zwei ganze Bildkopien beim Export gespart (`ImageExporter`): bei gleicher Zielgröße
  liest `RenderLook` das Bild direkt statt einer Kopie, wenn der Look ohnehin ein neues Bild rechnet (`LookProcesses`,
  dieselbe Bedingung wie die frühe Rückkehr von `RenderLook`); `Encode(…, inPlace: true)` kodiert das gleich verworfene
  Ergebnis ohne Kopie (nur aus `Export`; die Größenschätzung kopiert weiter, ihr Bild kann im Zwischenspeicher liegen).
  Spitze beim Panorama 6,2 → 6,06 GB. **Nachweis:** Pixel des Exports gleich (0 abweichende Werte; nur die Zeitstempel
  `date:*`/`png:tIME` der Datei unterscheiden sich bei jedem Export). **Nicht tun:** ohne Look die Kopie weglassen —
  `ApplyColor`/`ApplyMetadata` würden sonst das Bild des Aufrufers verändern.
- **Nachgemessen (abwechselnd, je zweimal):** 0.6.2 Spitze 6,38/6,39 GB, 0.6.3 6,23/6,17 GB — die gesparten Kopien
  bringen rund 180 MB. **Verworfen:** den Eingangspuffer in `Adjust.Apply` freigeben, sobald der Dunst fertig ist
  (`ownsInput`, Hinweis eines Prüfagenten: „−450 MB“): pixelgleich, aber Spitze 6,25/6,37 gegen 6,23/6,23 GB — der Puffer
  landet im Pool und wird wiederverwendet, die Spitze bleibt. Einzelne Spitzenwerte schwanken um ±150 MB; nur
  abwechselnde Messungen zählen.
- **Nachtrag 0.6.5 beta (Leistung 4, Upscaling):** ×4-Ergebnis ohne Bytekopie an ImageMagick (`AiEnhancer.WritePixels`:
  `StorageType.Quantum` direkt aus dem `ushort[]`), Zusammensetzen in Bändern von 512 Quellzeilen direkt ins Bild
  (`UpscaleResult.Compose`, Vielfaches der 128er-Kacheln, Rand für die Treue aus dem ganzen Ergebnis), Modell nach der
  Rechnung schließen (`OnnxSessions.Release`; nicht beim Stapel). 12 MP ×4 mit x4v3: Spitze 9,6 → 9,0 GB, beim Export
  7,4 → 6,9 GB; Export pixelgleich. **Mit Alphakanal bleibt es bei einem Stück:** `Extent` verrechnet ganz durchsichtige
  Pixel mit dem Hintergrund (Farbe wird 0) — Test `UpscaleTests.Compose_InBands_IsPixelIdentical_ToOnePiece` (beide Fälle;
  schlug mit Bändern bei Alpha an). Nicht umgesetzt (der Upscaler wird selten benutzt): Puffer je Kachel
  beim Zusammensetzen, Speicher-Arenen der KI-Laufzeit, Zwischenbild bei zwei Durchgängen.

## 76. Entzerren und Gerade richten liefen auf einem Kern (0.6.6 beta)

- **Entdeckt in:** 0.6.5 beta (18.10.2026) bei der Speicher- und Tempo-Analyse; bekannt seit #8 (0.4.25), damals nur das
  Verkleinern selbst parallelisiert. **Behoben in:** 0.6.6 beta.
- **Was:** Ausrichten in voller Größe (Panorama 28 MP): Entzerren 3,7 s, Gerade richten mit Zuschnitt 3,5 s — auf einem
  von 32 Kernen. `ResourceLimits.Thread` ließ sich nicht erhöhen.
- **Warum:** `Magick.NET-Q16-AnyCPU` ist ohne OpenMP gebaut (`MagickNET.Features` ohne OpenMP, `Thread` bleibt 1).
- **Wie behoben:** Paket `Magick.NET-Q16-OpenMP-x64` (gleiche Fassung 14.17.2, gleiche ImageMagick-Fassung). Entzerren
  3,70 → 0,93 s, Gerade richten + Zuschnitt 3,54 → 0,74 s, **pixelgleich** (Prüfsummen gleich, alle Tests mit
  Pixelvergleich grün, Panorama-Export 0 abweichende Werte). OpenMP-Laufzeit: Windows `vcomp140.dll` aus dem Paket nach
  `Tools/ImageMagick` (Target in `ImageConverter.Desktop.csproj`) und vor ImageMagick geladen; Linux `libgomp.so.1` — die
  des Systems, sonst die mitgelieferte (`publish.sh` legt die des Bau-Rechners daneben; braucht glibc ≥ 2.38).
  Lizenzen: `THIRD-PARTY-NOTICES.md`, `packaging/licenses/libgomp-*`. Die CPU-Obergrenze (`ComputeLimits`) gilt jetzt
  auch für ImageMagick.
- **Nicht tun:** ARM-Ziele mit diesem Paket bauen (nur x64; für ARM gäbe es `Magick.NET-Q16-OpenMP-arm64`).
  `vcomp140.dll` nicht ins Programmverzeichnis legen, sondern zu ImageMagick.
- **Wo:** `Directory.Packages.props`, `ImageConverter.Core.csproj`, `Core/Platform/NativeLibraries.cs` (`LoadOpenMp`),
  `ImageConverter.Desktop.csproj`, `publish.sh`, `publish.ps1`.
- **Offen:** unter Windows (Laptop) noch nicht im echten Programm geprüft.
- **Nachtrag zu #76:** Der erste Testlauf im Release-Modus direkt nach dem Paketwechsel brach mit abgestürztem Testprozess
  ab (nach 112 Tests); danach sechsmal hintereinander alle 410 grün (auch mit `--blame-crash`). Vermutlich mischte der
  erste Lauf alte und neue Magick-Bibliotheken im Ausgabeordner — nicht sicher. Falls es wieder vorkommt: mit
  `--blame-crash` laufen lassen und die gleichzeitigen ImageMagick-Aufrufe prüfen. Fertige AppImage geprüft: lädt
  `Magick.Native-Q16-OpenMP-x64` und die `libgomp` des Systems.

## 77. Absturz, wenn die CPU-Obergrenze geändert wird, während ImageMagick rechnet (0.6.8 beta)

- **Entdeckt in:** 0.6.6/0.6.7 beta (18.10.2026): Testlauf im Release-Modus stürzte etwa jedes zehnte Mal ab (Testprozess
  beendet, nach 60–112 Tests). **Behoben in:** 0.6.8 beta.
- **Was:** Absturzbericht (`DOTNET_EnableCrashReport=1`): `free()` in `RelinquishAlignedMemory` → `ResizeImage` von
  ImageMagick (Mehrkern-Fassung), aus `Inpainter.FillPiece` — der Speicher war schon vorher beschädigt.
- **Warum:** `ComputeLimits.SetPercent` setzte `ResourceLimits.Thread` bei jeder Änderung. ImageMagick legt Puffer je
  Strang nach der Grenze **zu Beginn** einer Operation an; steigt die Grenze währenddessen, schreiben die zusätzlichen
  Stränge über das Ende hinaus. Im Testlauf schaltete `ComputeLimitsTests` die Grenze (50/10/100 %), während andere Tests
  ImageMagick benutzten; im Programm hätte es der Regler „CPU höchstens“ während eines Exports ausgelöst. Die frühere
  Fassung ohne OpenMP ließ sich gar nicht umstellen (immer 1) — daher fiel es nie auf.
- **Nachweis:** Belastungstest (6 Stränge verkleinern 40 s lang, ein Strang schaltet 10 %/100 % um): vorher Absturz
  „free(): invalid pointer“, ohne Umschalten 7251 Durchläufe fehlerfrei; nachher mit Umschalten 7416 fehlerfrei.
  Testreihe Release danach 15 von 15 fehlerfrei.
- **Wie behoben:** ImageMagick bekommt die Strangzahl nur einmal, beim ersten `SetPercent` (Programmstart, vor jeder
  Bildoperation). Spätere Änderungen gelten sofort für eigene Schleifen und KI, für ImageMagick ab dem nächsten Start
  (Hinweis unter dem Regler, `ComputeLimits.MagickNeedsRestart`).
- **Nicht tun:** `ResourceLimits.Thread` (oder andere Grenzen von ImageMagick) ändern, während irgendwo ImageMagick
  rechnen kann.
- **Wo:** `Core/Platform/ComputeLimits.cs`, `Ui/Ai/AiViewModel.cs` (`CpuRestartHint`), `Ui/Ai/PerformanceView.axaml`.
- **Test:** `ComputeLimitsTests.ImageMagickThreads_AreSetOnce_NeverWhileItMayBeWorking`.
- **Nachtrag 0.6.9 beta (Leistung 6, Entrauschen):** Alle Zwischenpuffer von `Denoiser` aus dem `PixelPool` (Guided Filter
  mit einem gemeinsamen Zwischenpuffer für alle Kastenmittel; Mittel und Mittel der Quadrate der Helligkeit je Radius nur
  einmal für beide Farbkanäle, `GuideStats`), Pool-Grenze 2 → 8 je Länge. Panorama (28 MP): nur Farbe 1,72 → 1,32 s,
  zugeteilt 7,2 → 0,96 GB; Helligkeit + Farbe 2,38 → 1,90 s, Spitze 5,6 → 4,4 GB. **Pixelgleich** (Prüfsummen der
  Ergebnisse unverändert). Summen-Puffer der Non-Local-Means auf der CPU werden vor Gebrauch geleert (aus dem Pool
  kommen sie nicht leer). Mit Grenze 2 nur halb so viel gespart (3,3 GB zugeteilt).
- **Nachtrag 0.6.10 beta (Sicherheit der Einstellungen):** `settings.json` wurde direkt überschrieben — ein Absturz beim
  Schreiben hätte eine halbe Datei hinterlassen, die `Load` still durch die Vorgaben ersetzt (Sprache, Obergrenze,
  Geschwindigkeitstest weg). Und Lesen-Ändern-Schreiben lief ohne Sperre: Upscaler im Hintergrund und ein Regler konnten
  sich gegenseitig überschreiben. Jetzt `AppSettings.Save` über Zwischendatei und Umbenennen, `AppSettings.Update` liest,
  ändert und schreibt unter einer Sperre; alle Schreibstellen nutzen `Update`. Test
  `SpeedTestTests.Settings_UpdatesFromSeveralThreads_KeepEveryChange_AndLeaveNoTempFile`.
- **Nachtrag 0.6.11 beta (Export mehrerer Bilder, Drucken):** Die Listen luden jedes noch nicht geöffnete Bild ganz (nur für
  Größe und Vorschaubild), der Export bzw. Druck danach noch einmal. Jetzt `ImageLoader.ProbeAsync` (Kopfdaten:
  Größe nach EXIF-Drehung, DPI wie `LoadAsync`) und `LoadThumbnailAsync` (JPEG schon beim Entpacken verkleinert, nur für die
  Anzeige); bearbeitete Bilder weiter aus dem Verlauf, Rückfall auf ganzes Laden, wenn das Format keine Kopfdaten liefert.
  Panorama-JPEG: 0,18 → 0,09 s je Listeneintrag, Spitze 214 → 69 MB. Export und Druck selbst unverändert (laden ganz).
  Test `ImageLoaderProbeTests` (JPEG gedreht/ungedreht, PNG mit Zentimetern, TIFF; Gegenprobe ohne Drehung rot).
- **Nachtrag 0.6.12 beta (Leistung 8, Größe ändern, Weißabgleich):** `ImageOps.ResizeInStrips` liest jeden Zeilenstreifen
  für sich (gesperrt) statt vorab das ganze Bild zu kopieren: Panorama auf 2048 px 0,21 → 0,16 s, Spitze 1183 → 797 MB
  über dem Bild, pixelgleich (Prüfsumme; Test `ImageOpsTests.Resize_LargeImage_InStrips_MatchesImageMagick`). Das passiert
  bei jeder ersten Vorschau eines Bildes. `Adjust.Dehazed` gibt das Ergebnis des Weißabgleichs in den Pool zurück, sobald
  das Entstufen ein neues Bild geliefert hat (vorher bis zur nächsten vollen Speicherbereinigung liegen). **Verworfen:** die
  Führung von Tiefen/Lichter (`Adjust`/`LocalLaplacian.UpsampledFrom`) umzubauen — sie wird je Durchgang nur einmal
  gerechnet, zu holen wäre weniger als eine Vergrößerung in voller Größe.

## 78. Präparierte Bilddatei mit riesigen Maßen füllte Speicher bzw. Auslagerung (0.6.13 beta)

- **Entdeckt in:** 0.6.12 beta (18.10.2026) beim gezielten Test mit präparierten Dateien;
  **behoben in:** 0.6.13 beta.
- **Was:** Eine 1,5 MB kleine PNG, die 40000 × 40000 Pixel behauptet (alles 0, stark komprimiert), wurde geladen —
  ImageMagick belegte dafür Speicher bzw. wich auf eine Auslagerungsdatei aus (Linux standardmäßig `/tmp`, oft im
  Arbeitsspeicher; Windows `%TEMP%` auf der Platte). Auf einem Rechner mit 16 GB legt das alles lahm.
- **Warum:** Keine Grenzen gesetzt: Breite/Höhe unbegrenzt, Speicher = ganzer Arbeitsspeicher, Auslagerung unbegrenzt.
- **Wie behoben:** `ImageLoader.CheckSize` liest vor dem Entpacken die Kopfdaten und lehnt Bilder über
  `ImageLoader.MaxPixels` ab (etwa Arbeitsspeicher / 64 Byte, 100–2000 MP; 16 GB → rund 250 MP) mit verständlicher
  Meldung („Das Bild ist zu groß für diesen Rechner …“), auch für Vorschaubilder der Listen. Beim Start (nur dort, siehe
  #77) `ResourceLimits`: Kanten höchstens 65535, Auslagerung höchstens 1 GB, höchstens 4096 Bilder je Datei.
- **Test mit beschädigten Dateien:** 6000 zufällig verfälschte Fassungen (Bytes, abgeschnitten, doppelt, Grenzwerte) von
  JPEG, PNG, TIFF, WebP, GIF, BMP, AVIF, JPEG XL, ICO, PSD über `ImageLoader` (Kopfdaten, Vorschaubild, Laden,
  Verkleinern): 2094 geladen, 3906 sauber abgelehnt, nichts hing, kein Absturz. Ein Absturz im ersten Lauf (JPEG XL,
  „std::system_error: Resource temporarily unavailable“) kam von der Speicherbremse des Tests (`ulimit -v` verhindert
  neue Stränge); ohne sie wird dieselbe Datei sauber abgelehnt. HEIC ließ sich als Ausgangsbild nicht schreiben (kein
  Encoder), nur Lesen ist eingebaut.
- **Nicht tun:** Bilder ohne Größenprüfung an ImageMagick geben; Grenzen von ImageMagick nach dem Start ändern.
- **Wo:** `Core/Imaging/ImageLoader.cs` (`CheckSize`, `MaxPixels`, `ImageTooLargeException`),
  `Core/Platform/ImageMagickPolicy.cs` (`Apply`).
- **Test:** `ImageLoaderProbeTests.HugeClaimedSize_IsRejected_BeforeDecoding` (PNG behauptet 60000 × 60000).

## 79. Beim Durchblättern blieb jedes Bild im Speicher, sobald ein Regler bewegt wurde (0.6.13 beta)

- **Entdeckt in:** 0.6.12 beta (18.10.2026) beim Test langer Sitzungen; **behoben in:** 0.6.13 beta.
- **Was:** 20 Fotos mit 12 MP zweimal durchgeblättert, bei jedem Dunst und Licht verstellt: Speicher 1,4 → 4,4 GB.
- **Warum:** `IsReferencedByHistory` hielt ein Bild fest, sobald irgendein Rückgängig-Schritt zu seiner Datei gehörte —
  auch bloße Reglerschritte. Die brauchen das Bild nicht: „Rückgängig“ wechselt zur Datei und lädt sie dabei neu, die
  Regler stehen je Datei in den Einstellungen. Dazu gab niemand den freigewordenen Speicher ans System zurück.
- **Wie behoben:** Nur Schritte mit Pixelbild oder Ausrichten-Rezept halten das Bild (`NeedsImage`); nach dem Freigeben
  eines Bildes gibt `ReleaseMemorySoon` den Speicher zurück, zwei Sekunden nach dem letzten Wechsel, im Hintergrund.
  Danach 1,9 GB nach zwei Runden, ohne weiteres Wachstum. Rückgängig über Bildwechsel geprüft (Datei neu geladen, Regler
  zurück, keine Fehlermeldung).
- **Nicht tun:** Bilder für reine Reglerschritte im Speicher halten; die gründliche Bereinigung bei jedem Wechsel sofort
  im UI-Strang auslösen (kurze Pause).
- **Wo:** `Ui/ViewModels/MainViewModel.Editing.cs` (`IsReferencedByHistory`, `NeedsImage`), `MainViewModel.cs`
  (`ShowFileAsync`, `ReleaseMemorySoon`).
- **Nachweis:** Messprogramm im Testordner (unsichtbares Fenster, 20 Bilder, zwei Runden, dann zweimal Rückgängig).
- **Nachtrag (Tests wiederholen):** `tools/tests-wiederholen.sh [Läufe]` lässt die Tests im Release-Modus mehrmals laufen,
  hält beim ersten Fehler an und lässt bei einem Absturz einen Bericht mit Aufrufstapel schreiben
  (`DOTNET_EnableCrashReport`) — so wurde #77 gefunden. Vor jedem Meilenstein mit 10 Läufen. Grafikspeicher in langen
  Sitzungen geprüft: alle Puffer der Grafikfilter werden je Rechnung freigegeben (`using` in `GpuFilters`,
  `Dehaze.Gpu`).

## 80. Paket „einzeln“ enthielt Debug-Symbole und eine Linkbibliothek (0.6.17 beta)

- **Entdeckt in:** 0.6.16 beta (18.10.2026) beim Aufräumen (Frage vom Windows-Rechner, ob `onnxruntime.lib` gebraucht
  wird); **behoben in:** 0.6.17 beta.
- **Was:** Ein loser Windows-Bau enthielt `libSkiaSharp.pdb` (84 MB) und `libHarfBuzzSharp.pdb` (21 MB) — Debug-Symbole
  der nativen Grafikbibliotheken aus den SkiaSharp-/HarfBuzz-Paketen — sowie `onnxruntime.lib` (Linkbibliothek für
  C/C++-Programme). Das Programm lädt keine davon. **Richtigstellung:** In der EXE („eine Datei“) steckten sie nicht —
  sie ist nach der Änderung byte-gleich groß (78 433 406 Bytes); die zuerst gefundenen Namen waren nur Verweise in den
  Bibliotheken. Lose `.pdb` löschten `publish.sh`/`publish.ps1` schon immer; übrig blieb bei „einzeln“ die `.lib`.
- **Wie behoben:** `ImageConverter.Desktop.csproj` (Target `ForeignNativeLibrariesBesideProgram`) nimmt alle `.pdb` und
  `.lib` aus `ResolvedFileToPublish`. Geprüft mit einem losen Bau: Windows enthält außer DLLs nur noch
  `ImageConverter.deps.json` und `.runtimeconfig.json`, Linux zusätzlich `createdump` (gehört zur .NET-Laufzeit).
- **Nicht tun:** aus Namen in der EXE auf deren Inhalt schließen — Größe vorher/nachher messen.
- **Meilenstein 0.6.18 (18.10.2026):** Stand 0.6.17 beta — Speicher- und Tempo-Analyse (#75–#80: Speicher nach dem Export,
  sparsame Speicherbereinigung, ImageMagick auf allen Kernen, Absturz beim Ändern der Strangzahl, Entrauschen,
  Größenprüfung gegen präparierte Dateien, lange Sitzungen), Einstellungen sicher gespeichert, Export-/Druckliste nur mit
  Kopfdaten, Windows-Test vom anderen Rechner, Projekt aufgeräumt. Vor dem Meilenstein 10 Testläufe im Release-Modus
  fehlerfrei. Tag `v0.6.18`, schlanke Sicherung `../ImageConverter-0.6.18-Sicherung.zip`, Windows-Fassung in den
  Ablageordner der Windows-Fassung übertragen.

## 81. Historie: Orts- und Fotonamen in alten Ständen (24.10.2026)

- **Entdeckt:** 24.10.2026 bei der Prüfung der ganzen Historie vor einer Veröffentlichung, Stand 0.6.18
  (Commit a06f066 nach dem Umschreiben).
- **Wie bemerkt:** Prüfskript über alle Zweige und Tags (Werkzeug aus der gemeinsamen Vorlage) – gesperrte
  Begriffe aus `.git/blocked-words`.
- **Was:** Die Orts- und Fotonamen, die 0.5.99-beta aus Doku, Kommentaren und Abnahme entfernt hatte,
  standen weiter in den älteren Commits und in zwei Commit-Nachrichten – auch auf GitHub.
- **Warum:** 0.5.99-beta änderte nur den aktuellen Stand; die Historie blieb, wie sie war.
- **Lösung:** Historie mit `git filter-branch` umgeschrieben: in allen Commits, Nachrichten und Tags
  dieselben neutralen Namen wie seit 0.5.99-beta (Panorama, Turmlandschaft, Berglandschaft,
  KombiPanorama, NutzerPanorama, KombiTurm). Die Ersetzungsliste ist persönlich und liegt nur lokal.
  Behoben am 24.10.2026 ohne eigenen Commit – **alle Commit-IDs ab dem ersten betroffenen Commit
  sind neu**, die Tags zeigen auf die neuen Commits.
- **Warum so:** Neu beginnen hätte die Geschichte des Codes und die Tags verloren; `git filter-repo` ist
  nicht installiert, `filter-branch` gehört zu Git. Vorher an einer Kopie geprüft.
- **Nachweis:** Dateibaum des aktuellen Stands unverändert (gleiche Prüfsumme); alle 178 Commits
  zeilenweise mit den alten verglichen – geändert sind nur Zeilen mit den Namen; Historienprüfung danach
  ohne Fund. Der Kommentar zum Lösungsverfahren für Tridiagonalsysteme in `Dewarp.cs` trägt den
  Namen des Verfahrens; genau diese Stelle ist in `.git/allowed-words` erlaubt.
- **Sicherung des alten Stands:** `<testordner>/vor-bereinigung-2026-10-24_1233.bundle`.
- **Auf GitHub:** dort liegt die alte Historie, bis sie von Hand überschrieben wird (`git push --force-with-lease
  origin main` und `git push --force origin --tags`). Der zweite Rechner muss danach neu klonen (vorher
  dort nicht gepushte Commits und die lokalen Notizen sichern).
- **Nicht tun:** echte Orts-, Foto- oder Personennamen in Doku, Kommentare, Tests oder Nachrichten
  schreiben – neutral beschreiben; neue Namen in `.git/blocked-words` eintragen.

## 82. Doku: Herkunft von Testblättern und eigene Hardware (24.10.2026)

- **Entdeckt:** 24.10.2026, Stand 0.6.26-beta, bei der Durchsicht nach fremden Programmen und
  Testmaterial. **Behoben:** 0.6.27-beta (4fbcd89; nur Kommentare und Doku, Programm nachweislich gleich).
- **Was:** Fehlergedächtnis und KI-Dokus nannten Verlage der Testblätter und das Prozessormodell des
  eigenen Rechners – Rückschlüsse auf Testmaterial und Rechner.
- **Lösung:** Neutral beschrieben („Arbeitsblatt“, „Schulbuch“, „Notebook mit integrierter Grafik“);
  auch in der Historie ersetzt.
- **Nicht tun:** Herkunft von Testmaterial oder die eigene Hardware nennen – Messungen mit allgemeiner
  Geräteklasse angeben.

## 83. BEN2: Fehler „requested type System.Single does not match actual type Float16“ (0.6.35 beta)

- **Entdeckt:** 29.10.2026, 0.6.35-beta, beim ersten Freistellen mit BEN2 in der App.
  **Behoben:** 0.6.36-beta.
- **Was:** BEN2 nimmt float32 entgegen, gibt seine Maske aber als float16 aus. `OnnxSessions.Run` las
  jeden Ausgang als float32 – ONNX Runtime bricht dann mit dem Typfehler ab. Im Messplatz (Python)
  fiel es nicht auf, weil numpy beide Typen still annimmt.
- **Lösung:** Ausgänge werden nach ihrem Typ gelesen, float16 wird in float32 umgewandelt (gilt für alle
  Modelle). Geprüft mit dem echten BEN2 an zwei Testbildern (`hintergrund-probe`).
- **Nicht tun:** Aus dem Eingangstyp auf den Ausgangstyp schließen – bei neuen Modellen Eingänge *und*
  Ausgänge mit Typ prüfen (`session.get_outputs()[i].type`).

## 84. Hintergrund: neuer Versuch rechnete auf dem Ergebnis statt auf dem Original (0.6.36 beta)

- **Entdeckt:** 29.10.2026, 0.6.36-beta, beim Benutzen bemerkt: „Hintergrund entfernen“ ein zweites Mal mit anderem
  Modell nahm nicht das ursprüngliche Bild. **Behoben:** 0.6.37-beta.
- **Was:** Das Ausgangsbild eines Versuchs war nur als „letztes Ergebnis“ gemerkt und wurde beim Wechsel
  auf ein anderes Bild gelöscht; nach Rückgängig auf einen früheren Versuch passte es auch nicht mehr.
  Dann rechnete der neue Versuch auf dem freigestellten Bild weiter.
- **Lösung:** Zu jedem Ergebnis wird sein Ausgangsbild am Ergebnis selbst gemerkt
  (`ConditionalWeakTable`), unabhängig von Bildwechsel, Rückgängig und Wiederholen. Geprüft im
  unsichtbaren Fenster (`hintergrund-ui`): lite + Rot → anderes Bild und zurück → BEN2 → Rückgängig →
  lite: jedes Mal vom Original.
- **Nicht tun:** Den Bezug „Ergebnis → Ausgang“ an den gerade gezeigten Zustand binden – er gehört zum
  Ergebnisbild.

## 85. KI-Bildschritte: Bildwechsel während der Berechnung gab das Bild frei, aus dem gerechnet wurde (0.6.38 beta)

- **Entdeckt:** 29.10.2026, 0.6.38-beta, Analyserunde „Hintergrund entfernen“, im unsichtbaren Fenster
  (`hintergrund-ui`): Hintergrund auf Bild A starten, sofort zu Bild B blättern → „Bearbeiten fehlgeschlagen:
  Cannot access a disposed object. Object name: 'MagickImage'“. **Behoben:** 0.6.39-beta.
- **Was und wo:** Betraf jeden Bildschritt, der im Hintergrund rechnet (Hintergrund, Entfernen, KI-Verbesserung),
  wenn man währenddessen blättert oder neue Bilder öffnet. Blättern ist dabei absichtlich erlaubt.
- **Warum:** Beim Verlassen eines unbearbeiteten Bildes gibt `ShowFileAsync` es sofort frei (#79). Die laufende
  Berechnung hatte es zu dem Zeitpunkt noch nicht als Bearbeitung eingetragen und las weiter daraus. Erwischt die
  Freigabe ImageMagick mitten in einer Rechnung, droht ein Absturz statt einer Meldung. Ebenso gab
  `DisposeAllHistories` (neue Bilder öffnen) alle Bilder frei, auch frühere Stände, aus denen ein neuer Versuch
  rechnet; das Ergebnis wäre danach in den Verlauf der neuen Bilder geraten – „Rückgängig“ hätte dort ein Bild
  der alten Auswahl eingesetzt.
- **Lösung:** `ApplyEditAsync` merkt sich den Verlauf, auf dem gerechnet wird (`_editingHistory`). Die Freigabe
  beim Blättern (`ReleaseIfUnusedAsync`) lässt ihn stehen und holt sie nach, wenn der Schritt endet und das Bild
  unbearbeitet blieb (Abbruch, Fehler). `DisposeAllHistories` sammelt die Bilder während eines Schritts in
  `_disposeAfterEdit` und gibt sie am Ende frei; ein Ergebnis, dessen Verlauf es nicht mehr gibt, wird verworfen.
  Verworfen: Blättern während einer Berechnung sperren – lange KI-Schritte sollen das Weiterarbeiten an anderen
  Bildern nicht blockieren.
- **Nicht tun:** Bilder freigeben, ohne zu prüfen, ob ein laufender Schritt sie noch liest – auch frühere Stände
  aus dem Verlauf.
- **Wo im Code:** `MainViewModel.Editing.cs` (`ApplyEditAsync`, `ReleaseIfUnusedAsync`, `DisposeAllHistories`),
  `MainViewModel.cs` (`ShowFileAsync`).
- **Test:** im unsichtbaren Fenster `<testordner>/hintergrund-ui` mit BiRefNet lite: A starten →
  zu B blättern (A behält sein Ergebnis, Rückgängig geht) und starten → neue Bilder öffnen (keine Meldung,
  kein Ergebnis und kein Rückgängig im neuen Bild). Im Testprojekt fehlt eine Fensterumgebung (siehe offene Punkte).

## 86. Hintergrund und Entfernen: Ergebnis des falschen Bildes gemerkt (0.6.38 beta)

- **Entdeckt:** 29.10.2026, 0.6.38-beta, Analyserunde „Hintergrund entfernen“, beim Lesen von
  `BackgroundViewModel.Apply`, dann nachgestellt. **Behoben:** 0.6.39-beta.
- **Was:** Hintergrund auf Bild A berechnen, währenddessen zu Bild B wechseln, dann auf B anwenden → B bekam
  Bild A als Ergebnis (gemessen: 1200 × 800 statt 900 × 600). Bei „Entfernen“ (seit 0.5.37) dasselbe Muster.
- **Warum:** Nach dem Rechnen nahmen beide Rubriken `_main.CurrentImage` als ihr Ergebnis und merkten sich dazu
  ihr Ausgangsbild. War inzwischen B zu sehen, galt B als Ergebnis von A; der nächste „neue Versuch“ auf B rechnete
  deshalb von A.
- **Lösung:** `ApplyBackgroundAsync` und `ApplyRetouchAsync` geben das berechnete Bild selbst zurück
  (`ApplyProducingAsync`); die Rubriken merken sich genau dieses.
- **Nicht tun:** Nach einem langen Schritt „das gerade gezeigte Bild“ für sein Ergebnis halten.
- **Wo im Code:** `MainViewModel.Editing.cs` (`ApplyProducingAsync`), `BackgroundViewModel.Apply`,
  `RetouchViewModel.Remove`.
- **Test:** `hintergrund-ui` (wie #85); mit dem alten Merken zeigt Schritt 2 „FALSCH (Bild A)“.

## 87. Hintergrund: Schwarz-Weiß-Bilder brachen ab; unbrauchbare Modellausgabe ohne klare Meldung (0.6.39 beta)

- **Entdeckt:** 29.10.2026, 0.6.39-beta, Analyserunde „Hintergrund entfernen“, Prüfprogramm
  `<testordner>/hintergrund-probe` (Bildarten, Größen, präparierte Modellausgaben).
  **Behoben:** 0.6.40-beta.
- **Was:** (1) Graustufenbilder – PNG 8/16 Bit, JPEG, TIFF, über den Loader des Programms geladen – brachen mit
  „InvalidOperationException: Green“ ab. (2) Lieferte ein Modell eine Maske falscher Größe, kam „Bearbeiten
  fehlgeschlagen: One or more errors occurred. (Index was outside the bounds of the array.)“ – 33-mal
  hintereinander. (3) NaN in der Maske machte stillschweigend das ganze Bild transparent.
- **Warum:** (1) Der Loader lässt Schwarz-Weiß-Fotos und Scans in Graustufen (nur CMYK wird gewandelt);
  `Compose` sucht den Grün-Kanal, den ein Graubild nicht hat. (2)/(3) `Detect` nahm die Modellausgabe ungeprüft;
  der Fehler zeigte sich erst tief in der parallelen Kantenberechnung bzw. gar nicht.
- **Lösung:** `ToRgb` wandelt Graustufen (wie CMYK) vor dem Rechnen nach sRGB – die Grauwerte bleiben genau
  (R = G = B). `CheckMask` prüft Länge und Endlichkeit der Maske und meldet verständlich. Nicht übernommen: der
  Graukanal bleibt beim Entfernen (`Inpainter`) wie er ist – dort schreibt der Schritt bewusst nur den einen
  Kanal und bricht nicht ab.
- **Nicht tun:** Annehmen, dass ein geladenes Bild R, G und B hat; Modellausgaben ungeprüft in parallele Schleifen
  geben.
- **Wo im Code:** `BackgroundRemover.ToRgb`, `BackgroundRemover.CheckMask`.
- **Test:** `BackgroundTests.GreyscaleImage_GetsTransparentBackground_WithItsGreyValues`,
  `BackgroundTests.UnusableModelOutput_IsReportedClearly` (kurz, leer, NaN) – schlagen mit dem alten Kern fehl.

## 88. Hintergrund: Nach zwei Durchläufen hielt das Programm fast 12 GB Speicher (0.6.40 beta)

- **Entdeckt:** 29.10.2026, 0.6.40-beta, Analyserunde „Hintergrund entfernen“, Speichermessung im Prüfprogramm
  (`hintergrund-probe`, Modus `arena`: BiRefNet lite auf der CPU, Bild 3000 × 2000, drei Läufe, Arbeitsspeicher
  des Prozesses alle 5 ms). **Behoben:** 0.6.41-beta.
- **Was:** Nach dem ersten „Hintergrund entfernen“ belegte das Programm 7,0 GB, nach dem zweiten 11,7 GB – und
  behielt das, bis ein anderes großes Modell geöffnet wurde. Auf Rechnern mit 16 GB lagert das System dann aus.
- **Warum:** Die ONNX Runtime legt auf der CPU einen Speicher-Pool (Arena) an und gibt ihn erst mit der Sitzung
  zurück; der Pool wuchs mit jedem Lauf. Die Hintergrund-Modelle (Swin-Transformer bei 1024²) brauchen je Lauf
  6–7 GB Zwischenspeicher; die Sitzung bleibt im Cache offen, damit der nächste Versuch nicht neu lädt.
- **Lösung:** Hintergrund-Modelle laufen auf der CPU ohne Arena (`OnnxSessions.CpuOptions(model)`). Gemessen:
  Spitze 6,2–6,9 GB je Lauf (das Modell selbst), danach 0,8–1,0 GB; Zeit 4,5–4,9 s statt 4,3–4,6 s (+5 %).
  Ergebnis pixelgleich (Fingerabdruck der Bilder bei 24 MP vorher/nachher). Verworfen: die Sitzung nach jedem Lauf
  schließen – der grüne Pinsel rechnet das Modell noch einmal, und jedes Öffnen kostet Sekunden.
- **Nicht tun:** Große Modelle mit Arena in einer Sitzung halten, die im Cache offen bleibt.
- **Wo im Code:** `OnnxSessions.CpuOptions`, `OnnxSessions.Open`.
- **Test:** `BackgroundTests.BackgroundModels_RunWithoutTheMemoryArena_OnTheCpu`; Messung im Prüfprogramm (Modus
  `arena`, Varianten `standard` und `ohne-arena`). Andere Modelle (Verbessern, Entfernen) sind nicht gemessen –
  siehe offene Punkte.

## 89. Modell-Import: Verknüpfung auf die richtige Datei wurde abgelehnt (0.6.41 beta)

- **Entdeckt:** 29.10.2026, 0.6.41-beta, Analyserunde „Hintergrund entfernen“, neuer Test für „Datei wählen …“
  (RMBG-2.0). **Behoben:** 0.6.42-beta.
- **Was:** Wählte man eine symbolische Verknüpfung auf die richtige Modelldatei, meldete der Import „Das ist nicht
  die erwartete Datei: 56 statt … Bytes“.
- **Warum:** `new FileInfo(file).Length` liefert bei einer Verknüpfung deren eigene Größe (die Länge des Ziels als
  Text), nicht die der Datei dahinter.
- **Lösung:** Die Größe kommt vom endgültigen Ziel (`ResolveLinkTarget(true)`); kopiert wird ohnehin der Inhalt,
  im Modellordner liegt also eine echte Datei.
- **Nicht tun:** Dateigrößen aus Benutzerauswahl ohne Auflösen von Verknüpfungen vergleichen.
- **Wo im Code:** `AiModelStore.ImportAsync`.
- **Test:** `AiTests.Import_ChecksSizeAndChecksum_AndLeavesNothingBehind` (auch falsche Größe, falscher Inhalt
  ohne Reste, dieselbe Datei noch einmal, Abbruch mittendrin).

## 90. Hintergrund: Neuer Versuch rechnete auf dem freigestellten Bild, wenn danach ein anderer Bildschritt kam (0.7.0)

- **Entdeckt:** 30.10.2026, 0.7.0, beim Benutzen bemerkt: das zweite Modell schien das Bild schon ohne Hintergrund zu nehmen. **Behoben:** 0.7.1-beta.
- **Was:** Direkt hintereinander stimmte es schon (pixelgleich gemessen), sah aber falsch aus: Die Vorschau zeigte bis zum
  neuen Ergebnis das alte, und das neue ist wieder ohne Hintergrund. Falsch gerechnet wurde, wenn nach dem Hintergrund ein
  anderer Bildschritt kam (KI, Entfernen): Das aktuelle Bild galt dann nicht mehr als Ergebnis eines Versuchs (#84), und der
  nächste Versuch rechnete darauf weiter. Die vorhandene Transparenz wird dabei mit der neuen Maske multipliziert; was
  einmal weg war, blieb weg.
- **Lösung:** Der Ausgang steht jetzt im Verlauf statt in einer eigenen Tabelle: Der Hintergrund-Schritt merkt sich sein
  Ausgangsbild (`ImageStep.Base`), `LastBackground` sucht ihn seit dem letzten „Auswahl anwenden“. Spätere Schritte sind im
  neuen Ergebnis nicht enthalten (`ImageStep.Discards`, `LiveSteps` nimmt ihre Zeilen aus „Bearbeitungen“), Strg+Z holt
  sie zurück; der Hinweis sagt es vorher. Hat die KI das Bild danach vergrößert, rechnet die App nicht und meldet das, weil
  Zuschnitt und Striche zur anderen Größe gehören. Die Vorschau zeigt beim neuen Versuch sofort das Bild davor.
- **Speicher:** Ein neuer Versuch direkt auf dem vorigen ersetzt dessen Schritt, das alte Ergebnis wird freigegeben
  (`ReleaseReplaced`). Vorher blieb jeder Versuch im Rückgängig-Stapel. Läuft ein Upscaling, das noch daraus lesen könnte,
  bleibt die Freigabe dem Finalizer überlassen.
- **Nicht tun:** Aus „sieht gleich aus“ auf den Rechenweg schließen, in beide Richtungen; einen einzelnen Pixel prüfen statt
  das ganze Bild. Der Test zu #84 hat nur eine Stelle geprüft und den Fall mit Zwischenschritt nicht abgedeckt.
- **Wo im Code:** `MainViewModel.Edits.cs` (`LastBackground`, `LiveSteps`, `ReleaseReplaced`), `MainViewModel.Editing.cs`
  (`ApplyEditAsync`), `BackgroundViewModel.Apply`.
- **Test:** unsichtbares Fenster `<testordner>/hintergrund-ui`, echte Modelle, ganzes Bild verglichen: lite →
  BEN2, auch mit Regler und mit Zwischenschritt, gleich BEN2 direkt (0 Werte verschieden); Gegenprobe BEN2 auf dem
  freigestellten Bild: 3,5 Mio. Werte verschieden. Im Testprojekt fehlt die Fensterumgebung (siehe offene Punkte).

## 91. Hintergrund: Zweiter Versuch hing bei Bildern ab 1 Megapixel (0.7.1 beta)

- **Entdeckt:** 30.10.2026, 0.7.1-beta, bei der Speichermessung mit einem Bild 3000 × 2250: Der Lauf endete erst am
  Zeitlimit, ohne Meldung. **Behoben:** 0.7.2-beta. Nur 0.7.1-beta betroffen.
- **Was:** Der neue Versuch kam nie an: Die Anzeige blieb bei „Rechnet …“, auch Abbrechen half nicht.
- **Warum:** `ShowOriginalAsync` hielt `lock (start)` um das Verkleinern. `ImageOps.Resize` sperrt das Bild selbst und rechnet
  ab 1 MP parallel; die Arbeitsfäden warteten auf die Sperre des Aufrufers, der auf sie wartete.
- **Warum nicht vorher gesehen:** Das Testbild des Prüfstands hatte 0,88 MP und lag knapp unter der Grenze.
- **Lösung:** Keine Sperre um `Resize`, wie an den anderen Aufrufstellen.
- **Nicht tun:** Eine Sperre halten, während eine Methode läuft, die intern parallel arbeitet. Prüfstände nur mit kleinen
  Bildern fahren: Immer auch eines über den Parallel-Grenzen nehmen.
- **Test:** `hintergrund-ui` mit dem Bild 3000 × 2250, alle Schritte; `hintergrund-speicher` läuft durch.

## 92. Hintergrund: Auf der Grafikkarte blieben nach dem Lauf bis zu 15,6 GB belegt (0.7.2 beta)

- **Entdeckt:** 30.10.2026, 0.7.2-beta, Speichermessung unter Windows (DirectML); in der Analyserunde zu #88 war die Grafikkarte
  nicht prüfbar. **Behoben:** 0.7.3-beta.
- **Was:** Nach „Hintergrund entfernen“ belegte das Programm 16,8 GB (BiRefNet lite), bis ein anderes Modell geöffnet wurde.
  Gemessen je Modell offen / geschlossen: lite 15 631 / 338 MB, general (fp16) 8 781 / 89 MB, RMBG-2.0 13 490 / 323 MB.
- **Warum:** Der Speicher-Pool aus #88 ist nur der CPU-Teil; DirectML hält seinen Speicher, solange die Sitzung offen ist. Die
  Einstellung aus #88 greift dort nicht.
- **Lösung:** Sitzung auf der Grafikkarte nach dem Lauf schließen (`Release`) und nur öffnen, wenn das Modell wirklich rechnet
  (rote Striche, Modus und Stärke brauchen dank gemerkter Maske keins). Gemessen im Ablauf in der App: danach 1,4–1,9 GB statt
  16,8 GB; roter Strich 2,6 s, grüner mit Zoom-Lauf 15,9 s (mit Neuladen). #88 hatte das Schließen für die CPU verworfen;
  dort bleibt es dabei, weil danach ohnehin nur rund 1 GB belegt ist.
- **Bleibt:** Die Spitze während des Laufs (lite 15,6 GB) ist nicht behoben; sie kommt vom Rechenweg.
- **Nicht tun:** Messwerte aus einem Lauf nehmen, dessen Messfaden den Rücksetzwert überschreiben kann: Die Spalte „Spitze“ des
  App-Ablaufs (`hintergrund-speicher`) ist deshalb unbrauchbar, gültig sind die Einzelmessungen (`sitzung-speicher`).
- **Wo im Code:** `BackgroundViewModel.Apply`.
- **Test:** `<testordner>/sitzung-speicher` (je Modell und Weg), `hintergrund-speicher` (Ablauf in der App).

## 93. Hintergrund: Der entfernte Hintergrund blieb in der gespeicherten Datei, die Filter rechneten aus ihm (0.7.5 beta)

- **Entdeckt:** 30.10.2026, 0.7.5-beta, Messung auf freigestellten Bildern und Blick in eine exportierte PNG ohne Alphakanal: Die
  entfernten Personen waren darin zu erkennen. **Behoben:** 0.7.6-beta.
- **Was:** Transparent machte nur den Alphakanal. Unter Alpha 0 blieben die Originalfarben, unter winzigem Alpha Reste davon. Wer so ein
  Bild weitergibt, gibt den Hintergrund mit, sobald jemand den Alphakanal ignoriert. Außerdem rechneten Dunst, Rauschen und Co. daraus:
  Das Motiv änderte sich mit dem verdeckten Hintergrund.
- **Warum:** `Compose` schrieb Alpha, ließ die Farben aber stehen (`al > 0 ? f : rgb`). Der Kantenfilter hinterlässt fast überall winzige
  Alpha-Werte, genau 0 waren nur 11–24 % der Pixel.
- **Lösung:** `FillFromVisible` setzt das Sichtbare per Pull-Push in die Fläche fort; unter Alpha 1/255 gilt ein Pixel als unsichtbar und
  bekommt Alpha 0 und diese Farbe, auch außerhalb des gerechneten Ausschnitts. Schritt im Pixelbild, also für Vorschau, Export und
  alle Filter gleich. „Unscharf“ ist nicht betroffen: Dort bleibt der Hintergrund sichtbar.
- **Bleibt:** Bilder, die schon transparent geladen werden, behalten ihre Farben unter Alpha 0: Die hat diese App nicht erzeugt.
- **Nicht tun:** „Transparent“ für „gelöscht“ halten.
- **Wo im Code:** `BackgroundRemover.Compose`, `BackgroundRemover.FillFromVisible`.
- **Test:** `BackgroundTests.InvisiblePixels_KeepNothingOfTheOldBackground`, `BackgroundTests.Filters_DoNotSeeTheRemovedBackground`; beide
  scheitern am alten Stand. Echte Fotos: `<testordner>/transparent-probe` alt gegen neu (Zahlen in docs/KI-HINTERGRUND.md).

## 94. Vorschau: Beim Vergrößern mit Rauschfilter wurden transparente Bilder deckend (seit dem Rauschfilter vor dem Vergrößern)

- **Entdeckt:** 30.10.2026, 0.7.7-beta, beim Lesen von `MainViewModel.Render`; nachgestellt im unsichtbaren Fenster. **Behoben:** 0.7.8-beta.
- **Was:** Ein freigestelltes Bild, vergrößert über die Bildgröße hinaus und mit Rauschfilter: In der Vorschau war es ganz deckend
  (gemessen 0 % transparent statt 95,4 %), also mit den Farben unter den unsichtbaren Pixeln. Der Export stimmte.
- **Warum:** Der Zweig „erst entrauschen, dann vergrößern“ schrieb sein Zwischenbild fest mit `alpha: false`.
- **Lösung:** Alpha wie im Bild; auch dieser Zweig rechnet nur im sichtbaren Rechteck (`VisibleArea.Apply`).
- **Nicht tun:** Alpha fest abschalten: Das Bild kann seit „Hintergrund“ auch aus der App selbst transparent sein.
- **Wo im Code:** `MainViewModel.Preview.cs` (`Render`).
- **Test:** `<testordner>/sichtbar-probe`, Modus `wege`, mit einem Bild, das wirklich vergrößert wird: Mit einem großen Bild
  trifft die Vorschau (höchstens 2048 px) diesen Zweig nicht, das zeigte der erste Versuch.

## 95. Prüfstand: Regler außerhalb ihres Bereichs ließen einen Fehler vermuten, den es nicht gab (30.10.2026)

- **Was:** Der Prüfstand setzte Schärfen und Rauschen auf 40; die Bereiche sind 0–3 und 0–1. Das Motiv sah geätzt aus, Vorschau und Export
  wichen im Mittel um 16,9 Stufen ab, und ein Bild schien sich durch den Umbau um 34 Stufen zu ändern. Mit echten Werten: 1,6 und 4,4.
- **Bemerkt:** Erst beim Ansehen des Bildes, die Zahlen allein sahen nach einem alten Fehler der App aus.
- **Nicht tun:** Reglerwerte im Prüfstand raten: Bereiche aus der Oberfläche nehmen und das Ergebnis mindestens einmal ansehen. Eine
  Messreihe mit falschen Werten ganz verwerfen, auch ihre Zeiten.

## 96. Export: Transparente Bilder als PNG 2–3-mal so langsam wie nötig (0.7.8 beta)

- **Entdeckt:** 30.10.2026, 0.7.8-beta, Messung Filter gegen Schreiben. **Behoben:** 0.7.9-beta.
- **Was:** Die Zeit lag nicht in den Filtern, sondern im Schreiben: 12,7–14,5 s statt 3,6–4,2 s (8 Bit, 5,5 MP) und 5,8 statt 4,3 MB.
- **Warum:** Unter Alpha 0 lag die glatte Füllung aus #93. Fein gerastert wird sie zu Rauschen, an dem zlib auf Stufe 9 sich abarbeitet.
- **Lösung:** `Pixels.ClearInvisible` setzt vor dem Rastern die Farbe voll transparenter Pixel auf Schwarz. Gilt für alle Bilder mit Alphakanal,
  auch geladene: Farben unter Alpha 0 aus der Quelldatei gehen beim Speichern verloren. Sichtbares unverändert (0 von 2,5 Mio. Pixeln).
- **Nicht tun:** Eine langsame Stufe vermuten statt messen: Der Verdacht lag zuerst bei den Filtern.
- **Wo im Code:** `Pixels.ClearInvisible`, `ImageExporter.Encode`.
- **Test:** `BackgroundTests.SavedFile_HoldsNothingUnderFullyTransparentPixels`, `ClearInvisible_LeavesOpaqueImagesAlone`; `sichtbar-probe` alt gegen neu.

## 97. Export: Fotos mit breitem Farbraum sahen mit Filtern anders aus als in der Vorschau (seit den Filtern im Export)

- **Entdeckt:** 30.10.2026, 0.7.10-beta, Vergleich Vorschau gegen Export. **Behoben:** 0.7.11-beta.
- **Was:** Mit Display P3 (Handyfotos) und Reglern wich die Datei sichtbar von der Vorschau ab: gemessen in Blöcken 16 × 16 im Mittel 1,64, an satten
  Stellen bis 43,7 Stufen; Hand rosiger, Türkis heller.
- **Warum:** Andere Reihenfolge. Die Vorschau wandelt zuerst nach sRGB und filtert dann; der Export filterte im Raum der Quelle und wandelte zuletzt.
  Dieselben Regler rechneten auf anderen Zahlen.
- **Lösung:** Bei „Nach sRGB wandeln“ (Standard) mit Filtern und einem anderen Profil rechnet auch der Export zuerst nach sRGB (`FiltersInSrgb`), die
  Größenschätzung ebenso. Danach 0,60, max 6,8 Stufen; freigestellt 2,94 → 1,28, max 39,4 → 13,1. Bilder ohne Profil oder sRGB und Exporte ohne Filter sind
  pixelgleich. **Dateien aus P3-Fotos mit Reglern fallen also anders aus als vor 0.7.11 beta**, nämlich wie auf dem Bildschirm eingestellt.
- **Verworfen:** Die Vorschau im Quellraum rechnen: gleich genau, aber rund 0,45 s mehr je Reglerzug.
- **Falsche Spuren, zur Warnung:** Gamma beim Verkleinern (kein Unterschied), fehlendes Profil in der Datei (PNG trägt sRGB als eigenen Eintrag, PIL zeigt
  dann kein Profil). Der zuerst vermutete Dunst macht nur einen kleinen Teil aus.
- **Nicht tun:** Farbraum und Filter in Vorschau und Export in verschiedener Reihenfolge rechnen. Beim Vergleich zweier Wege jede Stufe einzeln prüfen.
- **Wo im Code:** `ImageExporter.FiltersInSrgb`, `Render`, `RenderCached`.
- **Test:** `ColorOrderTests` (auch: die andere Reihenfolge ergibt wirklich etwas anderes); `<testordner>/sichtbar-probe`, `stufen-probe`.

## 98. KI-Schritte: Ergebnis und Striche landeten beim Blättern im falschen Bild, Upscaling und Export mischten Stände (0.7.11 beta)

- **Entdeckt:** 31.10.2026, 0.7.11-beta, Prüfung des Ablaufs, weil beim Benutzen der Eindruck entstand, dass verschiedene KI-Funktionen nicht
  immer das richtige Ausgangsbild nehmen: drei Prüfdurchgänge durch den Code, dann jeder Fall im unsichtbaren Fenster mit echten
  Modellen nachgestellt (`<testordner>/kette-ui`, Fälle 1–6). **Behoben:** 0.7.12-beta.
- **Was (alle mit dem alten Code nachgestellt):**
  1. KI-Verbesserung „Übernehmen“, währenddessen geblättert: Die nächste KI auf Bild B rechnete von Bild A (Ergebnis 3000 × 2000 statt
     600 × 400) – das Muster von #86, bei der KI noch offen.
  2. Neuer Hintergrund-Versuch, sofort geblättert: B bekam das freigestellte Bild A. Zwischen Klick und eigentlichem Start zeigt die
     Rubrik erst das Ausgangsbild an (`ShowOriginalAsync`); in dieser Zeit waren Blättern und Strg+Z frei.
  3. Upscaling, Speichern, Drucken und KI begradigen waren während eines laufenden Bildschritts frei: Ein vergrößertes Bild aus dem
     Stand vor dem Hintergrund konnte unter dem neuen Stand gespeichert werden, ein Export Stände mischen.
  4. Striche blieben nach Spiegeln (oder 180°, Geometrie-Auge, Rückgängig davon) stehen und trafen eine andere Stelle: verworfen
     wurde nur, wenn sich die angezeigte Größe änderte.
  5. Blättern während Entfernen/Hintergrund rechnete: Die Striche von A blieben auf B und wurden beim nächsten Anwenden mitgenommen.
  6. KI begradigen, währenddessen geblättert: „Cannot access a disposed object“ – das unbearbeitete Bild wurde freigegeben, während
     das Modell daraus las (#85); das Rezept wäre sonst in B gelandet.
- **Warum:** Jede Rubrik prüfte nur ihren eigenen Ablauf. Der gemeinsame Bildschritt (`ApplyEditAsync`) wusste nicht, für welchen
  Stand der Aufrufer Ausgangsbild, Striche und Ausschnitt vorbereitet hatte; die Sperren kannten nur das Upscaling.
- **Lösung:** `ApplyEditAsync(expected:)` tut nichts, wenn inzwischen ein anderes Pixelbild zu sehen ist (Meldung „bitte noch einmal
  anwenden“); Hintergrund, Entfernen und KI-Übernehmen geben das Bild mit, für das sie vorbereitet haben. `ApplyImageEditAsync` gibt
  das erzeugte Bild zurück, die KI merkt sich dieses. Upscaling, Speichern, Drucken und KI begradigen verlangen `!IsEditing`.
  KI begradigen läuft selbst als Bildschritt (`IsEditing`, `_editingHistory`) und verwirft sein Gitter, wenn inzwischen ein anderes
  Bild zu sehen ist. `ShownGeometry` wird bei jeder Neuanzeige gemeldet; die Pinsel-Rubriken merken sich die Geometrie ihres ersten
  Strichs und verwerfen die Markierung, sobald sie nicht mehr passt. Striche gehen beim Bildwechsel auch während einer Berechnung weg
  (der Lauf hat seine schon mitgenommen).
- **Nicht tun:** Nach einem `await` annehmen, dass noch dasselbe Bild zu sehen ist; Befehle, die das Bild lesen, nur gegen das
  Upscaling sperren.
- **Wo im Code:** `MainViewModel.Editing.cs` (`ApplyEditAsync`, `ApplyImageEditAsync`, `OnIsEditingChanged`, `ShowCurrentAsync`),
  `MainViewModel.Dewarp.cs` (`StraightenWithAi`, `EndStraightening`), `MainViewModel.Export.cs`/`Upscale.cs` (`CanExport`,
  `CanUpscale`), `MainViewModel.Edits.cs` (`ShowDocumentAsync`), `AiViewModel.Commit`, `BackgroundViewModel`, `RetouchViewModel`.
- **Test:** `kette-ui` Fälle 1–6: neu alle richtig, alter Code alle falsch (Fall 6 mit der Freigabe-Meldung). Im Testprojekt fehlt die
  Fensterumgebung (offene Punkte).

## 99. KI-Schritte: Neuer Versuch nahm nach Rückgängig, Bildwechsel oder anderen Schritten das falsche Ausgangsbild (0.7.12 beta)

- **Entdeckt:** 31.10.2026, 0.7.12-beta, dieselbe Prüfung wie #98 (Fälle 7–9 in `kette-ui`). **Behoben:** 0.7.13-beta.
- **Was (mit dem alten Code nachgestellt):**
  7. Entfernen, zweiter Versuch mit anderem Modell, Strg+Z, noch einmal Entfernen: rechnete auf dem ersten Ergebnis weiter statt vom
     Original (Fingerabdruck anders als eine frische Entfernung) – #84, bei Entfernen noch offen.
  8. KI mit „Erst Einstellungen“ (Look ins Bild gerechnet), KI auf einem anderen Bild, zurück, neu berechnen: Der Look fehlte im neuen
     Ergebnis – es war gleich der KI ohne Look.
  9. KI, dann Hintergrund, dann neue KI: KI auf KI, auf dem schon verbesserten Bild – gegen die Regel „immer vom Stand vor der KI“.
- **Warum:** Jede Rubrik führte ihr eigenes Gedächtnis für den neuen Versuch: Entfernen und KI je ein einzelnes Feld „letztes
  Ergebnis → Ausgang“ für alle Bilder, gültig nur, solange genau dieses Ergebnis zu sehen war; nur der Hintergrund las es seit #90 aus
  dem Verlauf. Nach Strg+Z, Bildwechsel oder einem anderen Schritt passte das Feld nicht mehr, und der Ausweg lief auf das aktuelle Bild
  oder ein Bild ohne den eingerechneten Look.
- **Lösung:** Ein Gedächtnis für alle drei, im Verlauf: Der Schritt trägt sein Ausgangsbild (`ImageStep.Base`), die KI dazu den
  eingerechneten Look (`Baked`), Entfernen seine Markierung (`Strokes`). `LastStep(kind)` sucht den letzten Schritt der Art unter den
  Schritten, die das Bild noch enthält (`LiveStepsOf`). Ein neuer Versuch direkt danach ersetzt ihn (`Replaces`, für alle drei; Strg+Z
  führt zum Stand davor, der alte Versuch wird freigegeben). Entfernen rechnet nur dann vom Bild davor, wenn die Markierung noch mit
  der entfernten beginnt (ergänzt, nicht gelöscht) – sonst baut es auf, wie bisher (Fall 10). Die KI rechnet immer vom Bild vor der
  KI; kamen danach andere Bildschritte, sind sie nicht enthalten (`Discards`) – der Hinweis sagt es vorher, Strg+Z holt sie zurück, wie
  beim Hintergrund. „Neu anwenden“ mit nur ausgeschaltetem „Haut & Details“ gibt Ausgangsbild und Look an den neuen KI-Schritt weiter.
  Ausblenden, Neu anwenden und die Liste lesen nur noch die Schritte, die das Bild enthält.
- **Nicht tun:** Den Ausgang eines Versuchs an „das gerade gezeigte Bild“ oder ein Feld pro Rubrik binden; er gehört zum Schritt im
  Verlauf.
- **Wo im Code:** `MainViewModel.Edits.cs` (`ImageStep`, `LastStep`, `LiveStepsOf`, `ApplyImageVariantAsync`),
  `MainViewModel.Editing.cs` (`ApplyEditAsync`, `ApplyImageEditAsync`, `ApplyRetouchAsync`), `AiViewModel.ChooseStart`/`AgainHint`,
  `RetouchViewModel.Remove`.
- **Test:** `kette-ui` Fälle 7–10 mit echten Modellen (MI-GAN, LaMa, Allround, BiRefNet lite), ganze Bilder per Fingerabdruck
  verglichen: neu alle richtig; alter Code 7–9 falsch, 10 richtig (bleibt so).

## 100. Ausgeschaltete KI: Neue Bildschritte rechneten auf dem Bild mit KI, eine neue KI blieb unsichtbar (0.7.13 beta)

- **Entdeckt:** 31.10.2026, 0.7.13-beta, dieselbe Prüfung wie #98 (Fälle 11–13 in `kette-ui`). **Behoben:** 0.7.14-beta.
- **Was (mit dem alten Code nachgestellt):** KI übernommen, in „Bearbeitungen“ ausgeschaltet, dann
  11. Hintergrund: gerechnet auf dem Bild *mit* KI, danach war die KI trotz ausgeschaltetem Auge wieder zu sehen;
  12. neue KI: das Ergebnis blieb unsichtbar – gezeigt und gespeichert wurde das Bild ohne jede KI;
  13. Entfernen: gerechnet auf dem Bild mit KI, obwohl die Markierung auf dem Bild ohne KI gemalt war.
- **Warum:** Die Rubriken nahmen das Pixelbild (`CurrentImage`), das die KI enthält; gezeigt wird bei ausgeschalteter KI eine
  nachgerechnete Variante ohne sie (`PixelsFor`). Nach einem nicht wiederholbaren Schritt lässt sich die KI nicht mehr abtrennen, das
  Auge wirkt nicht mehr – die KI erschien wieder. Ein neuer KI-Schritt ließ das ausgeschaltete Auge stehen.
- **Lösung (gewählt: rechnen auf dem Gezeigten):** Vor Entfernen, Hintergrund und einer neuen KI macht
  `TakeOverHiddenAiAsync` das Gezeigte zum Pixelbild – wie „Neu anwenden“, aber nur für KI und „Haut & Details“ (`ApplyImageVariantAsync`),
  ohne Geometrie und Regler; ein eigener Schritt, Strg+Z holt die KI zurück, die Statuszeile sagt es. Verworfen: die KI wieder
  einschalten (rechnet auf etwas, das der Nutzer nicht sieht) und nur nachfragen.
- **Nicht tun:** Einen Bildschritt auf `CurrentImage` rechnen, während eine Bild-Variante angezeigt wird.
- **Wo im Code:** `MainViewModel.Edits.cs` (`TakeOverHiddenAiAsync`, `ApplyImageVariantAsync`), Aufrufe am Anfang von
  `RetouchViewModel.Remove`, `BackgroundViewModel.Apply`, `AiViewModel.ComputeAsync`.
- **Test:** `kette-ui` Fälle 11–13, ganze Bilder per Fingerabdruck gegen denselben Schritt auf dem Original: neu richtig, alter Code
  alle falsch.

## 101. KI „Erst Einstellungen“, Vorschau und Upscaling: Regler überschrieben, ausgeschaltete gelöscht, Hintergrund wieder sichtbar (0.7.14 beta)

- **Entdeckt:** 31.10.2026, 0.7.14-beta, dieselbe Prüfung wie #98 (Fälle 14–16 in `kette-ui`, Test im Testprojekt). **Behoben:** 0.7.15-beta.
- **Was:**
  14. „Erst Einstellungen“ mit einer ausgeschalteten Einstellung (Dunst 30, Auge aus): nach dem Übernehmen stand Dunst auf 0, obwohl er nie
      eingerechnet war – der Wert war weg.
  15. Regler verstellt, während das Ergebnis offen war: Übernehmen rechnete den alten Look ein und setzte die Regler auf null – die
      Änderung war verloren, ohne Hinweis.
  16. Mit Zuschnitt wurde beim Einrechnen mit einem zu großen Radius geschärft: Bezug war die Breite des ungeschnittenen Pixelbilds statt
      die des fertigen Bildes (Zuschnitt auf die halbe Breite: doppelter Radius gegenüber dem Export).
  17. Offenes KI-Ergebnis eines freigestellten Bildes: Die Vorschau war deckend und zeigte den entfernten Hintergrund (je nach gespeicherter
      Farbe), erst „Übernehmen“ stellte die Transparenz her; der Look darüber rechnete über die ganze Fläche.
  18. Upscaling über 4× (zwei Durchgänge): Treue, Details und Gamma nach dem Berechnen wirkten nur noch auf den zweiten Durchgang, ohne
      dass es jemand sah.
  19. Stapel-Export: Das fertige ×4-Bild des offenen Bildes konnte während des Speicherns freigegeben werden, wenn ein Regler das Mischen neu
      anstieß (der Papierkorb kannte nur den Einzel-Export).
- **Warum:** 14: `CurrentLook` liefert ausgeschaltete Funktionen als 0, `Neutral()`/`WithLook` schrieben diese 0 in die Regler. 15: Beim
  Übernehmen wurde nur das Bild geprüft, nicht die Regler. 16: `RenderLook` nahm die Bildbreite. 17: `EnhanceRun`/`FaceRun.Preview` setzten
  Alpha fest auf 1. 18: Der erste Durchgang wird mit den Werten beim Start gemischt und verkleinert, bevor der zweite rechnet. 19: Das ×4-Bild
  wurde ohne Besitz weitergegeben.
- **Lösung:** 14: `KeepHidden` behält die Werte ausgeschalteter Funktionen. 15: `RunSetup.LookAtStart`; weichen die Regler beim Übernehmen
  ab, lehnt es mit „bitte neu berechnen“ ab. 16: `RenderLook(shownWidth:)` mit `ShownPixelWidth()` (Breite nach Geometrie in Pixeln des
  Pixelbilds), wie im Export. 17: `AiEnhancer.ShrinkAlpha` – die Vorschau nimmt das Alpha des Originals. 18: Das Ergebnis bleibt (ein
  neues Berechnen dauert bei PiSA-SR schnell 20 Minuten und mehr); `UpscaleEntry.FirstPass` merkt sich die Werte, die Statuszeile sagt, dass die
  Änderung nur den zweiten Durchgang erreicht und wie lange ein volles Neuberechnen dauert. 19: Der Stapel-Export bekommt eine eigene Kopie
  (teilt die Pixel, bis geschrieben wird).
- **Bleibt offen:** Beim Einrechnen messen Dunst, „Gleiche Farbe“, Weißabgleich und Luminanzmaske auf dem ganzen Pixelbild statt auf dem
  Ausschnitt (offene Punkte).
- **Nicht tun:** Regler aus einem maskierten Look zurückschreiben; ein offenes Ergebnis übernehmen, ohne zu prüfen, ob die Regler noch
  dieselben sind; Bilder aus einem Zwischenspeicher ohne Besitz an lange Abläufe geben.
- **Wo im Code:** `MainViewModel.Look.cs` (`KeepHidden`, `RenderLook`, `ShownPixelWidth`), `MainViewModel.Editing.cs`
  (`ApplyImageEditAsync`), `AiViewModel` (`RunSetup`, `Commit`), `AiEnhancer.ShrinkAlpha`, `EnhanceRun`, `FaceRun`,
  `MainViewModel.Upscale.cs` (`UpscaleEntry`, `UpdateUpscaleStatus`, `UpscaleForBatchAsync`), `MainViewModel.Size.cs`.
- **Test:** `AiTests.EnhancePreview_OfACutOutImage_KeepsItsTransparency` (scheitert am alten Kern); `kette-ui` Fälle 14–16 (14 und 15 mit
  dem alten Code falsch; 16 prüft die neue Breite). 18 und 19 nur am Code geprüft, nicht nachgestellt.

## 102. „Bearbeitungen“: KI-Verbesserung, Entfernen und Hintergrund ließen sich nicht (mehr) ausschalten (0.7.16 beta)

- **Entdeckt:** 31.10.2026, 0.7.16-beta, beim Benutzen bemerkt: „KI entfernen“ ließ sich in der Liste nicht ausschalten, „Hintergrund
  entfernen“ und „Hintergrund unscharf“ ebenfalls nicht ein- oder ausschalten. **Geändert:** 0.7.17-beta (gewählt: schaltbar mit
  Nachrechnen).
- **Was:** Entfernen und Hintergrund hatten in der Liste immer „Lässt sich nicht ausschalten“. Die KI war nur schaltbar, solange nach
  ihr nichts anderes kam; danach „festgeschrieben“.
- **Warum:** Diese Schritte ändern das Pixelbild selbst. Ausschalten heißt: das Bild vor dem Schritt nehmen und alle späteren Schritte
  darauf neu rechnen. Dafür war `ImageStep.Replay` gedacht, aber kein Schritt setzte es; nur eine Kette aus lauter KI-Schritten ließ sich
  ohne Nachrechnen abtrennen.
- **Lösung:** Jeder der drei Schritte gibt eine Wiederholung mit (`StepReplay`): Entfernen mit Markierung (Pixel) und Modell, Hintergrund
  mit der gemerkten Maske samt Pinsel-Ergebnis – das Führungsbild für Kanten und Farben kommt aus dem neuen Bild (`BackgroundRemover.Rebase`),
  kein Modell-Lauf –, die KI mit Modell, Mischung, Drehung und eingerechnetem Look; Gesichter werden auf dem neuen Bild gesucht.
  `PixelsFor` nimmt das Bild vor dem ersten ausgeschalteten Schritt und rechnet die eingeschalteten späteren darauf nach; das Ergebnis wird
  gemerkt. Im Oberflächen-Faden wird nie nachgerechnet (dort steht bis dahin das aktuelle Bild), sondern vorher im Hintergrund
  (`EnsureVariantAsync`: Anzeige „die übrigen werden neu gerechnet …“, andere Schritte gesperrt). Schaltbar ist eine Zeile, solange alle
  Schritte ab ihr die Bildgröße behalten.
- **Mitbehoben:** `LiveSteps` zählte einen ersetzten KI- oder Hintergrund-Versuch noch mit, wenn danach andere Schritte kamen (nur die
  Schritte *nach* ihm fielen weg). Beim Nachrechnen hätte das KI auf KI ergeben. Jetzt ersetzt ein Schritt, der von einem früheren Bild
  aus rechnet, alles ab diesem Bild.
- **Nicht tun:** Im Oberflächen-Faden Modelle laufen lassen; einen Schritt für „abtrennbar“ halten, nur weil das Bild davor gemerkt ist –
  die späteren Schritte gehören nachgerechnet.
- **Ergänzt in 0.7.18-beta:** Die Zeilen der Bildschritte stehen in der Reihenfolge, in der sie wirken (Klick-Reihenfolge), statt nach Art
  sortiert; so zeigt die Liste die echte Kette.
- **Wo im Code:** `MainViewModel.Edits.cs` (`StepReplay`, `LiveSteps`, `StepsSinceApplied`, `CanHideKind`, `VariantOf`, `PixelsFor`,
  `EnsureVariantAsync`, `ApplyImageVariantAsync`, `TakeOverHiddenStepsAsync`, `RefreshEditRows`), `MainViewModel.Editing.cs`
  (Schnittstellen der drei Schritte, `ShowCurrentAsync`), `AiViewModel.ReplayAi`, `RetouchViewModel.Remove`, `BackgroundViewModel.Apply`,
  `BackgroundRemover.Rebase`.
- **Test:** `kette-ui` Fall 18 mit echten Modellen (Allround, MI-GAN, BiRefNet lite): Kette KI → Entfernen → Hintergrund, jede Zeile
  einzeln aus und wieder an; Hintergrund aus = Stand nach Entfernen (bitgleich), Entfernen aus = Stelle wie nach der KI (Abstand 1 von
  65535, mit Entfernen 5064), KI aus = Motiv wie im Original (1 gegen 851), alles an = aktuelles Bild. Gesichter-Modelle nicht nachgestellt
  (kein Testbild mit Gesicht).

## 103. KI-Verbesserung: Ergebnis fehlte in „Bearbeitungen“, weil „Übernehmen“ übersehen wurde (0.7.17 beta)

- **Entdeckt:** 30.10.2026, 0.7.17-beta, beim Benutzen bemerkt: „Gesichter“ erschien nicht rechts in der Liste „Bearbeitungen“; der
  Knopf „Übernehmen“ war übersehen worden. Im unsichtbaren Fenster erschien die Zeile nach „Übernehmen“ (Gesichter mit einem gemeinfreien
  Testfoto nachgestellt) – der Code war richtig, der Ablauf missverständlich. **Geändert:** 0.7.18-beta (wie bei den
  anderen Schritten: wenn es fertig ist, ist es übernommen; ein neuer Lauf nimmt wieder das Original).
- **Was:** Die KI zeigte ihr Ergebnis zuerst nur als Vorschau mit live wirkenden Reglern; ins Bild und in die Liste kam es erst mit
  „Übernehmen“ unter den Reglern. Entfernen und Hintergrund schreiben dagegen sofort ins Bild.
- **Lösung:** Fertig gerechnet heißt im Bild (`ComputeAsync` → `Commit`), wie bei den anderen Schritten; „Übernehmen“ und „Verwerfen“
  entfallen. Stärke, Haut, Falten und Körnung wirken weiter: Die Vorschau zeigt die neue Mischung sofort, ruht der Regler 0,7 s, ersetzt
  der Schritt sich selbst (`ReblendLater` → `Commit` mit `Replaces`, aus demselben Ausgangsbild, ohne Modell-Lauf, ohne zusätzlichen
  Rückgängig-Schritt). Nach dem Übernehmen bleibt der Lauf für die Regler (`_inImageBlend`); der Look ist ab da normal oben drauf
  (`LookOnTop`, keine Regler mehr zurückgesetzt). Ein neues „KI berechnen“ rechnet wieder vom Bild vor der KI (#99). Ändert sich das Bild
  anders (Strg+Z, anderer Schritt, Bildwechsel), wirken die Regler nicht mehr darauf. Verworfen: den Knopf nur orange machen – der Ablauf
  bliebe anders als bei Entfernen und Hintergrund.
- **Nicht tun:** Ein Ergebnis zeigen, das noch nicht im Bild ist, ohne dass es auffällt.
- **Wo im Code:** `AiViewModel` (`ComputeAsync`, `Commit`, `RequestPreview`, `ReblendLater`, `OnMainPropertyChanged`), `AiPanel.axaml`.
- **Test:** `kette-ui` Fälle 19–21 (sofort in der Liste, Stärke ersetzt den Schritt und ein Strg+Z führt zum Original, Gesichter-Zeile
  ohne Klick) und der Gesamtlauf aller Fälle.

## 104. Hintergrund: Grün markierte Stelle wurde trotzdem unscharf bzw. entfernt (0.7.17 beta)

- **Entdeckt:** 30.10.2026, 0.7.17-beta, beim Benutzen bemerkt: bei „Hintergrund unscharf“ wurde eine grün markierte Stelle, die scharf
  bleiben sollte, nicht beachtet. **Behoben:** 0.7.18-beta.
- **Was:** Grün schützte nur Objekte, die das Modell als Motiv erkannt hatte, und ergänzte, was ein vergrößerter Lauf um den Strich fand.
  Hielt das Modell die Stelle auch dann nicht für Motiv, blieb der Strich ohne Wirkung.
- **Lösung:** Was grün übermalt ist, bleibt in jedem Fall (Alpha 1 unter dem Strich); die Kanten kommen weiter aus dem Foto (Kantenfilter
  in `Compose`). Berührte Objekte bleiben ganz, das Ergänzen per Zoom-Lauf bleibt.
- **Nicht tun:** Eine Markierung von Hand nur als Hinweis ans Modell behandeln.
- **Wo im Code:** `BackgroundRemover.Edit`; Hinweistext in `BackgroundViewModel.ToolHint`.
- **Test:** `BackgroundTests.GreenStroke_KeepsWhatItCovers_EvenIfTheModelSeesNothingThere` (transparent und unscharf, beide scheitern
  am alten Kern: Blau am Scheibenrand 58981 → 38272, ins Grün gemischt).

## 106. Vorher/Nachher: Die verkleinerte Vorher-Seite wurde nie erzeugt („Invalid source bitmap type“) (seit der Vorher-Ansicht)

- **Entdeckt:** 30.10.2026, 0.8.0, im Programm-Log: „Fehler in einer Hintergrundaufgabe (nicht abgefangen) … Invalid source
  bitmap type … CreateScaledBitmap … PrepareFullPreviewAsync“ (20:24, zuvor 19:08). **Behoben:** 0.8.1-beta.
- **Was:** Für den Vergleich wird das große Anzeigebild auf Vorschaugröße verkleinert, damit das Ziehen der Trennlinie nicht jedes Mal
  das Bild in voller Größe zeichnet. Das schlug bei jedem Bild über der Vorschaugröße fehl; der Vergleich lief dann mit dem vollen Bild
  (bei Panoramen zäh). Im Log stand es nur selten, weil unbeobachtete Fehler erst beim Aufräumen des Speichers gemeldet werden.
- **Warum:** `Bitmap.CreateScaledBitmap` nimmt unter Skia nur unveränderliche Bitmaps; die Anzeige verwendet `WriteableBitmap`
  (`BitmapOps.FromBgra`). Nachgestellt: wirft immer, im Oberflächen-Faden wie im Hintergrund.
- **Lösung:** `BitmapOps.Shrink` verkleinert selbst – Pixel kopieren (`CopyPixels`), je Zielpixel mitteln, mit Alpha gewichtet (transparente
  Ränder werden nicht dunkel). Geprüft: Muster aus deckend rot / durchsichtig ergibt Rot 200 bei Alpha 128; 6 MP in 15 ms.
- **Nicht tun:** `CreateScaledBitmap` auf Bitmaps aus `FromBgra` anwenden; Fehler aus `Task.Run` ohne `await` liegen lassen.
- **Wo im Code:** `BitmapOps.Shrink`, `MainViewModel.PrepareFullPreviewAsync`.
- **Test:** Prüfprogramm `<testordner>/bitmaptest` (Fenster-Umgebung nötig, im Testprojekt nicht möglich).

## 107. Pinsel: Ein weicher Pinsel ließ sich nicht bis in Ränder und Ecken führen (0.7.18 beta)

- **Entdeckt:** 30.10.2026, 0.8.0, beim Benutzen bemerkt: der Pinsel ließ sich nicht ganz bis zum Rand führen, bei einem großen Pinsel blieb
  beim Markieren zu einer Ecke hin ein breiter Streifen unerfasst; dazu war die Härte an der grünen Maske nicht zu sehen. **Behoben:**
  0.8.1-beta.
- **Was:** Die Pinselmitte war auf das Bild begrenzt, ein Strich begann nur im Bild. Mit der Härte (0.7.18) wirkt ein weicher Pinsel nur in
  seiner Mitte voll; am Rand festgehalten, blieb ein breiter Streifen halb erfasst. Die Vorschau zeichnete weiche Striche hart.
- **Lösung:** Die Pinselmitte darf bis einen Pinsel-Radius über den Rand (`ClampToBrushArea`), ein Strich darf dort beginnen, solange der
  Pinsel das Bild berührt (`TouchesImage`). Gezeichnet wird nur über dem Bild (Ausschnitt), weiche Striche in Schichten mit demselben
  Verlauf wie die Rechnung, der Pinsel-Kreis ist bei weichem Pinsel radial gefüllt (Mitte deckend, zum Rand auslaufend). Rechnung (Raster, Teilstücke, Umrechnung
  über das Gitter) verträgt Punkte außerhalb.
- **Wo im Code:** `CropView` (`ClampToBrushArea`, `TouchesImage`, `RenderBrush`, `DrawStroke`, `BrushHardness`, `BrushStrength`),
  `IBrushTool.StrokeHardness`/`StrokeStrength`.
- **Test:** Aufnahme im unsichtbaren Fenster (`kette-ui`, Modus `haerte`): Härte 100/50/0 % sichtbar verschieden, Strich über die Ecke
  am Bildrand abgeschnitten.
- **Nachgebessert in 0.8.3-beta:** Beim Benutzen bemerkt: das Auslaufen zeigte in der grünen Maske deutliche Treppen. Zwölf feste Schichten waren bei
  großen Pinseln je mehrere Bildschirmpixel breit; jetzt etwa eine Schicht je 1,5 Bildschirmpixel des Auslaufens (8–64).

## 108. SVG ließ sich nicht öffnen (seit SVG in der Liste der lesbaren Formate steht)

- **Entdeckt:** 31.10.2026, 0.8.7-beta, bei der Prüfung, ob sich SVG schon anzeigen lässt. **Behoben:** 0.8.8-beta.
- **Was:** SVG wurde angenommen (Liste der Formate), Öffnen scheiterte aber mit „attempt to perform an operation not authorized by the
  security policy `inkscape'“.
- **Warum:** Ohne ausdrückliches Format ruft ImageMagick für SVG das externe Programm Inkscape auf; die Sicherheitsregel des Programms
  verbietet fremde Programme (gewollt). Magick.NET bringt mit librsvg einen eigenen Zeichner mit (MSVG/MVG ist ebenfalls gesperrt).
- **Lösung:** `ImageLoader.VectorSettings` liest SVG/SVGZ immer mit dem Format `Rsvg` (Laden, Kopf, Vorschaubild, Größenprüfung). Kleine
  Zeichnungen werden zum Anschauen scharf gerechnet: lange Kante mindestens 2048 Pixel (Dichte auf Basis der 96 CSS-Pixel je Zoll), die
  DPI-Angabe bleibt 72.
- **Bleibt:** Text in SVGs erscheint in einer Ersatzschrift (Serifen): Die in Magick.NET eingebaute Schrift-Suche (fontconfig) findet ihre
  Konfiguration nicht; auch mit `FONTCONFIG_FILE=/etc/fonts/fonts.conf` blieb es so (Warnung „using without calling FcInit()“) – verworfen.
- **Nicht tun:** Die Sperre für externe Programme lockern, um SVG zu öffnen.
- **Wo im Code:** `ImageLoader` (`VectorSettings`, `LoadAsync`, `ProbeAsync`, `LoadThumbnailAsync`, `CheckSize`).
- **Test:** Prüfprogramm `<testordner>/probezeit` mit einem Testbild (Verlauf, Transparenz, Text) und einem 24-Pixel-Symbol:
  beide auf 2048 Pixel gerechnet, Formen und Verlauf richtig.

## 109. 3D: Ein Klick genau auf die Kante zweier Facetten traf, was dahinter lag (während der Entwicklung des STL-Betrachters)

- **Entdeckt:** 31.10.2026, nach 0.8.10-beta, im Prüfprogramm (Messklicks auf berechnete Punkte eines Zylinders): Der Klick auf die
  Mantelfläche ergab „Ebene ↔ Zylinder“ statt „Zylinder ↔ Zylinder“. **Behoben:** 0.8.11-beta (erste Fassung mit Anzeige).
- **Was:** Der Strahl unter der Maus lief genau entlang der gemeinsamen Kante zweier schmaler Streifen (0,8 mm breit, 22 mm hoch),
  schlüpfte zwischen beiden Dreiecken hindurch und traf die Platte dahinter.
- **Warum:** Die orthografische Kamera setzt den Strahl weit vor dem Modell an (etwa 600 Einheiten). In einfacher Genauigkeit verliert
  der Dreieckstest dabei so viele Stellen, dass die baryzentrischen Koordinaten an der Kante um ~10⁻⁴ falsch liegen – für beide
  Nachbarn knapp außerhalb. Mit einem nahen Startpunkt traf derselbe Strahl (Probeprogramm nachgestellt).
- **Lösung:** `Bvh.Trace` setzt den Strahl vor dem Test an den Eintritt in die Hülle des Modells (Abstand wird wieder addiert), die
  Toleranz an den Kanten ist 10⁻⁴ (`EdgeSlack`, bei 0,8 mm Breite unter 0,1 µm). Verworfen: nur die Toleranz zu vergrößern – bei weit
  entfernten Kameras wächst der Fehler mit.
- **Nicht tun:** Strahlen in einfacher Genauigkeit von weit außerhalb testen; Rechnungen fürs Messen in `float`.
- **Wo im Code:** `Bvh.Trace`/`TraceFrom`/`RayTriangle`, `OrbitCamera.Ray`.
- **Test:** `ModelViewTests.RayAlongASharedEdge_FromFarAway_HitsTheSurface` (Abstand 50/600/5000; mit dem alten Test bei 600 daneben).

## 110. 3D: Mittelpunkt einer Fläche nur auf Float-Genauigkeit – Abstand 4,9999998 statt 5 (während der Entwicklung)

- **Entdeckt:** 31.10.2026, nach 0.8.10-beta, Test `MeasurerTests.ParallelPlanes_GiveThePerpendicularDistance` (9 Nachkommastellen).
  **Behoben:** in 0.8.10-beta, vor dem Commit.
- **Warum:** Beim Mittelpunkt einer Fläche wurde das Gewicht `w / 3` mit `w` als `float` gerechnet – C# rechnet `float / int` in
  `float`, obwohl das Ergebnis in eine `double`-Summe geht.
- **Lösung:** Gewicht als `double` (`double w = areas[tri]`).
- **Nicht tun:** Flächen- oder Längengewichte als `float` in Summen fürs Messen mischen.
- **Wo im Code:** `FaceFinder.Find` (Abschnitt 4, Flächen).
- **Test:** wie oben.

## 111. 3D: Streifen einer Kugel wurden als Zylinder erkannt (während der Entwicklung)

- **Entdeckt:** 31.10.2026, nach 0.8.10-beta, Test `FaceFinderTests.Sphere_IsFreeform`. **Behoben:** in 0.8.10-beta, vor dem Commit.
- **Was:** Eine Spalte von Facetten entlang eines Längenkreises hat Normalen, die alle senkrecht zu einer waagerechten Achse stehen, und
  ihre Ecken liegen bis auf etwa 0,2 % auf einem Kreis – mit der ersten Grenze (1 % des Radius) wurde jede Spalte ein „Zylinder“.
- **Warum:** Doppelt gekrümmte Flächen weichen um etwa α²/8 des Radius vom Kreis ab (α = Winkel zwischen den Facetten); bei feiner
  Teilung wird das beliebig klein, eine feste Grenze trennt also nicht.
- **Lösung:** Die Grenze hängt an α: ein Fünfzigstel von α²/8 plus Float-Auflösung – CAD-Zylinder haben ihre Ecken exakt auf dem Kreis.
  Dazu wird „geschlossen“ an einem Ring aus Facetten erkannt statt am Winkel (ein 12-eckiger Zylinder hat 330° zwischen seinen Ecken).
- **Nicht tun:** Zylinder an einer festen relativen Abweichung erkennen.
- **Wo im Code:** `FaceFinder.FitCylinder`, Ring-Prüfung in `FaceFinder.Find`.
- **Test:** `FaceFinderTests.Sphere_IsFreeform`, `Cylinder_IsOneFace_WithItsRadius(12/48/360)`.

## 112. 3D: Übereinanderliegende Dreiecke machten jeden Strahl langsam – Messen und Überfahren stockten (0.8.11-beta)

- **Entdeckt:** 31.10.2026, 0.8.11-beta, Analyserunde (präparierte Datei: 2 Mio. deckungsgleiche Dreiecke): 39 ms je Strahl, beim
  Messen bei jeder Mausbewegung. **Behoben:** 0.8.12-beta.
- **Warum:** Deckungsgleiche Dreiecke lassen sich von keinem Hüllkörperbaum trennen – alle Knoten haben dieselbe Box, jeder Strahl
  muss alle Dreiecke prüfen. Ebenso die Suche nach dem nächsten Punkt und nach dem kürzesten Abstand zweier Flächen.
- **Lösung:** Obergrenzen je Strahl (`MaxTestsPerRay` = 32 768 Dreieckstests) und je Suche (`MaxTestsPerSearch` = 4 Mio.); danach
  gilt der beste Treffer bis dahin. Echte Modelle brauchen je Strahl einige Dutzend Tests. Gemessen: 39 ms → 0,75 ms je Strahl.
- **Nicht tun:** Annehmen, dass ein Baum die Laufzeit begrenzt – bei deckungsgleicher Geometrie hilft er nicht.
- **Wo im Code:** `Bvh.TraceFrom`, `Bvh.Nearest` (beide).
- **Test:** `ModelViewTests.StackedTriangles_KeepRaysFast` (mit dem alten Baum 2,7 s für 20 Strahlen).

## 113. 3D: Bodenschatten großer übereinanderliegender Dreiecke rechnete über eine Minute (0.8.11-beta)

- **Entdeckt:** 31.10.2026, 0.8.11-beta, Analyserunde (dieselbe präparierte Datei, Schritte einzeln gemessen). **Behoben:** 0.8.12-beta.
- **Warum:** Der Schatten rasterisiert jedes Dreieck in die Zellen, die es überdeckt. Ein großes Dreieck prüft Hunderte Zellen; zwei
  Millionen davon an derselben Stelle ergaben bei 64 × 64 Zellen 1,6 Mrd. Tests (7 s), bei den 256 × 256 Zellen der Anzeige sechzehnmal
  so viele – Rechenlast im Hintergrund über eine Minute.
- **Lösung:** Höchstens `ShadowBudget` = 2²⁶ Zellentests; die Dreiecke werden in gestreuter Reihenfolge besucht (Schritt teilerfremd zur
  Anzahl), damit ein gekappter Schatten trotzdem das ganze Modell abdeckt. Gemessen: ganzer Ablauf 7 s (bei 64 Zellen) → 1,5 s (bei 256).
- **Nicht tun:** Arbeit je Dreieck nach seiner Bildschirm- oder Gitterfläche unbegrenzt lassen.
- **Wo im Code:** `SceneData.Shadow`, `SceneData.ScatterStep`.
- **Test:** `ModelViewTests.Shadow_OfStackedLargeTriangles_StaysFast`.

## 114. 3D: Große, echte Dateien hätten den Speicher sprengen können; Grafikspeicher-Mangel blieb unbemerkt (0.8.11-beta)

- **Entdeckt:** 31.10.2026, 0.8.11-beta, Analyserunde (Speicher je Schritt gemessen). **Behoben:** 0.8.12-beta.
- **Was:** Die feste Grenze von 20 Mio. Dreiecken passte nicht zu jedem Rechner: in der Spitze braucht der Betrachter rund 116–147 Byte
  je Dreieck auf dem verwalteten Speicher (etwa 180 mit Laufzeit) – 20 Mio. Dreiecke also über 3 GB. Reichte der Grafikspeicher nicht,
  meldete OpenGL `GL_OUT_OF_MEMORY`, ohne dass es jemand las.
- **Lösung:** `StlReader.TriangleLimit` = so viele Dreiecke, wie in die Hälfte des verfügbaren Speichers passen (200 Byte je Dreieck),
  höchstens 20 Mio. – sonst die Meldung „angezeigt werden höchstens …“ vor dem Anlegen. Nach dem Hochladen prüft der Zeichner auf
  Speichermangel und zeigt „Die Grafikkarte hat nicht genug Speicher für dieses Modell.“. Dazu gibt der Betrachter nach der
  Flächensuche die Nachbarschaft frei (16 Byte je Dreieck); das Drahtgitter berechnet seine Kanten bei Bedarf selbst. Gemessen bei
  5 Mio. Dreiecken: dauerhaft 66 → 55 Byte je Dreieck auf dem verwalteten Speicher.
- **Wo im Code:** `StlReader.TriangleLimit`, `ModelRenderer.Render`, `ModelViewModel.StartAnalysis`/`EnsureWireframe`,
  `SceneData.AllEdges(Mesh)`, `MeshTopology.Summary`.
- **Test:** `StlReaderTests.TooManyTriangles_IsRefusedBeforeReading`, `ModelViewTests.SharpEdges_…` (Kanten ohne Nachbarschaft).

## 115. 3D: Modell ließ sich nicht drehen – Maus kam nicht bei der Ansicht an (0.8.11-beta)

- **Entdeckt:** 31.10.2026, 0.8.12-beta, beim Benutzen bemerkt: das Modell wurde angezeigt, ließ sich aber nicht drehen. **Behoben:** 0.8.13-beta.
- **Was:** Ziehen, Mausrad, Doppelklick und Messklicks über der 3D-Ansicht taten nichts.
- **Warum:** Avalonia zählt ein Steuerelement nur dort als getroffen, wo es selbst etwas zeichnet. Die OpenGL-Ansicht zeichnet ihr Bild an
  Avalonias Zeichnung vorbei (eigene Fläche), also ging jede Maus-Eingabe an den Rahmen dahinter (`InputHitTest` in der Mitte der Ansicht:
  `Border`). Das Prüfprogramm hatte Klicks direkt im Modell ausgelöst und den Weg über die Maus nicht geprüft.
- **Lösung:** `ModelGlView` implementiert `ICustomHitTest` (jeder Punkt innerhalb gilt als Treffer). Geprüft im echten Fenster: Treffertest
  ergibt `ModelGlView`; Drücken – Ziehen um 120 px – Loslassen über den Ereignisweg dreht (Drehung −0,79 → 0,00, Neigung 0,62 → 0,93),
  das Mausrad zoomt (Abstand 211 → 160).
- **Nicht tun:** Eigene Zeichenflächen (OpenGL, Composition) ohne eigenen Treffertest; Eingaben im Prüfprogramm nur über das Modell statt
  über Treffertest und Ereignisweg prüfen.
- **Wo im Code:** `ModelGlView.HitTest`.
- **Test:** `ModelViewTests.View_TakesTheMouseEverywhere`; Prüfprogramm `stl-shot` mit `hitonly` (Treffertest, Ziehen, Mausrad).

## 116. 3D: Kugeln und andere Freiformflächen zerfielen in Schein-Zylinder – Messen traf Bruchstücke (0.8.10-beta)

- **Entdeckt:** 31.10.2026, 0.8.14-beta, Analyserunde Genauigkeit: kürzester Abstand zweier Kugeln 1000 mm vom
  Nullpunkt um 20 µm falsch, bei 10 m um 0,4–6 mm; eine fein geteilte Kugel (2 Mio. Dreiecke) hatte nach einer ersten Korrektur 315 Flächen.
  **Behoben:** 0.8.15-beta.
- **Was:** Die Flächensuche fand auf Kugeln kleine „Zylinder“; wer z. B. auf den Pol klickte, maß zu diesem Bruchstück statt zur Kugel.
- **Warum (drei Ursachen):**
  1. Die Float-Toleranz für den Kreistest war vier Rundungsschritte der größten Koordinate – sie wuchs mit dem Abstand vom Nullpunkt und
     ließ kleine Kugelstreifen als Kreis durch.
  2. Der Fächer aus Dreiecken am Pol: benachbarte Dreiecke haben Normalen fast senkrecht zu einer waagerechten Achse, und wenige Ecken
     passen immer auf irgendeinen Kreis.
  3. Rund um einen Eckpunkt einer fein geteilten Fläche bilden die Facetten einen Ring von Nachbarn – das galt als „geschlossener Zylinder“
     (360°), und schmale Längsstreifen (eine Facette breit) liegen bei feiner Teilung beliebig genau auf einem Kreis.
- **Lösung:** Toleranz = Rundung der Datei (`StlFile.Resolution`: binär 2⁻²⁴ relativ, Text nach der kleinsten Stellenzahl der Zahlen,
  mindestens sechs) – dreifach, plus 10⁻⁶ des Radius; benachbarte Streifen müssen sich entlang von Kanten parallel zur Achse treffen
  (Fächer scheiden aus); „geschlossen“ nur, wenn die Ecken rundum gehen (größte Winkellücke höchstens 2,5 Facetten); ein offenes Stück
  muss entlang der Achse mindestens 2 % seines Radius lang sein. Verworfen: die Grenze an der Facettengröße festzumachen (α²/8) – bei
  verschmolzenen Ebenen-Bereichen schätzt die Anzahl der Facetten α falsch.
- **Ergebnis (Analyserunde):** Kugeln bis 1000 mm vom Nullpunkt eine einzige Fläche, kürzester Abstand zweier Kugeln auf 0,03 µm (bis 10 m:
  0,6 µm). Grenze des Formats: kleine Kugeln mehr als etwa 10 m vom Nullpunkt (Auflösung der Datei dort ~1 µm) können zerfallen.
- **Nicht tun:** Toleranzen nach der größten Koordinate großzügig bemessen; Nachbarschaftsringe ohne Winkelverteilung als geschlossen werten.
- **Wo im Code:** `FaceFinder.Find` (Toleranzen, `EdgeAlongAxis`), `FaceFinder.FitCylinder`, `StlReader.Number` (Stellenzahl),
  `StlFile.Resolution`, `ModelViewModel.StartAnalysis`.
- **Test:** `FaceFinderTests.Sphere_AwayFromTheOrigin_IsOneFreeformFace(0/1000)`, `FineSphere_HasNoTinyCylinders`,
  `Cylinder_FromATextFileWithSixDigits_IsFound` (alle drei scheitern am alten Stand).

## 117. 3D: Rundungen, die an scharfen Kanten enden, wurden nicht erkannt (0.8.10-beta)

- **Entdeckt:** 31.10.2026, 0.8.14-beta, Analyserunde Genauigkeit (Tortenstück aus 3 bzw. 6 Streifen). **Behoben:** 0.8.15-beta.
- **Warum:** Ein Streifen galt nur als Facette einer gekrümmten Fläche, wenn mehr als die Hälfte seines Randes sanft an Nachbarn stößt. Die
  beiden äußeren Streifen einer Rundung, die an einer scharfen Kante endet, haben nur eine sanfte Längsseite (knapp ein Drittel des Randes)
  – sie wurden Ebenen, und für den Zylinder blieben zu wenige Streifen.
- **Lösung:** Ein Viertel des Randes sanft genügt; dass breite Ebenen neben einer Rundung Ebenen bleiben, sichert weiter der
  Breitenvergleich, und die Kantenrichtung (#116) hält fremde Streifen fern.
- **Bleibt:** Bögen aus nur zwei Streifen werden nicht als Rundung erkannt (drei Kreispunkte unterscheiden eine Rundung nicht von einem
  Knick), ebenso Vielecke mit weniger als neun Ecken (45° zwischen den Facetten ist ein Knick, z. B. eine Fase).
- **Wo im Code:** `FaceFinder.Find` (Abschnitt Facetten).
- **Test:** `FaceFinderTests.ArcEndingAtSharpEdges_IsAPartialCylinder(90/3, 30/6)`.

## 118. 3D: Durch eine Wand zoomen ging nicht, der Zoom blieb hängen (0.8.16-beta)

- **Entdeckt:** 31.10.2026, 0.8.16-beta, beim Benutzen an einem Gehäuse (Unterteil, 49,5 × 66,1 × 19,5 mm) bemerkt: durch eine lange
  Seite zoomen, um den Steg hinter dieser Wand zu sehen, ging nicht, und der Zoom blieb irgendwann hängen. **Behoben:** 0.8.17-beta.
- **Wie geprüft:** mit Mausrad-Ereignissen über den Ereignisweg des Fensters (Ansicht von rechts, auf die lange Wand vor dem Steg), jeder
  Schritt protokolliert.
- **Was und warum:**
  1. Orthografisch (voreingestellt) gibt es keinen Kamerastandort; das Mausrad vergrößerte nur bis zur kleinsten Bildhöhe (0,04 mm) und stand
     dann still – das „Hängen“. Durch Wände ging es dort nie.
  2. Der Steg liegt nur 0,7 mm hinter der Innenseite der 4 mm dicken Wand: Durchfliegen in der Perspektive schießt darüber hinaus oder der
     Steg füllt das ganze Bild; der Schnitt mit Umschalt + Mausrad sprang 2 % der Modelltiefe (rund 1 mm) und traf den Spalt nicht.
  3. Der Schnitt drehte mit der Ansicht – nach dem Drehen war die Wand wieder da.
- **Lösung:** Orthografisch zoomt das Rad bis 2 % der Modellgröße; jede weitere Raste nimmt die nächste Wand unter der Maus weg
  (`Walls.ExitOfNextWall`: wo der Strahl das Material verlässt, Schnitt knapp dahinter); Herauszoomen behält den Schnitt. Umschalt + Mausrad
  bewegt den Schnitt um 2 % des sichtbaren Ausschnitts. Der Schnitt steht nach dem Setzen fest im Modell (`ModelViewModel.Section`). Ergebnis
  am Gehäuse: nach ~29 Rasten Schnitt 4,01 mm tief, unter der Maus die Stegfläche bei x = 20,00 mit Normale zur Außenwand; herausgezoomt und
  schräg gedreht ist die lange Wand weg, der Steg frei.
- **Verworfen:** Herauszoomen holt die Wände Schritt für Schritt zurück – dann lässt sich das Freigelegte nie im Ganzen ansehen (bei der
  stärksten Vergrößerung zeigt das Bild nur 1,7 mm).
- **Nicht tun:** Eingaben nur am Modell prüfen statt mit echten Ereignissen; Schritte von Schnitt oder Zoom an die Modellgröße statt an den
  sichtbaren Ausschnitt binden.
- **Wo im Code:** `ModelGlView.OnPointerWheelChanged`/`PeelAt`, `OrbitCamera.Zoom` (`minViewHeight`), `Walls`, `ModelViewModel.Section`/
  `MoveSection`/`PeelTo`, `Box3.Extent`.
- **Test:** `ModelViewTests.Walls_ExitPoints_GoWallByWall`, `Zoom_InOrthographic_StopsAtTheSmallestView`, `BoxExtent_CoversAllCorners`;
  Prüfprogramm `stl-shot <stl> peel`.

## 119. 3D: Flächen wurden ab einem bestimmten Blickwinkel schlagartig fleckig dunkel (0.9.0)

- **Entdeckt:** 31.10.2026, 0.9.0, beim Benutzen bemerkt: ab einem bestimmten Blickwinkel wurde eine Fläche schlagartig dunkel.
  **Behoben:** 0.9.1-beta.
- **Wie bemerkt und geprüft:** Messlauf im Prüfprogramm (`stl-shot <stl> sweep`): Kamera in 2°-Schritten einmal herum und von −80° bis
  +80° gekippt, beide Projektionen, mit und ohne Umgebungsverdeckung; Helligkeit an den 14 größten Flächen (3 × 3 Pixel, nur wo die Fläche
  wirklich sichtbar ist). Dazu Bilder an den auffälligen Winkeln (`angles`).
- **Was und wo:** nur in der Perspektive und nur mit Umgebungsverdeckung: Innenseiten von Wänden, die man flach (unter etwa 10–20°) sieht,
  sprangen um bis zu 51 Helligkeitsstufen je 2° (114 → 62) und wurden fleckig dunkel. Ohne Umgebungsverdeckung an denselben Stellen 2–9 Stufen;
  orthografisch sauber. Die Lichtberechnung selbst (Haupt-, Aufhell-, Himmel-/Bodenlicht, Glanz, Rand, Bodenschatten) ist überall stetig.
- **Warum:** Die Umgebungsverdeckung schätzte die Flächennormale aus den Nachbarpixeln des Tiefenbilds (halbe Auflösung). Bei flachem Blick
  liegen diese Nachbarn in der Tiefe weit auseinander, die geschätzte Normale kippt in die Fläche, die Proben landen im Material – die Wand
  verdeckt sich selbst. Dazu kam ein fester Mindestabstand der Proben, der bei geneigten Flächen kleiner war als der Fehler durch das
  Abtasten des Tiefenbilds an Pixelmitten.
- **Lösung:** Der Tiefendurchgang schreibt die genaue Flächennormale (aus den Ableitungen der Position) in eine zweite Textur; der
  Mindestabstand wächst mit der Neigung (halbe Texelgröße × Steigung); die Verdeckung blendet bei fast streifendem Blick aus
  (`smoothstep(0.02, 0.15, dot(n, v))`); das Glätten mischt nur Nachbarn ähnlicher Tiefe. Ergebnis: die beiden großen Sprünge 51 → 2 und
  41 → 8 Stufen, die übrigen gleich wie ohne Verdeckung (Flächen, die hochkant zur Kamera stehen und nur noch ein Pixel breit sind).
- **Verworfen:** nur der wachsende Mindestabstand – die Flecken blieben (die Fläche wird unter 10° gesehen, die Schätzung der Normale war die
  Hauptursache); die Verdeckung breit ausblenden – dann fehlen die dunklen Ecken an allen schräg gesehenen Wänden.
- **Nicht tun:** Normalen für Bildraum-Effekte aus dem Tiefenbild schätzen, wenn sie sich genau mitschreiben lassen; feste Abstände in
  Bildraum-Verfahren, die von der Neigung abhängen.
- **Wo im Code:** `Shaders.DepthFragment`/`SsaoFragment`/`BlurFragment`/`ModelFragment`, `ModelRenderer.Occlusion` (Normalentextur
  `_aoNormalTex`).
- **Test:** Prüfprogramm `stl-shot <stl> sweep` und `angles` (Bildvergleich, GPU nötig); kein Unittest, weil das Ergebnis nur auf der
  Grafikkarte entsteht.

## 120. 3D: Nach dem Durchzoomen kam man nicht mehr ganz zurück, der Zoom blieb hängen (0.9.0)

- **Entdeckt:** 31.10.2026, 0.9.0, beim Benutzen bemerkt: der Zoom hing weiterhin, wenn man durch eine Fläche zoomte und wieder
  heraus wollte; nach zwei, drei Mal kam man nicht mehr ganz zurück. **Behoben:** 0.9.1-beta.
- **Wie geprüft:** Prüfprogramm `stl-shot <stl> cycle`: dreimal 70 Rasten hinein und wieder heraus bis das ganze Modell im Bild ist, mit
  echten Mausrad-Ereignissen, Maus in der Mitte und seitlich, beide Projektionen.
- **Was und warum:** In der Perspektive skalierte der Zoom Auge und Drehpunkt um den Punkt unter der Maus. Nach dem Durchfliegen liegt die
  nächste Fläche oft dicht vor dem Auge – Herauszoomen vervielfachte nur diesen winzigen Abstand: das Auge bewegte sich kaum, der Drehpunkt
  lief davon, bis der Höchstabstand erreicht war und gar nichts mehr ging (nach 400 Rasten Auge 53 mm vor der Mitte, Drehpunkt 15 m entfernt).
  Der nächste Durchgang begann in diesem verschobenen Zustand. Hinein gab es eine Mindestschrittweite, heraus nicht. Dazu: hinter dem Anker
  wuchs der Schritt hinein mit jedem Schritt (Anteil am Weg zu einem Punkt hinter dem Auge).
- **Lösung:** `OrbitCamera.ZoomPerspective`: das Auge fährt entlang des Strahls unter der Maus, hinein und heraus mindestens die
  Mindestschrittweite; hinter dem Anker geradeaus mit der Mindestschrittweite. Der Drehpunkt behält seine Tiefe (seitlich geht er mit, der
  Abstand nimmt den Rest auf), wird beim Durchfliegen mindestens 8 Mindestschritte vor dem Auge mitgeschoben (sonst stünden Verschieben und
  Schnittschritte still) und beim Herauszoomen auf die Tiefe der Modellmitte zurückgeholt. Orthografisch behält der Drehpunkt ebenfalls seine
  Tiefe. Ergebnis: Perspektive nach 47–58 Rasten wieder die Gesamtansicht, kein Schritt ohne Bewegung, Drehpunkt 0,4–4 mm an der Mitte;
  orthografisch jedes Mal nach 27 Rasten zurück.
- **Verworfen:** nur die Mindestschrittweite heraus – das Auge kam zurück, aber der Abstand zum Drehpunkt wuchs weiter exponentiell, der
  Drehpunkt lief bei seitlicher Maus nach drei Durchgängen 8 m weit weg.
- **Nicht tun:** in der Perspektive den Drehpunkt mit um den Anker skalieren; Zoomschritte nur hinein begrenzen.
- **Wo im Code:** `OrbitCamera.Zoom`/`ZoomPerspective`, Aufruf in `ModelGlView.OnPointerWheelChanged`.
- **Test:** `ModelViewTests.Zoom_InPerspective_ThroughAndBackOut` (schlägt mit dem alten Zoom fehl: „the eye hardly moved back“),
  `Zoom_KeepsThePointUnderTheMouse`, `Zoom_InPerspective_GoesThroughTheSurface`; Prüfprogramm `stl-shot <stl> cycle`.

## 121. 3D: Treppen an Rundungen, Schnittkanten und Kantenlinien (0.10.0)

- **Entdeckt:** 31.10.2026, 0.10.0, beim Benutzen bemerkt: an Kanten und an Rundungen waren Treppen zu sehen.
  **Behoben:** 0.10.1-beta (Qualitätsstufen Mittel und Hoch; Schnell zeichnet bewusst wie vorher).
- **Wie geprüft:** Nahaufnahmen im Prüfprogramm (`stl-shot <stl> edges`), Helligkeit quer über eine Rundung gemessen, Facetten der Zylinder
  gezählt; danach eine Probe mit Vorher/Nachher-Schieber in derselben Ansicht, per Sichtprüfung abgenommen, dazu Differenzbilder.
- **Was und warum:**
  1. *Rundungen:* Jede Facette wurde flach schattiert (Normale aus den Ableitungen der Position). Am Gehäuse alle 2,8–2,9° eine neue Facette –
     je Facette 1 Helligkeitsstufe, im Glanz und bei schrägem Licht 3–5; das Auge verstärkt solche Kanten (Streifen statt Verlauf). Die Form
     selbst war genau (Abweichung vom Kreis 0,3–2,5 µm).
  2. *Schnittkanten:* Der Schnitt verwarf Bildpunkte im Fragment-Shader (`discard`); das wirkt je Bildpunkt, die Kantenglättung (MSAA) greift
     dort nicht – harte Pixeltreppe. Mit geometrischem Abschneiden blieb trotzdem eine Zwei-Pixel-Treppe: die Umgebungsverdeckung (halbe
     Auflösung, bilinear vergrößert) mischte an der Kante die Werte der Fläche dahinter ein.
  3. *Kantenlinien:* 1 px breit bei 4× MSAA – nur vier Abstufungen, fast waagerechte oder senkrechte Linien stufig.
  4. *Verläufe:* 8 Bit je Farbe zeigen in langen Verläufen Stufen von je einem Wert (im Differenzbild als Ringe im Hintergrund sichtbar).
- **Lösung:** `SmoothShading` (Normalen nur für erkannte Zylinder/Freiform mit feinen Facetten, Zylinder exakt radial, Ebenen und Kanten
  zwischen Flächen unverändert), `gl_ClipDistance` statt `discard` (Desktop-OpenGL), Verdeckung an Tiefensprüngen aus dem Texel derselben
  Fläche, Linien als weich auslaufende Bänder, Dithering, wahlweise 8× MSAA. Als Auswahl Schnell/Mittel/Hoch, damit langsame Rechner die
  einfache Darstellung behalten. Ergebnis: Rundung als glatter Verlauf, Schnittkante und Linien glatt; Ebenen ändern sich höchstens um einen
  Helligkeitswert.
- **Verworfen:** fester Knickwinkel über alle Dreiecke (25°) – hätte ein bewusst eckiges Teil (z. B. 16 Seiten) rund und eine flache Fase von
  wenigen Grad weich gezeigt; gefordert ist eine absolut präzise Anzeige. Normalen je Dreiecksecke ohne gemeinsame Eckpunkte – 72 Byte
  je Dreieck statt 18, bei großen Modellen zu viel Grafikspeicher.
- **Nicht tun:** Bildraum-Effekte (Schnitt, Verdeckung) je Bildpunkt entscheiden, wo es geometrisch geht; Rundungen über Flächengrenzen oder
  über grobe Facetten hinweg glätten.
- **Wo im Code:** `Rendering/SmoothShading.cs`, `Shaders` (`ModelVertex`/`ModelFragment`/`DepthFragment`, `SmoothLine*`, `occlusionHere`,
  Dithering), `ModelRenderer` (`RenderQuality`, `Pass`, `HardwareClip`, `UploadSmoothLines`), `ModelViewModel.QualityIndex`/`EnsureSmooth`.
- **Test:** `SmoothShadingTests` (Quader und flache 3°-Kante bleiben flach, feines Rohr radial, grobes Rohr facettiert, Kugel, Stufen);
  Bildvergleich im Prüfprogramm (GPU nötig).

## 122. Tests: seltene NullReferenceException im Avalonia-Dispatcher beim Bau des Hauptfensters (0.10.1-beta)

- **Entdeckt:** 31.10.2026, 0.10.1-beta, bei den 10 Testläufen vor einem Meilenstein (`tools/tests-wiederholen.sh`): Lauf 4 von 10 schlug fehl,
  `PerImageSettingsTests.ChainClosed_WidthTyped_PortraitGetsSameWidth_OwnAspect` – `NullReferenceException` in
  `Dispatcher.RequestForegroundProcessing`, aus `MainViewModel.RequestEditRows` (`Dispatcher.UIThread.Post`) im Konstruktor. **Behoben:** 0.10.2-beta.
- **Wie untersucht:** Die Tests mit `MainViewModel` allein 30-mal: kein Fehler. Belastungsprogramm (16 Threads, je 20 000 Aufträge; dann 300
  frische Prozesse, 16 Threads greifen über eine Schranke gleichzeitig zum ersten Mal zu): kein Fehler – das Fenster ist zu klein, um es so
  zu treffen. Ursache aus dem Quelltext von Avalonia (`Dispatcher.cs`, Konstruktor): `s_uiThread ??= this` steht **vor**
  `ReplaceImplementation(impl)`; bis dahin ist `_impl` null, und `RequestForegroundProcessing` ruft `_impl.Signal()` ohne Prüfung.
- **Was und warum:** Bauen zwei Tests im selben Augenblick ihr erstes Hauptfenster-Modell, legt der eine den Dispatcher an, der andere sieht
  ihn schon als UI-Dispatcher und stellt einen Auftrag hinein, bevor er fertig ist. Nur beim allerersten Zugriff je Testlauf, daher selten
  (etwa einmal in einem Dutzend Läufen); welche Tests sich treffen, hängt von der Reihenfolge ab (neue Testklassen verschieben sie).
  Im Programm tritt es nicht auf: Der Oberflächen-Thread legt den Dispatcher beim Start an, bevor andere Threads laufen.
- **Lösung:** `ImageConverter.Tests/DispatcherSetup.cs` legt den Dispatcher per `[ModuleInitializer]` einmal an, bevor ein Test läuft –
  danach gibt es keinen halb fertigen Dispatcher mehr. **Verworfen:** alle Tests mit Hauptfenster-Modell nacheinander laufen lassen (langsamer,
  und ein neuer Test mit einem anderen Dispatcher-Zugriff stieße wieder darauf); `Post` im Modell absichern (das Programm hat das Problem nicht).
- **Nicht tun:** den Dispatcher in Tests erst nebenbei aus mehreren Threads entstehen lassen; einen einzelnen grünen Testlauf als Beweis nehmen.
- **Wo im Code:** `ImageConverter.Tests/DispatcherSetup.cs`. **Test:** 10 bzw. 20 vollständige Läufe im Release-Modus (`tools/tests-wiederholen.sh`).

## 123. 3D: Knopf „Messen“ in der Spalte in der Höhe abgeschnitten (0.11.0)

- **Entdeckt:** 31.10.2026, 0.11.0, beim Benutzen bemerkt: der Knopf „Messen“ links war in der Höhe abgeschnitten. **Behoben:** 0.11.1-beta.
- **Wie geprüft:** Im Prüfprogramm (`stl-shot <stl> panel`) Höhe des Knopfs und Platzbedarf des Inhalts im echten Fenster ausgelesen.
- **Was und warum:** Die Werkzeugknöpfe der Spalte nutzen den Stil der Kettenschaltfläche (`ToggleButton.chain`); der setzt eine feste Höhe,
  in der Einstellungsspalte (`.settings`) 26 px. Mit 6 px Innenabstand oben und unten und dem Rand blieben 12 px – das Lineal-Symbol mit Text
  braucht 18,5 px. „Anlegen“/„Verschieben“ beim Schnitt saßen ebenso knapp.
- **Lösung:** Diese Knöpfe heben die feste Höhe auf (`Height="NaN"`, Mindesthöhe 30 bzw. 32 px, Innenabstand 5 px); jetzt 20 px Platz für
  18,5 px Inhalt. **Nicht tun:** den Kettenstil für Knöpfe mit Text übernehmen, ohne die Höhe freizugeben.
- **Wo im Code:** `ImageConverter.Viewer3D/Views/ModelPanel.axaml` (Gruppen SCHNITT und MESSEN). **Test:** Prüfprogramm `panel` (Maße im Fenster).

## 124. 3D: Das ✕ im Maß-Etikett löschte das Maß nur bei eingeschaltetem „Messen“ (0.12.0)

- **Entdeckt:** 01.11.2026, 0.12.0, beim Benutzen bemerkt: Maß-Etiketten ließen sich über das ✕ im Etikett nicht löschen, nur links in der Liste.
  **Behoben:** 0.12.1-beta.
- **Was und warum:** `ModelGlView.OnPointerReleased` fragte das Etikett unter der Maus (`LabelAt`) erst hinter der Bedingung „Messen ist
  eingeschaltet“ ab; mit einem anderen Werkzeug oder ohne Werkzeug kam der Klick nie dort an.
- **Lösung:** Ein Klick auf ein Etikett wird vor allen Werkzeugen ausgewertet: beim Drücken nimmt ihn kein anderes Werkzeug, beim
  Loslassen (ohne Ziehen) entfernt er das Maß. **Nicht tun:** Klicks auf Bedienelemente im Bild an den Zustand eines Werkzeugs hängen.
- **Wo im Code:** `ModelGlView.OnPointerPressed`/`OnPointerReleased`. **Test:** Prüfprogramm (Etikett anklicken bei ausgeschaltetem Messen).

## 125. 3D-Bearbeiten: Fallen beim Bau (vor der Übernahme behoben, nie ausgeliefert)

- **Entdeckt:** 01.11.2026 in der Probe für das Bearbeiten, durch Volumen-Gegenrechnung und Durchspielen mit echten Mausereignissen.
  **Behoben:** vor der Übernahme in 0.12.1-beta.
- **Was, warum, Lösung:**
  1. *Zylinder zu grob:* Teilung auf 5 µm Abstand zum Kreis gab einer Bohrung ⌀ 3 mm nur 39 Ecken und 0,4 % zu wenig Querschnitt. Jetzt
     1 µm (86 Ecken, 0,09 %); `SolidEditor.Segments`, Test `RemoveCylinder_AlongEachAxis`.
  2. *Verdeckte Kanten als Bezug:* Beim Bemaßen galt die nächste Modellkante im Bild, auch wenn sie hinter einer Wand lag. Jetzt nur
     eine Kante, die der sichtbare Treffpunkt erreicht (oder am Umriss, wenn nichts getroffen ist); `ModelGlView.SharpEdgeAt`.
  3. *Schmale gezeichnete Flächen:* Ein Klick in eine 0,4 mm breite Fläche lag immer innerhalb von 12 Bildpunkten einer Kante und wurde als
     Kante gewertet. Innen zählt jetzt die Höhe, außer der Klick liegt höchstens 3 Bildpunkte neben einer Kante; `ModelGlView.EditPress`.
  4. *Maske gespiegelt:* Bei Flächen in negativer Achsrichtung läuft die erste (bzw. bei −Z die zweite) Richtung des Flächenrahmens
     rückwärts; die Maskenfelder zeigten dann −Y statt Y. Umgerechnet über `FrameSigns`; Test `MoveFace_Masked_RemovesTheMiddleOfTheRail`.
  5. *Leerer Querschnitt:* Liegt die Trennebene in einer Lücke zwischen Teilen, gibt es nichts hochzuziehen – das C++-Original lieferte
     dann ein leeres Ergebnis, ManifoldSharp nicht; abgefangen in `SolidEditor.ChangeLength` (nur der ferne Teil rückt weiter).
- **Nicht tun:** Werkzeug-Ergebnisse ohne Gegenrechnung des Volumens übernehmen; Bedienung nur über das Modell statt mit echten
  Mausereignissen prüfen (siehe #115); Testpunkte auf verdeckte Geometrie legen (die Treffer sind dann richtig, die Erwartung falsch).

## 126. Öffnen: Ein Bild, dessen Inhalt nicht zur Dateiendung passt, ließ sich nicht öffnen (seit 0.4.1)

- **Entdeckt:** 14.11.2026, 0.12.2-beta, beim Benutzen bemerkt: ein Buchscan mit der Endung „.png“ öffnete nicht. **Behoben:** 0.12.3-beta.
- **Wie bemerkt:** Die Datei war in Wahrheit ein AVIF mit der Endung `.png`. Das Vorschaubild erschien, das Bild selbst nicht:
  „improper image header … ReadPNGImage“. Nachgestellt in einer Probe über `ImageLoader.LoadAsync`.
- **Warum:** `MagickImage.ReadAsync(path)` liest die Bytes selbst und gibt ImageMagick dann das Format nach der Dateiendung vor – der
  PNG-Leser bekam AVIF-Daten. Das Lesen über den Pfad (Vorschaubild, `MagickImageInfo`) erkennt das Format dagegen am Inhalt.
- **Lösung:** `CheckSize` liest den Kopf ohnehin schon mit `MagickImageInfo` und gibt jetzt das dort am Inhalt erkannte Format zurück;
  `LoadAsync` übergibt es in den `MagickReadSettings`. Kein zweites Lesen des Kopfes; ist der Kopf unlesbar, bleibt es beim alten
  Aufruf (ImageMagick meldet dann den eigentlichen Fehler). Verworfen: synchron über den Pfad lesen – verliert das asynchrone Einlesen.
  SVG behält seine eigenen Einstellungen (`VectorSettings`, #108).
- **Nicht tun:** `ReadAsync(path)` ohne Format aufrufen; der Dateiendung trauen (Downloads und Messenger benennen Bilder oft falsch).
- **Wo im Code:** `ImageLoader.LoadAsync`, `ImageLoader.CheckSize`. **Test:** `ImageLoaderProbeTests.ContentNotMatchingExtension_LoadsByContent`
  (JPEG als .png, WebP als .jpg, PNG als .webp – schlägt mit dem alten Code fehl).

## 127. Dunst: zwei Bausteine nach einem fremden Patent durch eigene ersetzt

- **Entdeckt:** 19.11.2026, 0.12.10-beta, bei der Vorbereitung der Veröffentlichung (Lizenz- und Patentprüfung).
  **Behoben:** 0.12.14-beta.
- **Was:** Zwei Bausteine des Dunstfilters folgten der Beschreibung des Patents US 9 305 339 B2 („Multi-feature image haze
  removal“, gültig bis 2034): das Luftlicht als Median der Pixel mit dem höchsten Dunkelkanal (dort Anspruch 10) und der
  Helligkeitsausgleich mit dem Guided Filter („guided brightness scaling“, Anspruch 3). Alle unabhängigen Ansprüche (1, 13,
  18) verlangen ein trainiertes Modell für die Durchlässigkeit, das der Filter nicht hat; die Bausteine wurden trotzdem
  ersetzt, damit nichts im Filter einem fremden Patent folgt. Das Grundverfahren (Dark Channel Prior, US 8 340 461 B2) ist
  wegen nicht bezahlter Gebühren erloschen; für den Guided Filter ist kein Patent bekannt. Weitere Patente und ihre Grenzen:
  `docs/DUNSTFILTER.md`.
- **Lösung:** Luftlicht wie im Grundverfahren: Kandidaten sind die 0,1 % mit dem höchsten Dunkelkanal, ohne übersteuerte
  Pixel, gemittelt wird das hellste Zehntel (`AirLightOf`). Helligkeitsausgleich: Verhältnis der geglätteten Lichtmengen vorher
  und nachher, getrennt für Landschaft und Himmel über die Himmelskarte gewichtet (`BrightnessGain`, Glättung 0,0125 der langen
  Kante); die Anwendung auf CPU und Grafikkarte bleibt gleich (Steigung 0).
- **Gemessen:** Labor mit künstlichem Dunst und bekannter Wahrheit: nirgends schlechter, in der Mitte bei dichtem Dunst besser.
  Farbton einer Wiese unter dünnem Dunst bei Dunst 300: 4,3° statt 5,3°.
- **Verworfen:** Verhältnis je Pixel glätten (Farbton 6,4°, über der Grenze von 6°); dieselbe Glättung wie vorher (0,05: 6,1°);
  Mittel aller Kandidaten statt des hellsten Zehntels (Ferne noch weicher, Labor gleich).
- **Nicht tun:** den Guided Filter für den Helligkeitsausgleich zurückholen oder das Luftlicht wieder über den Median des
  Dunkelkanals bestimmen.
- **Wo im Code:** `Dehaze.AirLightOf`, `Dehaze.BrightnessGain`. **Test:** `DehazeTests` (unverändert grün, besonders
  `ThinHaze_KeepsTheHueOfVegetation`).

## 128. Dunst: dunklerer Fleck in einem gleichmäßigen Feld (Himmelskarte)

- **Entdeckt:** 19.11.2026 in der Testfassung, beim Vergleichen sichtbar: ein elliptischer, dunklerer Fleck mitten in einem
  Feld im Tal. **Behoben:** 0.12.14-beta (der Fehler steckte schon in 0.12.7).
- **Wie gefunden:** Verhältnisbild neu ÷ alt zeigte den Fleck; die Himmelskarte als Bild ausgegeben zeigte an derselben Stelle
  einen „Himmels“-Fleck (Wert 0,7) und daneben einen schwächeren Streifen.
- **Warum:** Die Himmelskarte urteilt örtlich: hell und ohne Struktur = Himmel. Eine glatte, helle Stelle im Feld galt teilweise
  als Himmel und wurde geschützt, also weniger entdunstet. In 0.12.7 war das unsichtbar, weil der Helligkeitsausgleich dort kaum
  wirkte; sobald er deutlicher wirkte, blieb die Stelle dunkler zurück.
- **Lösung:** `DropIsolatedSky`: Eine „Himmels“-Region (zusammenhängend über 0,05), die weder den oberen Rand berührt noch
  mindestens 1 % des Bildes bedeckt, zählt nicht als Himmel. Dazu `SkyColour`: Grün ist nie Himmel. Ein See, der den Himmel
  spiegelt, und Wolken bleiben.
- **Verworfen:** Braun als Nicht-Himmel – ein braunes Feld unter Dunst und der warme Himmel knapp über dem Horizont haben dieselbe
  Farbe und ähnliche Helligkeit, die Regel ließ Sprenkel im Himmel. Die Horizontregel „nur was vom oberen Rand herabhängt“ als
  harte Bedingung – 0.4.39 scheiterte daran, und ein bedeckter Himmel würde komplett entdunstet.
- **Nicht tun:** die Himmelskarte für Folgestufen ändern, ohne sie als Bild auszugeben und am Feld-Fleck-Test zu prüfen.
- **Wo im Code:** `Dehaze.SkyMap`, `DropIsolatedSky`, `SkyColour`. **Test:** `DehazeSceneTests.SkyMap_DropsAnIsolatedSmoothSpotInAField`,
  `SkyMap_AGreenMeadowIsNeverSky` (beide schlagen mit dem alten Code fehl).

## 129. Dunst: bläulicher Streifen im Himmel entlang von Silhouetten

- **Entdeckt:** 19.11.2026, beim Betrachten bemerkt: der Himmel wirkt innen gräulich, neben Bäumen bläulicher. **Behoben:**
  0.12.14-beta (verringert, siehe unten).
- **Wie gemessen:** Sättigung (Oklab C × 100) quer zu einer Baumkante: Original 1,7 an der Kante, 0,9 innen; nach dem Filter 3,2
  an der Kante, 1,4 innen. In einem rund 150 px breiten Streifen wurde der Himmel doppelt so stark gesättigt wie innen.
- **Warum:** Die Strukturkarte wurde nach dem Bandpass isotrop geglättet (Gauß, 1,2 % der langen Kante auf der Schätzkopie,
  beim Panorama ≈ 200 px). Die Struktur der Baumkante lief so in den Himmel daneben; dieser verlor den Himmelsschutz und bekam
  die volle Rückrechnung, Dynamik und Kurve.
- **Lösung:** Strukturmaß und Mittel werden mit dem Guided Filter geglättet (Farb-Führungsbild der Schätzkopie); dazu ein
  Farbkriterium (`SceneMap.SkyAt(x, y, L, a, b)`): Ein Pixel in der Farbe des Himmels in der Nähe zählt für Farbstich, Sättigung,
  Klarheit, Schärfe und Dynamik als Himmel, auch wo die Strukturkarte einen Übergangswert hat. Gemessen: 25–75 px neben den
  Nadeln Sättigung 3,0 → 2,6 (Original 1,6). Den schmalen Ring, den die Kante im Bandpass selbst erzeugt (≈ 10 px auf der
  Schätzkopie), löst die Glättung nicht auf; ihn fängt das Farbkriterium.
- **Nicht tun:** das Farbkriterium nur auf der CPU auswerten – der GPU-Kern trägt es mit (`GpuSkyByColour`); beide Pfade müssen
  dasselbe Bild liefern (`DehazeTests.Dehaze_GpuAndCpu_Agree`).
- **Wo im Code:** `Dehaze.SkyMap`, `SceneMap.SkyAt`, `GuidedColor.Apply`, `Dehaze.Gpu.cs`. **Test:**
  `DehazeSceneTests.Dehaze_SkyNextToASilhouette_IsNotMoreSaturated` (Rand ÷ innen 1,038, vorher 1,055).

## 130. Zielwert („Gleiche Farbe“) mit harter Kante; mehr Luminanz konnte weniger aufhellen

- **Entdeckt:** 19.11.2026, beim Benutzen bemerkt: der Zielwert läuft nicht weich genug aus, sichtbar als harte Kante.
  **Behoben:** 0.12.14-beta.
- **Warum:** Die Verstärkung je Bereich war min(Luminanz, Ziel ÷ Helligkeit), mindestens 1. Jeder Bereich zwischen
  Ziel ÷ Luminanz und dem Ziel wurde auf genau den Zielwert gesetzt – ein ganzes Helligkeitsband gleich hell, mit Knicken an beiden
  Enden; bei Luminanz 103 % fiel die Aufhellung innerhalb eines Helligkeitsbereichs von 0,013 von voll auf null.
- **Lösung:** Die harte Grenze wird über eine kurze, einseitige Verteilung unterhalb des Zielwerts gemittelt (Glocke 6s(1 − s),
  Breite eine halbe Blende): Aufhellung = G(x) − G(x − ln Luminanz). Daraus folgt: nie mehr Aufhellung als die harte Grenze, 0 ab
  dem Zielwert (Lücken zwischen Ästen bleiben geschützt), monoton in der Helligkeit (keine Tonwertumkehr) und in der Luminanz,
  tiefe Schatten bekommen die volle Verstärkung. Bereiche knapp unter dem Zielwert erreichen ihn nur zu etwa 80 %.
- **Verworfen:** eine symmetrische Glocke (Rest über dem Zielwert hellte Himmelslücken an Baumkanten um 8 % auf); ein Auslauf,
  dessen Breite mit der Luminanz wuchs (300 % hellte tiefe Schatten schwächer auf als 200 %); für die Erkennung „was liegt
  dahinter“ bleibt die harte Grenze, sonst wird der Lückenschutz schwächer.
- **Nicht tun:** die Breite des Auslaufs von der Luminanz abhängig machen; einen Rest über dem Zielwert zulassen.
- **Wo im Code:** `LuminanceRegions.TargetGain`, `Spread`, `For`. **Test:** `AdjustTests.TargetGain_IsSoft_Monotonic_AndNeverAboveTheHardLimit`
  (schlägt mit dem alten Code fehl); `MatchTarget_*` und `MatchLuminance_UpTo300_*` erwarten „in Richtung Zielwert“ statt „bis
  zum Zielwert“.

## 131. Entfernen: lange Leitungen quer durchs Bild werden in einem großen Ausschnitt gefüllt (Messung, offen)

- **Entdeckt:** 19.11.2026 (Stand 0.12.14-beta), beim Erstellen der Beispielbilder für die Startseite: Strommast und Leitungen in
  einem Foto mit 4288 × 2848 px entfernt. Kein Fehler im engeren Sinn, keine Codeänderung.
- **Was:** Schräge Striche über das ganze Bild haben große Rahmen; `Inpainter.Pieces` fasst sie zu einem Stück zusammen, und
  dessen Ausschnitt wird auf 512 × 512 verkleinert (hier etwa 8-fach). Die Füllung ist in voller Auflösung weich; neben dünnen
  Markierungen bleiben leichte Schatten oder helle Schlieren. In Bildschirmgröße (etwa 1200 px) sieht das Ergebnis sauber aus.
- **Gegenprobe – abschnittsweise füllen:** Dieselben Striche je Kachel (320 px) geschnitten und Kachel für Kachel gefüllt: Das
  Modell setzte die Leitungen von den noch ungefüllten Nachbarkacheln her fort und malte sie fast vollständig wieder hin.
  Lange, zusammenhängende Markierungen müssen also in einem Zug gefüllt werden, wie `Pieces` es tut.
- **Was half:** die Striche eng an jeder Leitung entlang (Doppelseile einzeln, nicht breiter malen – breitere Striche brachten
  mehr helle Schlieren) und ein zweiter, kurzer Durchgang nur über die Reste; der hat kleine Rahmen und wird scharf gefüllt.
- **Nicht tun:** lange Markierungen in Kacheln zerlegen, die nacheinander gefüllt werden.
- **Offen:** ein Weg, lange Markierungen in einem Zug, aber mit feinerem Ausschnitt zu füllen (z. B. den Ausschnitt entlang des
  Strichs statt als Rechteck).
- **Wo im Code:** `Inpainter.Pieces`, `CropAround`. **Test:** keiner (Messung mit einem Prüfprogramm im lokalen Testordner).

## 132. 3MF aus einem Slicer ließ sich nicht öffnen („keine gültigen Dreiecke“)

- **Entdeckt:** 19.11.2026 in 0.12.15-beta, vom Benutzer gemeldet: eine heruntergeladene Figur als 3MF (aus einem Slicer
  gespeichert, rund 500 000 Dreiecke) ließ sich nicht öffnen. **Behoben:** 0.12.16-beta.
- **Was:** Meldung „Die 3MF-Datei enthält keine gültigen Dreiecke“, obwohl das Archiv ein vollständiges Netz enthält.
- **Warum:** Die Datei nutzt die Produktionserweiterung von 3MF: Das Hauptteil `3D/3dmodel.model` enthält nur ein Objekt mit
  einem Bauteil `<component p:path="/3D/Objects/object_1.model" objectid="1"/>` und den Bauplatz; das Netz liegt in diesem
  zweiten Teil. Der Leser las nur das Hauptteil und suchte Objekt 1 dort – nichts gefunden, nichts platziert. Die Tests
  hatten nur Dateien mit einem Teil, wie sie Konstruktionsprogramme schreiben.
- **Lösung:** Objekte werden je Teil verwaltet (Schlüssel Teil + ID, denn dieselbe ID kann in zwei Teilen verschiedene Objekte
  meinen). `p:path` an Bauteilen und Bauplätzen nennt den Teil, Bauteile ohne `p:path` meinen den Teil, in dem sie stehen;
  jeder verwiesene Teil wird nach dem Hauptteil genau einmal gelesen. Teilnamen werden wie im Paketformat ohne Rücksicht auf
  Groß- und Kleinschreibung verglichen, Prozentzeichen aufgelöst; eine abweichende Einheit eines Teils wird umgerechnet. Die
  Größengrenze gilt für alle Teile zusammen, der Fortschritt läuft über alle Modellteile. Fehlt ein verwiesener Teil und bleibt
  nichts übrig, nennt die Meldung den Teil.
- **Nicht tun:** Objekt-IDs über Teile hinweg zusammenwerfen; nur das Hauptteil lesen und andere `.model`-Einträge
  ungeprüft dazunehmen (Teile ohne Verweis gehören nicht zum Modell).
- **Wo im Code:** `ThreeMfReader` (`Read`, `ModelDocument`, `PartName`, `FindEntry`). **Test:**
  `ThreeMfReaderTests.ProductionExtension_ObjectsInOtherParts_ArePlaced`, `…_PartInAnotherUnit_IsConverted`,
  `…_MissingPart_NamesThePart` (alle drei schlagen mit dem alten Leser fehl); dazu die echte Datei im Prüfprogramm
  (0,6 s, geschlossenes Netz, 3 252 Flächen).

## 133. Druck: verkleinerte Bilder mit 72 ppi

- **Entdeckt:** 20.12.2026 in 0.12.36-beta bei der Durchsicht des Druckwegs (Frage des Benutzers nach Filter und DPI beim
  Skalieren). Vorhanden seit dem Druckdialog (0.4.10). **Behoben:** 0.12.37-beta.
- **Was:** „Jedes in seiner Größe“ mit „Zu große Bilder verkleinern“: Ein Foto, das in der Datei 72 DPI angibt (üblich bei
  Kamera- und Handyfotos, und die Vorgabe ohne Angabe), ist in seiner Druckgröße über einen Meter breit und wird auf das Blatt
  verkleinert. Gedruckt wurde es dann mit 72 Bildpunkten pro Zoll, obwohl das Original genug Pixel für 300 und mehr hat –
  sichtbar grob.
- **Warum:** `RenderForPrint` verkleinerte bei `Placement.Scale < 1` die Pixelzahl der Exportgröße um denselben Faktor („gleiche
  DPI“). Die DPI der Datei bestimmte so die Druckauflösung. Nur die Girlande rechnete mit mindestens 300 DPI.
- **Lösung:** Jedes Bild wird für seine gedruckte Größe mit der Druckauflösung aus dem Druckfenster gerechnet (300 ppi
  voreingestellt, 600 wählbar), in einem Schritt aus dem Original – nie aus der Exportgröße. Der Filter richtet sich nach der
  Richtung (Lanczos3 beim Verkleinern, Mitchell beim Vergrößern), nicht nach dem Verfahren für den Export; KI-Scaler werden
  beim Druck nicht benutzt (zu langsam). Verworfen: „mindestens 300 DPI“ nur beim Verkleinern – dann hinge die Auflösung je nach
  Bild weiter an der Datei-DPI, und der Druck wäre nicht vorhersagbar.
- **Nicht tun:** die Pixelzahl für den Druck aus der Exportgröße und `Scale` ableiten; die DPI der Datei als Druckauflösung
  nehmen.
- **Wo im Code:** `PrintDocument.RenderForPrint`, `PrintDocument.PrintFilter`, `PrintDialogViewModel.PrintDpi`. **Test:**
  `PrintDocumentTests.ShrunkPlacement_KeepsThePrintResolution_NotTheDpiOfTheFile` (alter Code: 227 × 170 statt 945 × 709 px),
  `…Dpi600_DoublesThePixels`, `…OwnSize_AtThePrintResolution_KeepsTheExportPixels`, `…PrintFilter_…`; dazu das Prüfprogramm
  mit zwei PDFs im echten Druckfenster (300 bzw. 600 ppi laut `pdfimages`).

## 134. Druck: „Zentrieren“ verschob die Gruppe auf dem Blatt statt die Bilder zueinander auszurichten

- **Entdeckt:** 20.12.2026 in 0.12.38-beta, vom Benutzer gemeldet. **Behoben:** 0.12.39-beta.
- **Was:** Die Haken „Zentrieren waagerecht/senkrecht“ schoben bei „Mehrere pro Seite“ alle Bilder einer Seite als Block in die
  Blattmitte. Ein schmales Bild unter einem breiten blieb links bündig, ein flaches neben einem hohen oben bündig – gewünscht
  war genau das Gegenteil: die Bilder **zueinander** mittig, die Lage auf dem Blatt bestimmen Rand und Abstände.
- **Warum:** Wunsch missverstanden („jetzt sind sie linksbündig“ meinte die Bilder untereinander, nicht die Gruppe am Rand).
- **Lösung:** `PrintAlignment` (Core) zerlegt die Seite rekursiv entlang durchgehender Lücken in Spalten und Reihen und
  zentriert jede Zelle in der Breite ihrer Spalte bzw. der Höhe ihrer Reihe; die Gruppe bleibt, wo die Packung sie hingelegt
  hat. Eine Grenze zählt nur bei einer Lücke von mindestens dem Bildabstand – sonst könnte ein verschobenes Bild einem anderen
  zu nah kommen. Die Girlande richtet die Bilder einer Reihe auf deren Mittellinie aus und die Reihen zueinander; ihr Block
  bleibt wie bisher in der Blattmitte. Verworfen: jedes Bild in dem freien Rechteck zentrieren, in das der Packer es gelegt hat
  – die Reste dieses Rechtecks belegen andere Bilder, es käme zu Überlappungen.
- **Nicht tun:** die Gruppe auf dem Blatt verschieben, wenn „zentrieren“ gemeint ist; eine Spaltengrenze bei einer Lücke unter
  dem Bildabstand annehmen.
- **Wo im Code:** `PrintAlignment.Centre`, `PrintLayout.PackOnce`, `PrintLayout.GarlandRows`. **Test:**
  `PrintLayoutTests.Centre_…` (schmales unter breitem, flaches neben hohem, verschachtelt, aus/ohne Lücke, Lücke unter dem
  Bildabstand), `…SeveralPerPage_StayAtTheTopLeft_TheCentringIsRelative`, die Zufallstests (Rand, Abstand, gerade Schnitte mit
  eingeschaltetem Zentrieren), `GarlandLayoutTests.Rows_CentredRelativeToEachOther_…`, `…Columns_CentringFollowsTheDirection`.

## 135. Oberfläche: Symbole der Zauberstab-Knöpfe unsichtbar (`Path` mit Farbe vom `ContentPresenter`)

- **Entdeckt:** 26.12.2026 beim Bau des Zauberstabs (0.12.43-beta), vor der ersten Veröffentlichung, auf der Aufnahme des
  Prüfprogramms: die drei Modusknöpfe waren leer. **Behoben:** im selben Stand, vor dem Commit.
- **Was:** Die Symbole (Neu, Hinzufügen, Abziehen) waren als `Path` mit `Fill="{Binding $parent[ContentPresenter].Foreground}"`
  gezeichnet – damit sie beim gewählten Knopf die Akzentfarbe annehmen, die der Stil auf den `ContentPresenter` setzt. Die
  Bindung lieferte nichts, der Pfad blieb ohne Füllung.
- **Warum:** Die Farbe des gewählten Zustands setzt der Stil als `TextElement.Foreground` im Template; ein `Path` erbt diese
  Eigenschaft nicht, und die Bindung an den Vorfahren griff hier nicht.
- **Lösung:** `PathIcon` statt `Path`: Es hat `Foreground` als geerbte Eigenschaft und nimmt die Farbe des Knopfs – auch die
  Akzentfarbe des gewählten – von selbst an. Verworfen: feste Farbe (`DynamicResource`) – dann zeigte der gewählte Knopf keine
  Akzentfarbe.
- **Nicht tun:** Symbole in Knöpfen als `Path` mit Bindung an `$parent[ContentPresenter].Foreground` färben; ohne Aufnahme des
  echten Fensters annehmen, dass ein Symbol sichtbar ist.
- **Wo im Code:** `BackgroundPanel.axaml` (Gruppe „ZAUBERSTAB“), Stil `Button.toolmode` in `Styles/Controls.axaml`. **Test:**
  Prüfprogramm im unsichtbaren Fenster, Aufnahme `zauberstab-gespiegelt.png` (Symbole sichtbar, gewählter Knopf in Akzentfarbe).

## 136. Zauberstab: weicher Rand über den Abstand zur Kante machte aus jedem Rauschpixel einen Fleck

- **Entdeckt:** 26.12.2026 beim Bau des weichen Rands (0.12.44-beta), vor der Veröffentlichung, im Tempo-Lauf des
  Prüfprogramms: Mit 40 bzw. 100 px weichem Rand sank der Anteil der Auswahl auf einem verrauschten 24-MP-Bild von 99,9 % auf
  99,7 bzw. 99,2 %, obwohl ein weicher Rand die Fläche kaum ändern dürfte. **Behoben:** im selben Stand, vor dem Commit.
- **Was:** Der erste Entwurf von `MagicWand.Feather` rechnete je Pixel den genauen Abstand zur Kante der Auswahl (euklidische
  Abstandstransformation) und legte darüber eine S-Kurve der eingestellten Breite. Jeder einzelne Pixel, den Rauschen aus einem
  ausgewählten Hintergrund herausnimmt, bekam so einen eigenen Rand: Aus einem Pixel wurde ein Fleck so breit wie der Rand, in
  der Mitte nur zur Hälfte entfernt – nach dem Entfernen halbdurchsichtige Flecken überall im Hintergrund.
- **Warum:** Der Abstand zur Kante kennt keine Fläche; ein Pixel ist für ihn eine ebenso gute Kante wie der Umriss des Motivs.
- **Lösung:** Weichzeichnen der Auswahl mit einem Dreieckskern der eingestellten Gesamtbreite (zwei Kastenfilter halber Breite je
  Zeile und Spalte, laufende Summen, Rand des Bildes fortgesetzt). An einer geraden Kante läuft der Wert über genau diese Breite
  aus, die Mitte auf der Kante; ein einzelner Pixel bleibt eine Delle von (2 / Breite)², bei 20 px also 1 %. Die Zeit hängt nicht
  von der Breite ab. Verworfen: kleine Inseln vor dem Abstand entfernen – eine willkürliche Grenze, und dünne Teile bekämen
  trotzdem einen Rand voller Breite; Gauß-Weichzeichner – kein fester Rand, der eingestellte Wert wäre keine Breite.
- **Nicht tun:** eine weiche Auswahlkante aus dem Abstand zur Kante rechnen; einen weichen Rand nur an einer glatten
  Testfläche prüfen, nicht auch an einem verrauschten Bild.
- **Wo im Code:** `MagicWand.Feather`, `BoxRows`; verwendet von `BackgroundViewModel.Soften` und `BackgroundRemover.Compose`
  (Parameter `soft`). **Test:** `MagicWandTests.Feather_LetsSinglePixelsFade_InsteadOfGrowingAnEdgeAroundThem` (alter Entwurf:
  0,46 statt ≥ 0,98), `…Feather_FadesOverTheGivenWidth_HalfInsideHalfOutside`, `…SoftEdge_IsTakenAsSet_…`; Prüfprogramm
  `zauberstab-tempo` (Anteil bleibt 99,9 %).

## 137. Zauberstab: bei weichem Rand 0 heller Schleier um Schrift (Kantenverfeinerung mit unpassender Auswahl)

- **Entdeckt:** 26.12.2026 in 0.12.45-beta, vom Benutzer gemeldet („bei Schrift trotzdem unscharf“, weicher Rand auf 0 px;
  benutzt ohne Modell zum Entfernen und Unscharfmachen). Die Kante war seit dem Zauberstab (0.12.43-beta) so. **Behoben:**
  0.12.46-beta.
- **Was:** Nach „Auswahl entfernen“ blieb um dunkle Schrift auf hellem Grund ein heller Schleier stehen: Der Hintergrund neben
  den Buchstaben bis 20 % deckend, auf einem 24-MP-Foto etwa 18 px breit, bei kleinen Bildern noch 6 px – die Schrift wirkte
  unscharf, obwohl der Regler auf 0 stand. Beim Unscharfmachen derselbe Kranz, in dem das scharfe Foto durchschien. Auf großen
  Bildern bewirkte außerdem ein weicher Rand von 1–2 px gar nichts (kleiner als ein Pixel des Rechenrasters).
- **Warum:** Bei 0 gab die Auswahl den Pixeln an ihrer Kante den Anteil ausgewählter Nachbarn (3 × 3), sonst 1 oder 0. Der
  Guided Filter in `Compose` passt die Maske linear an die Farben der Führung an. An den geglätteten Buchstabenrändern passte
  das nicht (ein zu 70 % weißer Pixel bekam 1/3 oder 0 statt 0,7); der Filter verteilte den Fehler über sein ganzes Fenster
  (σ 2 Rasterpixel, Reichweite etwa 3σ) – auf dem 24-MP-Raster also 18 Pixel des Fotos. Zweite, kleinere Ursache: Die Führung
  wurde mit Lanczos verkleinert; neben harten Kanten zwischen zwei Farben schoss sie über in Farben, die das Foto nicht hat, und
  auch mit passender Auswahl blieben dort 2–4 % auf 7 px stehen (Schwarz auf Weiß fiel nicht auf: dort schneidet der
  Wertebereich das Überschießen ab).
- **Wie gefunden:** Nachgestellt mit Schrift, Balken und Linien auf 24 MP und auf 1500 × 1000 (Prüfprogramm im lokalen
  Testordner). Die Kantenverfeinerung mit der aus dem Foto berechneten Deckung als Eingabe ergab Kantenfehler 0,013 statt 0,106 –
  also lag der Fehler in der Eingabe, nicht im Filter (σ 1 oder ε 10⁻⁵ änderten wenig).
- **Lösung:** `MagicWand.Matte` gibt den Pixeln zu beiden Seiten der Grenze den Anteil Hintergrund, den ihre Farbe zeigt:
  Hintergrundfarbe = Mittel der ausgewählten Pixel im 7 × 7-Feld, Motivfarbe = Mittel der nicht ausgewählten, die am weitesten
  davon entfernt sind (ab drei Vierteln des größten Abstands), Anteil = Lage auf der Strecke in sRGB (dem Raum des Filters). Weicht
  die Motivfarbe kaum mehr als die Toleranz vom Hintergrund ab (Rauschen, Verlauf), bleibt der 3 × 3-Anteil, dazwischen wird
  übergeblendet. `BackgroundRemover.Guide` verkleinert mit Kastenfilter. Gemessen (Schrift auf Weiß, 24 MP): Kantenfehler
  0,106 → 0,014, Schleier im Mittel 0,015 → 0,001; Grün gegen Rot (3000 × 2000): Rest neben der Kante 0,18 → 0,008, innen
  0,96 → 0,99; starkes Rauschen: gleich viele blasse Punkte wie vorher. Mit Modell (BiRefNet lite, Rechteckkante) durch die
  Führung außen 59 → 52, innen fehlend 37 → 22. Ein weicher Rand ist mindestens ein Rasterpixel breit (`FeatherMinimum`, 3 px auf
  24 MP); schmalere Werte rasten auf 0 oder diesen Wert, die Anzeige zeigt, was gerechnet wird. Der weiche Rand zeichnet die
  fotogenaue Kante weich (`Edge`, früher `Soften` auf der rohen Auswahl). Die Glättung der Auswahl (`smooth`) entfiel.
  Verworfen: σ oder ε des Filters verkleinern (kaum Wirkung, die Eingabe blieb falsch); ohne Schwelle für Rauschen (aus
  einzelnen Rauschpixeln wurden deckende Punkte bis 0,98 statt 0,34); die Kante ohne Filter direkt in voller Auflösung schneiden
  (müsste Zauberstab und Maske neu aufteilen, das Ergebnis mit passender Eingabe ist schon so gut wie ideal).
- **Nicht tun:** dem Guided Filter eine harte oder räumlich gemittelte Auswahl geben und auf die Verfeinerung hoffen; eine
  Führung für einen linearen Filter mit überschießendem Filter verkleinern; Kanten nur an Schwarz auf Weiß prüfen.
- **Grenze:** Wo das Foto keine Kante hat (mitten in einem Verlauf), macht der Filter aus dem Schnitt weiter einen Übergang über
  sein Fenster; Striche dünner als ein Rasterpixel kommen etwas kräftiger heraus (0,6 → 0,9), bleiben aber scharf.
- **Wo im Code:** `MagicWand.Matte`, `MagicWand.Tolerance`, `WandImage.Rgb`; `BackgroundRemover.Guide`, `RegionRgb`;
  `BackgroundViewModel.Edge`, `FeatherMinimum`, `OnWandFeatherChanged`. **Test:** `MagicWandTests.HardEdge_FollowsThePhoto_WithoutAVeilAroundDarkText`
  (alte Auswahl: Schleier 0,08 statt ≤ 0,01), `…HardEdge_BetweenTwoColours_HasNoVeil_TheGuideNoForeignColours` (Lanczos:
  Führung jenseits von Grün), `…Matte_GivesAntiAliasedPixels_TheirShareOfBackground`, `…Matte_KeepsNoiseFaint_ButRealDetailsSubject`;
  Prüfprogramm „zauberstab“ (Export bei 0 px: 899 → 0,008, 900 → 0,988; Regler rastet von 1 auf 2 px).

## 138. Zauberstab: „Auswahl entfernen“ holte das vorher Entfernte zurück

- **Entdeckt:** 26.12.2026 in 0.12.46-beta, vom Benutzer gemeldet („muss mit dem Bild weitergearbeitet werden, wo die Sachen
  entfernt wurden“). So seit dem Knopf „Auswahl entfernen“ (0.12.44-beta). **Behoben:** 0.12.47-beta.
- **Was:** Erst den Hintergrund entfernt, dann mit einem neuen Klick eine zweite Fläche ausgewählt und entfernt: Die zweite war weg,
  der Hintergrund wieder da. Während der Rechnung erschien kurz das Original. Beim Beheben kamen zwei weitere Fehler zutage:
  Zwischen zwei Flächen verschiedener Farbe blieb eine dünne, halb sichtbare Linie (bis 12 % deckend, auch bei zwei Klicks mit
  Umschalt in einer Auswahl), und eine Projektdatei mit drei Versuchen rechnete den Hintergrund nach dem Laden doppelt.
- **Warum:** Der Hintergrund-Schritt wird vom Bild vor dem Schritt neu gerechnet und ersetzt den vorigen – richtig für „noch einmal
  mit anderem Modell“, falsch für „und jetzt noch das“. Er kannte nur die aktuelle Auswahl, und die ersetzt ein Klick mit „Neu“.
  Die Linie: Mischpixel an der Grenze liegen farblich zwischen beiden Flächen, außerhalb der Toleranz beider Klicks. Die
  Projektdatei: `LiveSteps` erkannte einen ersetzten Versuch nur, wenn er vom Bild des direkt vorhergehenden Eintrags ausging; ab
  dem dritten Versuch traf das nicht mehr zu (auch bei Hintergrund – KI – Hintergrund – KI – Hintergrund).
- **Lösung:** Der Schritt merkt sich alle entfernten Auswahlen mit ihrem weichen Rand (`BackgroundStepSpec.WandBefore`, `WandPasses`).
  Ein Klick mit „Neu“ nach dem Entfernen beginnt eine weitere, alles andere ändert die zuletzt entfernte (`KeptSelections`). Eine
  weitere ist ein eigener Schritt für Strg+Z (`replaces: false`), eine geänderte ersetzt nur sich selbst. Gerechnet wird alles
  gemeinsam vom Bild davor: Vereinigung der Auswahlen, Fugen schließen (`CloseSeams`), eine Kante (`Matte`), weiche Ränder je
  Pixel gemischt (`Merge`). Nacheinander entfernt ist damit pixelgleich mit auf einmal ausgewählt. Das Bild davor wird nur noch
  gezeigt, wenn das Modell wirklich neu erkennt. `StepChain.Live` vergleicht auch das Ausgangsbild der Versuche.
- **Verworfen:** auf dem ausgeschnittenen Ergebnis weiterrechnen (Kanten aus halb durchsichtigen Pixeln mit Füllfarbe, das Modell
  bekäme ein ausgeschnittenes Bild); je Auswahl eine eigene Kante und davon der größere Wert (Linie bis 14 % zwischen den Flächen)
  oder die Summe (dieselbe Fläche zweimal entfernt fraß in das Motiv); jede Auswahl für sich weichzeichnen (halb sichtbarer
  Streifen zur schon entfernten Fläche hin); weiche Ränder nach der nächsten ausgewählten Stelle zuordnen (eine mitgewählte Linie
  Mischpixel machte die scharfe Kante eines anderen Motivs weich, 0,88 statt 0,98 – daher zählen innere Pixel 50-fach).
- **Nicht tun:** in einem Schritt, der seinen Vorgänger ersetzt, nur die aktuelle Eingabe speichern; Masken mit weichen Kanten über
  Größtwert oder Summe vereinigen; Ketten von Versuchen nur mit zwei Gliedern prüfen.
- **Grenze:** Jede dazugekommene Auswahl hält für Strg+Z ein Bild im Speicher (24 MP rund 200 MB). Ältere Versionen lesen aus einer
  neuen Projektdatei nur die zuletzt entfernte Auswahl.
- **Wo im Code:** `BackgroundStepSpec`, `WandPass`, `StepChain.Live` (`StepSpecs.cs`); `BackgroundViewModel.KeptSelections`,
  `WithWand`, `Edge`, `WandClick`, `Run`; `MagicWand.CloseSeams`, `Merge`; `BackgroundRemover.SoftMark`; `ProjectWandPass`.
  **Test:** `MagicWandTests.NewSelection_KeepsWhatWasRemovedBefore_ChangingTheLastOneReplacesIt`,
  `…RemovedOneAfterTheOther_EverythingStaysRemoved_TheBorderBetweenLeavesNoLine`,
  `…RemovedOneAfterTheOther_IsTheSameAsSelectedAtOnce`, `…SameAreaRemovedAgain_DoesNotEatIntoTheSubject`,
  `…EachSelection_KeepsItsOwnSoftEdge`, `…CloseSeams_FillsMixedPixelsBetweenTwoBackgrounds_NotStrokes`,
  `…Merge_KeepsEachSoftEdgeWhereTheSubjectIs_AndLeavesNoStripBetweenTheAreas`,
  `…Merge_StrayLineOfASoftSelection_DoesNotSoftenAnotherEdge`;
  `ProjectStepsTests.EarlierMagicWandSelections_SurviveSavingAndReading_WithTheirSoftEdges`,
  `…LiveSteps_NewAttemptReplacesTheOneBefore_HoweverManyThereWere` (alte Regel: `[1, 2]` statt `[2]`); Prüfprogramme
  „zauberstab-folge“ und „folge-projekt“ (24 MP: drei Flächen nacheinander, Rückgängig, Projektdatei ohne abweichende Werte).

## 139. Zauberstab: Toleranz-Regler ohne Wirkung nach dem Umkehren

- **Entdeckt:** 28.12.2026 in 0.12.47-beta, beim Umbau des Knopfs „Umkehren“ zu „Auswahl umkehren“ im Code gesehen. So seit dem
  Zauberstab (0.12.43-beta). **Behoben:** 0.12.48-beta.
- **Was:** Motiv angeklickt, umgekehrt, dann an der Toleranz gezogen: Die Auswahl blieb stehen, obwohl der Hinweis am Regler sagt,
  dass sie ihm folgt. Ebenso „Aufnahme“ und „Nur zusammenhängende Fläche“.
- **Warum:** `RetuneLastClick` sah nur den letzten Schritt an und tat nichts, wenn er „umkehren“ war.
- **Lösung:** Die Regler ändern den letzten *Klick* und lassen die Schritte danach stehen. `WandSelector` merkt sich dazu den Stand
  vor dem letzten Klick statt vor dem letzten Schritt; sonst würden bei jeder Reglerbewegung alle Klicks neu gerechnet.
  Seit 0.12.49-beta gehören die Regler zur gewählten Farbe der Liste, und `WandSelector` merkt sich die Fläche jeder Farbe.
  Verworfen: den Regler nach dem Umkehren sperren – gerade beim angeklickten Motiv muss man die Toleranz nachstellen können.
- **Nicht tun:** den letzten Schritt mit dem letzten Klick gleichsetzen (auch „Letzter Klick“ stellt die Regler auf den letzten Klick).
- **Wo im Code:** `BackgroundViewModel.RetuneChosen`, `WandSelector.Select`. **Test:**
  `MagicWandTests.ColourList_AddedFirstThenTakenAway_EachWithItsOwnSettings`, `…Selector_GivesTheSameAsComputingFromScratch`;
  Prüfprogramm „zauberstab“ (Toleranzen nach dem Umkehren auf 100 und zurück: die Auswahl folgt).

## 140. Zauberstab: Toleranz zu grob – ein paar Prozent mehr, und das ganze Blatt ist ausgewählt

- **Entdeckt:** 28.12.2026 in 0.12.48-beta, vom Benutzer gemeldet (rote Schrift auf fotografierten Arbeitsblättern: „bei 6 % mehr“
  kam das ganze Blatt mit). So seit dem Zauberstab (0.12.43-beta). **Behoben:** 0.12.49-beta.
- **Was:** Mit kleiner Toleranz war nur ein Teil der Schrift ausgewählt, ein kleines Stück am Regler weiter schon das Papier.
  Gemessen an sechs Fotos (je 24 Klicks auf kräftiges Rot, Median): Bevor 0,1 % des Papiers mitkam, waren auf vier davon nur
  60–68 % der roten Schrift erreichbar, auf zwei 96–100 %.
- **Warum:** Verglichen wurde ein Abstand für Farbton und Helligkeit zusammen (Oklab, drei Achsen). Rote Tinte auf Papier ist kaum
  dunkler als das Papier; im Farbton sind beide nur 0,06–0,12 auseinander. Innerhalb der Schrift schwankt dagegen die Helligkeit
  stark (dünne und dicke Striche, Schatten). Eine Grenze, die alle Striche fasst, ist dann weiter als der Weg zum Papier. Der
  Regler selbst war fein genug – es gab keine richtige Stellung.
- **Lösung:** zwei Toleranzen (`WandTolerance`), Farbton mit Sättigung (Ebene a, b) und Helligkeit (L), jede mit eigener Grenze.
  Damit sind mit Helligkeit 60 auf fünf der sechs Fotos 90–100 % der Schrift erreichbar, auf dem schwierigsten 74 % statt 68 %, und
  die Farbton-Toleranz lässt einen weiten Bereich, in dem nur die Schrift ausgewählt ist (auf einem Foto 20–36, auf einem anderen 20–44). Dazu eine Liste, in der jede Farbe ihre eigenen
  Toleranzen hat, und der Farbkreis am Mauszeiger: An dünnen Strichen traf ein Klick leicht einen Mischpixel statt der Tinte.
  Ältere Projektdateien haben nur einen Wert; er gilt dort wie früher für beides zusammen, das Ergebnis bleibt gleich.
- **Verworfen:** den einen Regler feiner stufen (keine Stellung trennt beides); die Farbe im gemeinsamen Abstand stärker gewichten
  (trennt ähnlich gut, aber niemand kann einstellen, wovon er mehr oder weniger braucht).
- **Nicht tun:** Farbton und Helligkeit wieder zu einem Abstand verrechnen; beim Lesen alter Projekte aus dem einen Wert zwei machen.
- **Grenze:** Sehr blasse Tinte liegt im Farbton so nah am Papier, dass auch getrennte Toleranzen nur einen Teil fassen (eines der
  sechs Fotos); dort mehrere Farben mit kleiner Toleranz hinzufügen und das Papier abziehen.
- **Wo im Code:** `WandTolerance`, `MagicWand.Area`, `Matte`; `BackgroundViewModel.WandList.cs`; `CropView.Swatch.cs`;
  `ProjectWandStep.Lightness`. **Test:** `MagicWandTests.RedWriting_OnPaperInUnevenLight_CanBeSelectedWithoutThePaper` (mit der
  gemeinsamen Toleranz gibt es keine Stellung, die besteht), `…Tolerances_AreQuadratic_FromNothingToEverything`,
  `…JointTolerance_AsInOlderProjectFiles_ComparesTheDistanceOfBothTogether`, `…TakenAway_StaysAway_WhenAnotherColourIsWidened`,
  `ProjectStepsTests` (Helligkeit gespeichert, ältere Datei ohne sie); Prüfprogramm „wand-liste“ (27 Zeilen, Farbkreis).

## 141. Stapelüberlauf durch eine Eigenschaft, die den eigenen Datensatz liefert

- **Entdeckt:** 28.12.2026 beim Bau der zwei Toleranzen (0.12.49-beta), vor der Veröffentlichung: Das Prüfprogramm gab einen Klick als
  Text aus und brach mit „Stack overflow“ ab. **Behoben:** 0.12.49-beta.
- **Warum:** `ToString` eines `record` schreibt alle öffentlichen Eigenschaften hin. `WandTolerance.Split` gab wieder eine
  `WandTolerance` zurück, deren Text wieder `Split` enthielt – ohne Ende. Ein Stapelüberlauf beendet das Programm, `catch` hilft nicht.
- **Lösung:** eine Methode (`Separate()`); Methoden stehen nicht im Text.
- **Nicht tun:** in einem `record` öffentliche Eigenschaften anlegen, die denselben Typ berechnen (statische sind ungefährlich).
- **Wo im Code:** `WandTolerance.Separate`. **Test:** `MagicWandTests.Tolerance_AsText_DoesNotCallItself`.

## 142. Test: „fehlgeschlagenes Druckbild wird neu gerechnet“ fiel unter Last durch

- **Entdeckt:** 28.12.2026 in 0.12.49-beta, voller Testlauf bei stark ausgelastetem Rechner (Last 70 auf 32 Threads): einmal
  `Assert.Throws` ohne Fehler, sonst immer grün. So seit dem Vorberechnen (0.12.41-beta). **Behoben:** 0.12.50-beta. Nur der Test
  war betroffen.
- **Warum:** Der Test rief erst `Request`, dann `Get` und erwartete von `Get` den Fehler. Kam `Get` erst dran, nachdem die
  Berechnung schon gescheitert war (nach 5 ms), rechnete `PrintRenderCache` sie wie vorgesehen neu, und es gab keinen Fehler mehr.
- **Lösung:** Die Berechnung wird angehalten, bis `Get` auf sie wartet (`FakeRender.Hold`). Mit 200 ms Verzögerung vor `Get`
  fällt der alte Test immer durch, der neue nie.
- **Nicht tun:** in Tests darauf bauen, dass der nächste Aufruf schneller ist als eine Hintergrundaufgabe.
- **Test:** `PrintRenderCacheTests.Failed_IsComputedAgainWhenPrinting`.

## 143. Rahmen: Lupe unten rechts leer, Vorschau unscharf

- **Entdeckt:** 02.01.2027 in 0.12.50-beta, vom Nutzer gemeldet: Beim Aufziehen und Verschieben des Rahmens im Hauptfenster ist die
  Lupe unten rechts immer leer. So, seit der Rahmen stehen bleibt (0.12.28-beta). **Behoben:** 0.12.51-beta.
- **Was:** Die Lupe zeigte mit Rahmen eine falsche Stelle, je weiter unten und je hochformatiger das Verhältnis, desto weiter
  daneben, am Ende nur noch das Karomuster. Nachgemessen mit Testbildern, deren Farbe die Stelle verrät: 12 von 30 Stellen falsch.
  Daneben war die ganze Vorschau unscharf, sobald ein Rahmen stand: Bei einem Rahmen von 350 × 350 px auf 6000 × 4000 px zeigte sie
  das ganze Bild aus 210 × 210 px. Gespeichert wurde immer richtig.
- **Warum:** Mit Rahmen beziehen sich `SourceWidth/Height` und `TargetWidth/Height` auf den Rahmen. Die Vorschau zeigt aber das ganze
  Bild, und `CreateJob` rechnete es in der Größe des Rahmens: zu grob und mit dessen Seitenverhältnis. Die Ansicht zieht das Bild
  wieder auf die richtige Fläche, darum fiel dort nur die Unschärfe auf; die Lupe rechnete beide Richtungen mit dem Maßstab der
  Breite um. Auch der Radius der Schärfe, die Körnung und die Zwischenbilder der KI hingen an dieser Größe.
- **Lösung:** `WholeTarget`: die Größe des ganzen Bildes im Maßstab der Ausgabe, benutzt von Vorschau, Zoomanzeige, Zwischenbildern
  der KI und dem eingerechneten Aussehen. Ohne Größenänderung ist das die Größe des Bildes selbst, und ohne Regler wird wieder das
  Bild in voller Auflösung gezeigt. Die Lupe rechnet Breite und Höhe getrennt um, so wie das Bild selbst gezeichnet wird.
- **Verworfen:** nur die Lupe zu berichtigen – sie hätte die richtige Stelle gezeigt, aber unscharf, und die Vorschau wäre
  geblieben.
- **Nicht tun:** `EffectiveTarget()` für etwas nehmen, das das ganze Bild zeigt oder rechnet; es ist die Größe der Datei, die
  gespeichert wird.
- **Wo im Code:** `MainViewModel.Size.cs` (`EffectiveTarget`, `WholeTarget`), `MainViewModel.Preview.cs` (`CreateJob`,
  `ViewOutputSize`), `MainViewModel.Look.cs`, `CropView.DrawLoupe`. **Test:**
  `ImageFrameTests.WithAFrame_TheWholeImageKeepsItsSizeInTheDisplay`, `…WithAFrame_TheWholeImageFollowsTheScaleOfTheOutput`;
  Prüfprogramm „lupe“ (Farbe in der Lupe an je zehn Stellen von drei Bildern, mit und ohne Zoom).

## 144. Rahmen und KI-Upscaling: Absturz, und beim Export mehrerer Bilder das ganze Bild im Rahmen

- **Entdeckt:** 02.01.2027 in 0.12.50-beta bei der Suche nach weiteren Folgen von #143; im Prüfprogramm nachgestellt. So seit
  0.12.28-beta. **Behoben:** 0.12.51-beta.
- **Was:** Mit Rahmen und einem KI-Verfahren
  1. beendete sich das Programm beim Skalieren bis 4× (`AccessViolationException`, nicht abfangbar);
  2. schrieb „Exportieren“ mit mehreren Bildern für das gezeigte Bild, wenn es schon hochgerechnet war, das **ganze** Bild in die
     Größe des Rahmens gestaucht statt nur seinen Inhalt (Abweichung zum richtigen Bild 29 %, jetzt 1 %);
  3. rechneten zwei Durchgänge (über 4×) das ganze Bild auf die Größe des Rahmens herunter, der Inhalt kam also zu grob heraus;
  4. galt die angezeigte Zeit für den Rahmen, gerechnet wurde das ganze Bild;
  5. galt ein Ergebnis nach dem Verschieben des Rahmens weiter als berechnet.
- **Warum:** Plan, Zeit und Ansicht nahmen die Maße des Rahmens, gerechnet wurde das ganze Bild. Die Ansicht war dadurch kleiner als
  das Ergebnis, und `BlitTile` kopiert die fertigen Kacheln ohne Grenzprüfung in ihren Speicher – über das Ende hinaus.
- **Lösung:** Vergrößert wird nur der Inhalt des Rahmens, so wie es der Export mehrerer Bilder für alle nicht gezeigten Bilder schon
  tat. Maße, Plan und Zeit stimmen dann von selbst, und ein kleiner Rahmen in einem großen Foto ist schnell gerechnet. Der Rahmen
  gehört zum Schlüssel des Ergebnisses. Die Ansicht legt das Ergebnis über den Rahmen, die Vorschau setzt es an seine Stelle. Dazu
  prüft `BlitTile` jetzt, ob die Kachel in die Ansicht passt.
- **Verworfen:** weiter das ganze Bild rechnen, mit dessen Maßen im Plan: Bei einem kleinen Rahmen und 8× in einem 24-MP-Foto wären
  das im zweiten Durchgang über eine Milliarde Pixel, von denen kaum etwas gespeichert wird.
- **Nicht tun:** in den Speicher eines Bildes kopieren, ohne die Maße dieses Bildes geprüft zu haben; das Ergebnis der KI als ganzes
  Bild behandeln, ohne auf `UpscaleKey.Area` zu sehen.
- **Wo im Code:** `MainViewModel.Upscale.cs` (`UpscaleKey.Area`, `CurrentUpscaleArea`, `FramedSourceAsync`, `BlitTile`,
  `UpscaleForBatchAsync`), `MainViewModel.Preview.cs` (`ResizeWithDetail`, `DetailArea`), `ImageFrame.RoundedCopy`,
  `CropView.DrawDetail`. **Test:** `ImageFrameTests.ResizeWithDetail_ReplacesOnlyTheFrame`, `…RoundedCopy_KeepsTheContent_…`;
  Prüfprogramm „ki-rahmen“ (echtes Modell, ein und zwei Durchgänge: Ansicht, Einzel- und Mehrfachexport pixelgleich, runde Ecken,
  verschobener Rahmen, nur der sichtbare Teil).
