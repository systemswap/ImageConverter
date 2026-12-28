# Tempo der Vorschau und der Filter

Stand 0.5.95 beta. Gemessen auf dem Laptop (8 Kerne, 16 Threads, integrierte Grafik „gfx90c“ im Prozessor),
Vorschau 2048 px (Familienfoto 2592 × 1944 → 2048 × 1536 = 3,1 MP; Panorama 7895 × 3544 → 2048 × 919 = 1,9 MP).

## Was beim Ziehen eines Reglers neu gerechnet wird (vor der Arbeit, 0.5.90)

| Regler | Dauer je Vorschau | Stufen |
|---|---|---|
| Helligkeit, Kontrast, Sättigung, Farbe | 0,19 s | Licht und Farbe |
| Luminanz | 0,35 s | dazu Bereiche |
| Tiefen / Lichter | 0,8 s | Local Laplacian |
| Dunst und Feinregler | 3,9 s | Dunst (3 Durchläufe), alles danach |
| Rauschen (mit Dunst) | 6,5 s | Entrauschen, Dunst, alles danach |
| Schärfen / Körnung | 0,1 / 0,15 s | nur diese Stufe |

Dazu die Dateigrößen-Schätzung nach 0,35 s Ruhe (zuerst 4 s, danach 0,2 s).

## Was gemacht wurde

1. **Grob beim Ziehen** (0.5.91): Solange eine Maustaste gedrückt ist oder Änderungen schnell kommen (< 300 ms), rechnet
   die Vorschau mit 1024 px (ein Viertel der Pixel), danach fein mit 2048 px. Eine laufende grobe Vorschau rechnet fertig
   statt abgebrochen zu werden (sonst kam beim Dunst bis zum Innehalten keine). Die Schätzung wartet aufs Loslassen.
   Der Dunst schätzt in der groben Vorschau auf 512 statt 1024 px (0.5.95). Geprüft (`drag-probe`): die feine Vorschau
   ist Pixel für Pixel dieselbe wie ohne Ziehen.
2. **CPU** (0.5.92, bitgleich): Kastenmittel des Entrauschens blockweise (vorher spaltenweise über den ganzen Speicher,
   12 MB neu je Aufruf), Einkern-Schleifen im Dunst und im Guided Filter auf alle Kerne. Etwa 1,3×.
3. **Grafikkarte** über ILGPU (OpenCL für AMD/Intel, CUDA für NVIDIA; `GpuFilters`, `Dehaze.Gpu.cs`):
   - Entrauschen, Non-Local Means (0.5.93): alle 80 Verschiebungen je Pixel in einem Faden.
   - Dunst (0.5.94): die Pixelschleifen von Modell und LookTone. Die Schätzungen auf der kleinen Fassung bleiben auf der CPU.
   - Ohne Grafikkarte, abgeschaltet oder nach einem Fehler: CPU (der Fehler steht im Log, bis zum Neustart CPU).
   - Kurz nach dem Start übersetzt `GpuFilters.WarmUpAsync` die Kernel im Hintergrund (2,9 s), sonst wartete die
     erste Vorschau darauf.

## Ergebnis (abwechselnd alt/neu gemessen, bester von 5 Läufen)

| Stufe | 0.5.91 | 0.5.94 | Faktor | Ergebnis |
|---|---|---|---|---|
| Rauschen | 2,25 s / 1,56 s | 0,73 s / 0,44 s | ×3,1 / ×3,6 | gleich (unter 0,0005 Stufen) |
| Dunst | 2,76 s / 1,71 s | 1,77 s / 1,15 s | ×1,6 / ×1,5 | gleich bis auf vereinzelte Pixel |
| Export-Kette (alles) | 6,9 s / 3,8 s | 3,9 s / 2,4 s | ×1,8 / ×1,6 | vereinzelte Pixel |

„Vereinzelte Pixel“: unter 1 von 10 000 Werten, im Mittel 0,0003 Stufen, an einzelnen Stellen bis zu einigen zehn
Stufen — dort kippt eine Schwelle (Entstufen, Himmel) durch einen Unterschied in der siebten Nachkommastelle. Bitgleich mit
der CPU geht auf der Grafikkarte nicht (Exponential- und Potenzfunktionen runden anders). Prüfstand:
`<testordner>/gleich-probe` (`ref` speichert die CPU-Ergebnisse, `ab.sh` misst alt/neu im Wechsel und
vergleicht); Tests `DenoiserTests.LumaDenoise_GpuAndCpu_Agree`, `DehazeTests.Dehaze_GpuAndCpu_Agree`.

## Was nicht ging (gemessen, verworfen)

- **Entrauschen in Streifen** (alle Verschiebungen je 16 Zeilen im Cache): nicht schneller — der Engpass ist die Rechnung
  (Exponentialfunktion), nicht der Speicher. Dazu vereinzelte Abweichungen. Zurückgenommen.
- **Guided Filter auf der Grafikkarte** (laufende Summen je Zeile/Spalte): langsamer bzw. gleich schnell wie die CPU,
  auch mit Transponieren. Laufende Summen sind eine Kette von Schritten — der Grafik im Prozessor liegt das nicht.
- **Licht und Farbe, Tiefen/Lichter auf der Grafikkarte**: nicht gemacht. Die Pixel hin und zurück zu kopieren kostet
  rund 30 ms — so viel wie die Rechnung in der groben Vorschau (Licht und Farbe ≈ 40 ms, Tiefen ≈ 120 ms).

## Messen auf diesem Laptop

Der Laptop-Prozessor ist strombegrenzt: Bei Dauerlast taktet er herunter, die zweite Hälfte einer langen Messung ist 20–30 %
langsamer — auch Stufen, die sich nicht geändert haben. Deshalb alt und neu im Wechsel messen (Arbeitsbaum mit dem alten
Stand, `ab.sh`) und den besten von mehreren Läufen nehmen. Mehr Kerne helfen nur, wo vorher Kerne frei waren.

## Auf dem Debian-Rechner (eigene AMD-Grafikkarte)

ILGPU braucht dort OpenCL (ROCm oder Mesa rusticl). Erwartet: deutlich mehr Gewinn als hier (eigene Grafikkarte mit
eigenem Speicher). Ohne OpenCL rechnet die CPU — die Zeile in Einstellungen › KI-Modelle zeigt, was gilt.

## Start und Ausrichten-Werkzeuge (0.6.14 beta, Debian-Rechner, 18.10.2026)

Gemessen auf dem Debian-Rechner (16 Kerne) mit der fertigen AppImage bzw. im unsichtbaren Testfenster:

- **Start bis zum Fenster:** 0,51–0,56 s (drei Starts, eigene Einstellungen; Fenster über `xwininfo` erkannt).
- **Entzerren / Gerade richten, 12-MP-Foto** (Zeit bis zum fertigen Bild):

| Schritt | ohne Bildfilter | mit Dunst 9 Durchgänge, Licht |
|---|---|---|
| Entzerren übernehmen | 0,59 s | Bild nach 0,32 s, gefiltert nach 3,36 s |
| Gerade richten öffnen | 0,29 s | 0,28 s / 3,20 s |
| Gerade richten übernehmen | 0,68 s | 0,59 s / 3,29 s |

  Das Ausrichten in voller Größe ist seit der Mehrkern-Fassung von ImageMagick schnell (Fehlergedächtnis #76); die
  Sekunden danach sind der Dunst der Vorschau (9 Durchgänge), der nach jeder neuen Ausrichtung neu rechnen muss, weil er
  vom Bildinhalt abhängt. **Bewusst nicht:** Filter in der Vorschau vor dem Ausrichten anwenden und das gefilterte Bild
  nur drehen/zuschneiden — schneller, aber die Vorschau wiche vom Export ab (Dunst und Bereiche schätzen auf dem
  zugeschnittenen Bild anders).
- **Lange Sitzung:** 20 Fotos mit 12 MP zweimal durchgeblättert, je Bild Regler verstellt: 1,9 GB, ohne Wachstum
  (vorher 4,4 GB, Fehlergedächtnis #79).

## PNG schreiben: zlib-Stufe 5 statt 9 (0.7.10 beta, 30.10.2026)

Notebook mit integrierter Grafik, 8 Testfotos und 3 freigestellte Bilder (bis 3000 px), je mit 8 und 16 Bit, also 22 Fälle, Quality 95 gegen 55
im Wechsel, bester von 2 Läufen (`<testordner>/export-probe`):

| | Quality 95 (Stufe 9) | Quality 55 (Stufe 5) |
|---|---|---|
| Schreiben, Summe | 55,8 s | 25,2 s (2,2-mal schneller) |
| Größe, Summe | 313,7 MB | 314,4 MB (+0,2 %, schlimmster Fall +2,2 %) |
| Abweichende Pixelwerte | | 0 in allen 22 Fällen |

Am meisten gewinnen 8-Bit-Bilder mit viel feinem Inhalt (7,0 → 1,3 s) und freigestellte mit 16 Bit (8,4 → 1,5 s). 16-Bit-Fotos ohne
Transparenz packt zlib ohnehin kaum (2,2 → 1,9 s).

## Bildwechsel als Bildbetrachter (31.10.2026)

Gemessen mit einem 24-MP-JPEG (Desktop, 32 Threads): Laden mit Farbprofil 0,13 s, fürs Fenster aufbereiten 0,065 s, ganzer Wechsel
im Programm ≈ 0,27 s. Ein verkleinertes Aufbereiten (2048 px) wäre langsamer (0,15 s) als das volle.

**Schnellvorschau für JPEG verworfen:** Der Decoder liefert mit Größenhinweis zwar ein verkleinertes Bild (96 MP → 3000 × 2000), braucht dafür
aber 0,26 s statt 0,41 s – das Entpacken der komprimierten Daten läuft auch für ein kleines Bild ganz durch. Parallel zum vollen Laden kam
die Vorschau nie zuerst an und nähme langsamen Rechnern Rechenzeit weg. Wirklich schneller blättern ginge nur mit Vorladen des nächsten
Bildes (kostet Speicher für ein bis zwei Bilder) – vorerst nicht vorgesehen.

## Drucken: Druckbilder vorberechnen (0.12.41 beta, 26.12.2026)

Vorher wurde jedes Bild erst nach dem Klick auf „Drucken“ geholt und in Druckgröße gerechnet, eins nach dem anderen. Jetzt rechnet
das Druckfenster die Bilder der Anordnung im Hintergrund, solange es offen ist, mit bis zu drei Bildern gleichzeitig; eine Änderung
wartet 0,4 s, damit nicht jede getippte Ziffer eine Rechnung startet. Messung im Prüfprogramm (Desktop, 32 Threads, sechs
24-MP-JPEGs, Rauschminderung und Schärfen an, Höchstgröße 120 × 90 mm, 300 ppi):

| | Klick bis PDF fertig |
|---|---|
| ohne Vorberechnen (alles beim Klick, schon parallel) | 1,4 s |
| mit Vorberechnen (Fenster 1,4 s offen) | 0,1 s |

Rand von 5 auf 15 mm (die Bilder rücken nur): nichts neu gerechnet. Höchstbreite 120 → 100 mm: die sechs Bilder werden neu gerechnet.
Speicher: je Bild nur das fertige JPEG bzw. PNG (bei 300 ppi und 10 × 15 cm etwa 1–2 MB); Bilder, die die Anordnung nicht mehr
braucht, werden verworfen, beim Schließen alle.

## Zauberstab (0.12.43 beta, 26.12.2026)

Gerechnet wird auf dem verkleinerten Bereich der Hintergrund-Maske (lange Kante ≤ 2048), nicht auf dem ganzen Bild: Die Auswahl
muss genau zur Maske passen, und die Kante kommt beim Anwenden ohnehin vom Foto in voller Auflösung. Der Bereich wird beim ersten
Klick einmal verkleinert und nach Oklab umgerechnet; `WandSelector` behält das Ergebnis vor dem letzten Schritt, so dass ein neuer
Klick oder ein bewegter Regler nur diesen Schritt rechnet. Bewegungen des Reglers während einer Rechnung werden zu einer Rechnung
mit dem neuesten Stand zusammengefasst. Messung im Prüfprogramm (Desktop, 32 Threads, 6000 × 4000 mit Rauschen, bis die Vorschau
die Auswahl zeigt):

| | Zeit |
|---|---|
| erster Klick (verkleinern, Oklab, Auswahl, Anzeige) | 0,68 s |
| zweiter Klick | 0,27 s |
| Toleranz geändert | 0,21 s |
| Umschalt + Klick (hinzufügen) | 0,17 s |
| Anwenden ohne Modell (Kanten am Foto, 24 MP) | 1,8 s |

Weicher Rand (0.12.44 beta, gleiches Bild): Weichzeichnen der Auswahl auf dem verkleinerten Bereich mit zwei Kastenfiltern je
Richtung über laufende Summen – die Zeit hängt nicht von der Breite ab. Streuung im Prüfprogramm groß (derselbe Schritt 1,4–3,7 s).

| | Zeit |
|---|---|
| weicher Rand 40 px bzw. 100 px (Anzeige) | 0,18 s bzw. 0,22 s |
| Auswahl entfernen ohne weichen Rand | 1,4 s |
| Auswahl entfernen mit 100 px weichem Rand | 1,9–2,9 s |
| Auswahl entfernen nach BiRefNet lite (gemerkte Maske, statt 10–17 s mit Erkennung) | 1,1–1,5 s |

Fotogenaue Kante (0.12.46 beta, gleiches Bild): `MagicWand.Matte` rechnet nur an den Pixeln der Grenze (7 × 7-Feld) und läuft
bei jeder Anzeige mit; die Zeiten bleiben im Rahmen der Streuung: Klick und Regler 0,17–0,26 s, erster Klick 0,49 s, Auswahl
entfernen ohne Modell 1,5 s, mit 100 px weichem Rand 1,7 s.

Nacheinander entfernen (0.12.47 beta, 6000 × 4000, Prüfprogramm „zauberstab-folge“): Alle Auswahlen werden jedes Mal neu
gerechnet, die Kante aber nur einmal für die ganze Fläche; der Hauptteil bleibt das Zusammensetzen in voller Auflösung. Erste
Auswahl 1,3–1,5 s, zweite 1,4 s, dritte 0,8 s, dritte mit weichem Rand 60 px neben harten 0,7–1,0 s.

Zwei Toleranzen und Farbliste (0.12.49 beta, dasselbe 24-MP-Bild, Raster 2048 × 1365; Bestwerte aus zwölf Läufen bei stark
ausgelastetem Rechner, alte und neue Regel abwechselnd): Die Fläche einer Farbe kostet 31–35 ms statt 26 ms mit einer gemeinsamen
Toleranz. `WandSelector` merkt sich die Fläche jeder Farbe; Klick und Regler rechnen daher nur eine, auch bei 25 Farben. Alle auf
einmal rechnet nur das Laden eines Projekts (20 Farben rund 0,6 s). Die Farbe für den Kreis am Mauszeiger kostet 0,02 ms.
