# Hintergrund entfernen

Stand 28.12.2026 (0.12.50 beta). Eigene Rubrik „Hintergrund“ in der Leiste links. Das Modell stellt das Motiv frei, der
Zauberstab wählt Flächen ähnlicher Farbe als Hintergrund aus (mit oder ohne Modell); der Hintergrund wird **transparent** oder
**unscharf** (Porträt-Effekt, Regler „Stärke“). Ein Bildschritt im Pixelbild wie
„Entfernt“: Zeile „Hintergrund entfernt“ / „Hintergrund unscharf“ in „Bearbeitungen“, Rückgängig mit Strg+Z, vor
Geometrie, Größe/Upscaling und allen Filtern.

## Bedienung

- **Maus: Automatik** (Standard): kein Pinsel, das Motiv wird ohne Markierung erkannt. Die Maus arbeitet wie sonst
  (Vorher/Nachher-Strich, Zuschnitt).
- **Rot: weg** — grob über etwas malen, das nicht zum Motiv gehört: jedes Objekt, das der Strich berührt, verschwindet
  ganz (dazu alles direkt unter dem Strich).
- **Grün: bleibt** — über etwas malen, das bleiben soll: Was grün übermalt ist, bleibt in jedem Fall (beim Unscharf-Modus
  scharf), auch wo das Modell kein Motiv sieht; die Kanten kommen weiter aus dem Foto (Fehlergedächtnis #104). Berührte
  Objekte sind vor Rot geschützt. Fehlt ein Teil des Motivs, rechnet das Modell den Bereich um die grünen Striche (Rahmen
  + 50 %) vergrößert noch einmal und ergänzt die Objekte, die Grün dort berührt.
- **Stärke** (nur Grün, 10–100 %): wie viel von dem, was ein neuer grüner Strich überdeckt, bleibt – ein Geländer mit 40 % ist im
  Unscharf-Modus zu 40 % scharf, beim Entfernen zu 40 % sichtbar (Maske halb durchsichtig). Nur Striche mit voller Stärke ergänzen
  ganze Objekte über den Zoom-Lauf. In der Vorschau sind schwächere Striche blasser.
- **Ebenen:** Striche gehören zu einer Pinsel-Ebene mit Farbe, Stärke und Härte. Eine Ebene in der Liste wählen setzt sie fort (die
  Regler springen auf ihre Werte); Stärke und Härte ändern die ganze gewählte Ebene, auch schon gemalte Striche. „Neue Ebene“ beginnt eine
  mit den aktuellen Werten; wer ohne Ebene malt oder die Farbe wechselt, bekommt automatisch eine. Innerhalb einer Ebene addieren sich
  überlappende Striche nicht (eine Maske), grüne Ebenen addieren sich (zwei mit 30 % ergeben 60 %, höchstens 100 %), rote verbinden sich.
- **Härte** (Rot und Grün, 0–100 %): 100 % harte Kante; weniger lässt die Wirkung radial von der Mitte des Pinsels zum Rand auslaufen
  – voll bis Härte × Radius, dann weich (Smoothstep) bis 0 am Rand; bei 0 % schon ab der Mitte. Bei Rot gilt das für das, was direkt unter dem Strich weggeht; berührte Objekte gehen
  weiter ganz. Die Werte gehören zur Ebene des Strichs. Die Vorschau zeichnet weiche Striche mit demselben
  Verlauf; der Pinsel-Kreis ist bei weichem Pinsel radial gefüllt (Mitte deckend, zum Rand auslaufend). Die Pinselmitte darf bis einen Radius über den Bildrand,
  damit sich auch ein weicher Pinsel bis in Ränder und Ecken führen lässt (gezeichnet wird nur über dem Bild).
- **Noch einmal anwenden** (Striche, Modus oder Stärke geändert) rechnet vom Bild vor dem Hintergrund-Schritt und nimmt die
  gemerkte Maske — ohne neue Erkennung, 1–3 s. Der Regler rechnet erst beim Klick, nicht beim Ziehen.
- **Anderes Modell:** dasselbe mit neuer Erkennung; das Ergebnis ist pixelgleich mit diesem Modell direkt auf dem Bild
  davor. Die Vorschau zeigt während der Rechnung das Bild davor. Der neue Versuch ersetzt den vorigen: Dessen Ergebnis wird
  freigegeben, Strg+Z führt zum Stand vor dem Hintergrund-Schritt.
- **Bildschritte danach** (KI, Entfernen): Ein neuer Versuch geht trotzdem zum Bild vor dem Hintergrund-Schritt zurück; sie
  sind dann nicht enthalten. Das sagt der Hinweis vorher, Strg+Z holt sie zurück. Hat die KI das Bild danach vergrößert,
  meldet die App das und rechnet nicht. „Auswahl anwenden“ macht alles Bisherige endgültig: Danach ist das Bild der Ausgang.
- Gerechnet wird der **sichtbare Ausschnitt** (nach Zuschnitt); außerhalb ist transparent bzw. unverändert.
- JPEG/BMP: Hinweis mit „Als PNG speichern“ — beim Speichern als JPEG/BMP wird der Hintergrund weiß.
- Modelle: Einstellungen › KI › Hintergrund.
- BiRefNet general: rechnet die Grafikkarte (DirectML), nimmt die App den „Zusatz für die Grafikkarte“ (fp16), wenn er
  geladen ist; sonst die volle Datei auf der CPU.

## Zauberstab

Eigene Gruppe „Zauberstab“ unter „Hintergrund“: Ein Klick wählt eine Fläche ähnlicher Farbe aus. Auswählen ändert am Bild noch
nichts; erst **„Auswahl entfernen“** (Modus „Unscharf“: „Auswahl unscharf machen“) unter „Letzter Klick“/„Auswahl aufheben“ macht
das Ausgewählte zum Hintergrund. So lässt sich die Auswahl in Ruhe aus mehreren Klicks zusammensetzen.

- **Maus:** „Zauberstab“ in der Zeile „Maus“ oder einer der drei Modusknöpfe macht die Maus zum Zauberstab.
- **Neu / Hinzufügen / Abziehen** (Symbolknöpfe): was ein Klick tut. Umschalt + Klick fügt immer hinzu, Alt + Klick zieht immer
  ab. Hineingezoomt verschiebt Ziehen mit der **rechten Maustaste** das Bild (oder Strg + Ziehen), auch bei Rot und Grün; der
  Farbkreis ist so lange ausgeblendet.
- **Unter der Auswahl**, sobald etwas ausgewählt ist: **Letzter Klick** nimmt den zuletzt gemachten Schritt zurück (wo immer er in
  der Liste steht), **Auswahl aufheben**
  alles, **Auswahl umkehren** tauscht Ausgewähltes und nicht Ausgewähltes – etwa erst das Motiv anklicken, dann umkehren.
- **Liste der Farben**, sobald etwas ausgewählt ist: jede angeklickte Farbe eine Zeile mit Zeichen (+ hinzugefügt, − abgezogen),
  Farbfeld und ihren Einstellungen, gruppiert in „Hinzugefügt“ und „Abgezogen“. Die Zeile mit dem Punkt ist gewählt: Regler,
  „Aufnahme“ und „Nur zusammenhängende Fläche“ gelten für sie, die Auswahl folgt sofort. Gewählt ist zuerst die neueste Farbe; eine
  neue Farbe übernimmt die Einstellungen, die gerade zu sehen sind. × nimmt eine Farbe wieder heraus. Die Liste wächst mit und
  rollt ab etwa zehn Zeilen in sich, die gewählte Zeile bleibt dabei im Blick.
  - **Reihenfolge:** erst alles Hinzugefügte, dann alles Abgezogene (`PlaceFor`). Abgezogenes bleibt also weg, auch wenn danach
    eine andere Farbe erweitert wird oder dazukommt – in der Reihenfolge der Klicks käme es dadurch zurück. Liegt ein
    hinzugefügter Klick in einer abgezogenen Farbe, sagt das der Hinweis unter den Reglern.
  - **„Auswahl umgekehrt“** steht als eigene Zeile und schließt den Abschnitt davor ab; Klicks danach ändern die umgekehrte Auswahl.
    Noch einmal umkehren nimmt die Zeile wieder heraus.
- **Toleranz Farbton** und **Toleranz Helligkeit**, je 0–100: Ein Pixel gehört dazu, wenn er in beidem nahe genug an der
  angeklickten Farbe liegt (`WandTolerance`), gemessen in Oklab.
  - **Farbton** (mit Sättigung): Abstand in der Ebene (a, b), Grenze 0,64 · (Toleranz / 100)²: 18 ≈ 0,02, gerade sichtbar;
    30 (voreingestellt) ≈ 0,058; 100 jede Farbe. **Helligkeit:** Unterschied in L, Grenze (Toleranz / 100)²: 14 ≈ 0,02;
    35 (voreingestellt) ≈ 0,12; 100 = 1, Schwarz bis Weiß. Quadratisch, damit sich kleine Werte fein einstellen lassen.
  - **Warum zwei:** Farbige Schrift auf Papier unterscheidet sich vom Papier fast nur im Farbton (Rot auf weißem Papier im Foto:
    0,06–0,12), in sich selbst aber stark in der Helligkeit – dünne und dicke Striche, Licht und Schatten. Mit einem Wert für den
    Abstand von beidem zusammen kam das Papier mit, bevor die Schrift ganz ausgewählt war (Fehlergedächtnis Nr. 140).
  - **Oklab,** weil er gleichmäßig wahrgenommen wird: Eine Toleranz wählt im Dunkeln etwa so viel aus wie im Hellen – Abstände je
    RGB-Kanal nehmen in den Schatten viel mehr, als man sieht.
  - **Farbige Schrift auswählen:** auf einen kräftigen Strich klicken, „Nur zusammenhängende Fläche“ aus, Farbton bei 30–36, dann
    Helligkeit auf 45–60. Kommt das Papier mit, den Farbton verkleinern.
- **Farbkreis am Mauszeiger:** Über dem Bild zeigt ein Kreis neben dem Mauszeiger die Farbe, mit der ein Klick dort vergleicht –
  ganz gefüllt mit der Farbe des Pixels bzw. mit dem Mittel aus 3 × 3 oder 5 × 5. So sieht man an dünnen Strichen vor dem Klick, ob
  man die Schrift oder schon das Papier trifft. Die Farbe kommt aus demselben verkleinerten Bereich wie die Auswahl; solange der
  noch gerechnet wird (nach dem Öffnen Sekundenbruchteile), fehlt der Kreis, die Maus wartet nicht darauf.
- **Aufnahme:** verglichen wird mit dem angeklickten Pixel oder dem Mittel aus 3 × 3 bzw. 5 × 5 Pixeln um ihn (bei Rauschen und
  feinen Mustern sicherer). Jeder Pixel wird mit dieser Farbe verglichen, nicht mit seinen Nachbarn – sonst kröche die Auswahl
  über langsame Verläufe ins ganze Bild. Der angeklickte Pixel gehört immer dazu.
- **Nur zusammenhängende Fläche** (voreingestellt): von der Klickstelle über die vier Nachbarn gefüllt; aus: jede Stelle
  ähnlicher Farbe im sichtbaren Bild.
- **Weicher Rand** 0–100 px (Pixel des Bildes): wie breit die Kante der Auswahl ausläuft, je zur Hälfte innen und außen.
  - **0** (voreingestellt): die Kante ist so scharf wie das Foto (`MagicWand.Matte`). Die Pixel zu beiden Seiten der Grenze
    bekommen den Anteil Hintergrund, den ihre Farbe zeigt: Hintergrundfarbe B = Mittel der ausgewählten Pixel im 7 × 7-Feld,
    Motivfarbe F = Mittel der nicht ausgewählten, die am weitesten von B entfernt sind (mindestens drei Viertel des größten
    Abstands: der Kern eines Strichs, bei Strichen dünner als ein Rasterpixel seine dunkelsten Pixel); der Anteil ist die Lage
    der Pixelfarbe auf der Strecke F → B (sRGB, der Raum des Guided Filters). Ein geglätteter Buchstabenrand, der zu 30 %
    Hintergrund ist, bekommt 0,3. Der Guided Filter passt die Auswahl dann linear an die Farben an und überträgt das aufs Foto in
    voller Auflösung – die Kante folgt dem Foto, auch auf einem 24-MP-Bild mit dreimal gröberem Raster.
  - **Warum so:** Mit 1 bzw. 0 an den Mischpixeln (oder einem 3 × 3-Mittel dort) passt die Auswahl nicht linear zu den Farben;
    der Filter verteilte den Fehler als hellen Schleier über sein ganzes Fenster – um dunkle Schrift auf 24 MP bis 20 % deckend
    und 18 px breit, auch bei kleinen Bildern noch 6 px (Fehlergedächtnis Nr. 137). Gemessen an Schrift auf Weiß: Abweichung
    der Kante vom Foto 0,106 → 0,014, Schleier im Mittel 0,015 → 0,001.
  - **Rauschen:** Weicht F von B kaum mehr als die Toleranz ab, sind die nicht ausgewählten Pixel Rauschen oder ein Verlauf,
    keine Kante. Dort bleibt der Anteil ausgewählter Pixel im 3 × 3-Feld (einzelne Rauschpixel, die der Zauberstab ausließ,
    bleiben blass); zwischen dem 1,5- und 3-Fachen des Toleranzabstands (größte Toleranz der Klicks, mindestens 0,02; bei
    Farbton und Helligkeit das größere Vielfache von beiden) wird übergeblendet. Ohne diese Grenze wurden aus Rauschpixeln deckende Punkte (bis 0,98 statt 0,34). Verworfen: der Farbe
    schon dann zu vertrauen, wenn nicht ausgewählte Pixel eine Fläche bilden – bei roter Schrift auf Papier blieb damit in drei
    von vier gemessenen Fällen mehr Röte stehen (10 → 21 %, 0,8 → 7 %, 17 → 19 %; nur einmal weniger, 23 → 19 %).
  - **Grenze:** Wo das Foto keine Kante hat (mitten in einem Verlauf), macht der Guided Filter aus dem Schnitt einen Übergang
    über sein Fenster (auf 24 MP rund 30 px) – wie bisher; meist liegt die Grenze aber an einer Kante des Motivs.
  - **Mehr als 0:** die Kante aus „0“ wird mit einem Dreieckskern dieser Gesamtbreite weichgezeichnet (zwei Kastenfilter halber Breite
    je Zeile und Spalte, `MagicWand.Feather`). An einer geraden Kante fällt der Wert über genau diese Breite in einer S-Kurve
    von 1 auf 0, die Mitte liegt auf der Kante; sichtbar (10–90 %) ist etwa die halbe Breite. Im weichen Rand nimmt `Compose`
    die Maske, wie sie eingestellt ist, mit den Farben des Fotos (wie eine Ebenenmaske) – der Guided Filter würde den Übergang
    an der Farbkante wieder zur Stufe machen. An den Enden des Rands (Werte unter 5 % bzw. über 95 %) wird stufenlos in die
    verfeinerte Maske übergeblendet.
  - **Weichzeichnen statt Abstand zur Kante:** Ein Weichzeichner wiegt Flächen. Einzelne Pixel, die Rauschen aus einem
    ausgewählten Hintergrund herausnimmt, bleiben eine Delle von (2 / Breite)² – über den Abstand zur Kante bekäme jeder davon
    einen eigenen Rand und würde ein halbdurchsichtiger Fleck so breit wie der Rand (Fehlergedächtnis Nr. 136). Ecken werden
    gerundet, viel dünnere Teile als der Rand verblassen – wie man es von einer weichen Kante erwartet.
  - **Schmalster Rand:** Gerechnet wird auf dem Raster (lange Kante ≤ 2048), ein weicher Rand ist mindestens ein Rasterpixel
    breit – bis 2048 px sichtbarer Breite 1 px, auf einem 24-MP-Foto 3 px. Schmalere Werte rasten auf 0 oder diesen Wert (den
    näheren), damit der Regler zeigt, was gerechnet wird; vorher bewirkten 1–2 px auf großen Bildern gar nichts.
- **Vorschau:** die Auswahl blau getönt (45 %, mit weichem Rand auslaufend), die Kante gestrichelt hell/dunkel, darunter
  „Ausgewählt: … % des sichtbaren Bildes“. Nach dem Entfernen ausgeblendet, bis ein Klick oder eine Einstellung sie ändert.
- **Nacheinander entfernen:** Was entfernt ist, bleibt weg. Nach „Auswahl entfernen“ beginnt ein Klick mit „Neu“ eine weitere
  Auswahl; das nächste „Auswahl entfernen“ nimmt sie zu den bisherigen dazu – erst den Hintergrund, dann das Innere eines „O“,
  dann den Schatten. Der Schritt merkt sich alle Auswahlen, jede mit ihrem weichen Rand (`BackgroundStepSpec.WandPasses`).
  - **Gerechnet** wird trotzdem jedes Mal alles vom Bild davor: Auf dem Ergebnis weiterzurechnen hieße, Kanten an Pixeln zu
    suchen, die schon durchsichtig sind und eine Füllfarbe tragen, und jede Kante mehrfach zu verrechnen. So ist „nacheinander
    entfernt“ pixelgleich mit „mit Umschalt auf einmal ausgewählt“ (gleicher weicher Rand vorausgesetzt).
  - **Rückgängig:** Jede dazugekommene Auswahl ist ein eigener Schritt, Strg+Z holt nur sie zurück und zeigt sie wieder als
    Auswahl. In „Bearbeitungen“ steht weiter ein Hintergrund-Schritt. Jeder Schritt hält dafür ein Bild im Speicher (24 MP rund
    200 MB), wie beim Entfernen von Objekten.
  - **Nachbessern:** Regler, „Letzter Klick“, „Auswahl umkehren“, Umschalt- und Alt-Klick ändern noch die zuletzt entfernte Auswahl;
    erneutes Entfernen ersetzt dann nur diese (`KeptSelections`). „Auswahl aufheben“ holt nichts zurück.
  - **Fugen:** Zwischen zwei Flächen verschiedener Farbe (Weiß und Schatten daneben) liegen Mischpixel, die zu keinem Klick
    gehören. Sie blieben als bis 12 % deckende Linie stehen. `MagicWand.CloseSeams` schließt sie: ausgewählte Pixel auf beiden
    Seiten (Zeile, Spalte oder Diagonale, bis 3 Rasterpixel) und die Farbe auf der Strecke zwischen beiden (Abstand höchstens
    0,02 + 15 % ihrer Länge, sRGB). Ein dunkler Strich zwischen zwei hellen Flächen liegt nicht darauf und bleibt. Gilt auch für
    mehrere Klicks in einer Auswahl.
  - **Verschiedene weiche Ränder** (`MagicWand.Merge`): Die ganze entfernte Fläche wird mit jeder Breite weichgezeichnet und je
    Pixel danach gemischt, wie viele ausgewählte Pixel jeder Breite ringsum liegen. Jede Auswahl für sich weichgezeichnet liefe
    auch zur schon entfernten Fläche hin aus – ein Schatten bliebe dort als halb sichtbarer Streifen stehen. Pixel im Inneren
    zählen 50-fach: Ein Klick wählt oft auch eine dünne Linie Mischpixel am Rand eines anderen Motivs mit, die dessen scharfe
    Kante nicht weich machen soll.
- **„Auswahl entfernen“** rechnet wie „Hintergrund entfernen“ vom Bild vor dem letzten Hintergrund-Schritt neu; das vorige
  Ergebnis bleibt währenddessen zu sehen (nur wenn das Modell neu erkennt, erscheint so lange das Bild davor).
  Hatte dieser Schritt ein Modell (und ist es noch installiert), bleibt es: die gemerkte Maske des Modells plus die Auswahl,
  ohne neue Erkennung (Sekunden statt der Rechenzeit des Modells); sonst „Ohne Modell“. Die Auswahl in der Modellliste zählt
  dafür nicht. „Hintergrund entfernen“ oben rechnet mit dem gewählten Modell und nimmt eine vorhandene Auswahl mit.
- **Mit Modell:** die Auswahl wird zusätzlich zur Erkennung Hintergrund (Alpha × (1 − Auswahl)); danach wirken Rot und Grün wie
  sonst (Grün behält auch Ausgewähltes). In „Bearbeitungen“: „BiRefNet lite + Zauberstab“.
- **Ohne Modell** (letzter Eintrag der Modellliste, ohne installiertes Modell der einzige): alles ist Motiv, nur die Auswahl ist
  Hintergrund – schnell und genau bei einfarbigem Hintergrund, etwa Produktfotos vor Weiß. Rot entfernt dann ganze nicht
  ausgewählte Flächen, die der Strich berührt. Ohne Auswahl rechnet „Hintergrund entfernen“ nicht und sagt, dass erst geklickt
  werden muss; „Auswahl entfernen“ erscheint erst mit einer Auswahl.
- **Gerechnet** wird auf demselben verkleinerten Bereich wie die Maske des Modells (`BackgroundRemover.Guide`, lange Kante
  ≤ 2048, verkleinert mit Kastenfilter): Die Vorschau zeigt genau, was „Anwenden“ entfernt, und das Anwenden nimmt die Auswahl
  der Vorschau. Kastenfilter, weil jedes Pixel des Rasters dann eine Mischung echter Farben ist; Lanczos schoss neben harten
  Kanten über (Farben jenseits von Grün und Rot), der Guided Filter musste sie mitnehmen, und auf dem Foto blieben 2–4 % neben
  der Kante stehen. Das gilt auch mit Modell: an einer Rechteckkante mit BiRefNet lite außen 59 → 52, innen fehlend 37 → 22
  (Summen der Deckkraft). Das Bild für das Modell selbst wird weiter mit Lanczos verkleinert. Die Klicks
  liegen im Pixelbild (vor der Geometrie): Sie bleiben beim Drehen, Spiegeln und Zuschneiden gültig; ein Klick außerhalb des
  sichtbaren Bereichs wählt nichts. `WandSelector` merkt sich die Fläche jeder angeklickten Farbe, ein neuer Klick oder ein bewegter
  Regler kostet nur diese eine Farbe – auch bei 25 Farben in der Liste.
- **Projektdatei:** die Schritte (`wand`: Art, Stelle, `tolerance` für den Farbton, `lightness` für die Helligkeit, zusammenhängend,
  Aufnahme; ohne `lightness`, bis 0.12.48, gilt `tolerance` wie damals für beides zusammen – ältere Projekte sehen unverändert aus) und `wandFeather` (weicher Rand in
  Pixeln, 0 wenn nicht angegeben; `wandSmooth` aus 0.12.43 wird überlesen) im Hintergrund-Schritt, dazu `wandBefore` mit den
  vorher entfernten Auswahlen (je `steps` und `feather`; ältere Versionen überlesen das Feld und entfernen nur die letzte); ohne
  Modell steht `wand-only` als Modell. Beim Laden wird die Auswahl aus den Klicks neu gerechnet (pixelgleich mit derselben Version; seit
  0.12.46 mit der fotogenauen Kante, seit 0.12.47 mit geschlossenen Fugen zwischen mehreren Klicks – ältere Projekte sehen dort
  also etwas sauberer aus).
- Tempo (Desktop, 32 Threads, 24 MP mit Rauschen): erster Klick 0,7 s (Bereich verkleinern, Oklab), jeder weitere Klick und jede
  Reglerbewegung 0,2–0,3 s, weicher Rand 0,2 s; Entfernen ohne Modell 1,4–1,8 s, mit 100 px weichem Rand etwa 0,4 s mehr.
- Code: `MagicWand`, `WandSelector`, `WandStep` (`Core/Imaging/MagicWand.cs`), `WandTolerance`; `BackgroundRemover.Plain`, `WithoutSelection`,
  `ToWorkGrid`; `BackgroundViewModel.Wand.cs`, `BackgroundViewModel.WandList.cs` (`WandRow`); `CropView.WandActive`, `Overlay`,
  `CropView.Swatch.cs`. Tests: `MagicWandTests`,
  `ProjectStepsTests.MagicWand_SurvivesSavingAndReading_WithAndWithoutModel`,
  `…EarlierMagicWandSelections_SurviveSavingAndReading_WithTheirSoftEdges`; Prüfprogramm im unsichtbaren Fenster (Klicks mit
  Umschalt/Alt, Regler, Umkehren, Spiegeln, Anwenden ohne/mit Modell, Export, Projektdatei).

## Modelle

Die App liefert keine Modelle mit; jeder Nutzer lädt sie selbst (Download-Manager, Gruppe „HINTERGRUND“). Darum gelten
die Lizenzen für den jeweiligen Nutzer — die App darf kostenlos weitergegeben werden.

| Modell | Datei | Größe | SHA-256 | Eingang | Lizenz | Quelle |
|---|---|---|---|---|---|---|
| BiRefNet general (Standard) | `BiRefNet-general-epoch_244.onnx` | 972 666 916 | `58f621f00f5d756097615970a88a791584600dcf7c45b18a0a6267535a1ebd3c` | 1024², ImageNet-normiert | MIT | GitHub-Release `ZhengPeng7/BiRefNet` v1 |
| BiRefNet lite (Swin tiny) | `BiRefNet-general-bb_swin_v1_tiny-epoch_232.onnx` | 224 005 088 | `5600024376f572a557870a5eb0afb1e5961636bef4e1e22132025467d0f03333` | 1024², ImageNet-normiert | MIT | dito |
| BiRefNet HR-matting | `BiRefNet_HR-matting-epoch_135.onnx` | 1 098 928 867 | `45b7d92ce0e2e75e1c8a564a9e84c87ac9da7f4315d2deeef3674864e809aef3` | 2048², ImageNet-normiert | MIT | dito |
| BEN2 base | `BEN2_Base.onnx` | 222 932 053 | `22cea62108ff53b7ccc20f7a008bf30494228d84b1687f29ecbe76936a998101` | 1024², 0…1 **ohne** Normierung | MIT | Hugging Face `PramaLLC/BEN2` |

Nicht genommen: `BiRefNet_lite-general-2K` — fester Eingang 1440 × 2560 (Hochformat), Querformate würden verzerrt.

Nicht mehr dabei: **RMBG-2.0** (Bria, gleiches Netz wie BiRefNet, CC BY-NC 4.0). Das Ergebnis war etwa wie bei BiRefNet general
(Messungen unten), die Lizenz erlaubt nur nicht-kommerzielle Nutzung, und Bria gibt die Datei nur nach Anmeldung und Zustimmung
frei – jeder musste sie von Hand laden und in der App auswählen. Mit dem Modell ist dieser Handlade-Weg entfallen; alle Modelle
lädt die App selbst.

Ausgänge: je nach Modell Logits oder schon 0…1 — der Messplatz prüft den Wertebereich und rechnet Logits mit dem Sigmoid um.

## Reihenfolge in der Kette

1. **Pixelbild:** Original, dann KI, Entfernen und Hintergrund in der Reihenfolge der Klicks. **Empfohlen:** Hintergrund →
   Entfernen → KI-Verbesserung – das Modell erkennt das Motiv am unbearbeiteten Foto am sichersten, die Verbesserung sieht schon den
   fertigen Inhalt, und die Regler rechnen danach nur im sichtbaren Bereich. Die Rubriken Hintergrund und Entfernen sagen es, wenn ein
   späterer Schritt zuerst kam; erzwungen wird es nicht (sonst müsste jede spätere Änderung alle folgenden KI-Schritte neu rechnen). Ein
   neuer Versuch rechnet bei allen drei vom Bild vor ihrem letzten Schritt (`ImageStep.Base`, Fehlergedächtnis #99); Entfernen nur,
   solange die Markierung ergänzt und nicht gelöscht wurde. In „Bearbeitungen“ lassen sich alle drei ausschalten: Das Programm nimmt das
   Bild vor dem ersten ausgeschalteten Schritt und rechnet die eingeschalteten späteren darauf nach – Entfernen mit derselben Markierung,
   Hintergrund mit der gemerkten Maske (ohne Modell-Lauf, 1–3 s), eine KI-Verbesserung mit ihrem Modell (Fehlergedächtnis #102).
2. **Geometrie** (`GeometryRecipe`): Begradigen, Entzerren, Gerade richten, Zuschnitt, Drehen/Spiegeln.
3. **Größe** und Rauschen: beim Vergrößern erst Rauschen, sonst danach.
4. **Regler:** Dunst, Tiefen/Lichter, Licht und Farbe, Schärfen, Körnung.
5. **Ausgabe:** Farbprofil, Metadaten.

Das Modell sieht das Bild also ohne Regler (Stufe 4); sie bleiben beim neuen Versuch stehen und wirken danach auf das
Ergebnis. Es sieht aber KI- und Entfernen-Schritte, die vor dem Hintergrund-Schritt liegen.

Gemessen an drei freigestellten Bildern (6–7 MP, 30.10.2026, `<testordner>/transparent-probe`,
`sichtbar-probe`):

- **Zeit je Stufe (ohne Zuschnitt):** Rauschen 1,1–1,4 s, Dunst 1,9–2,4 s, Tiefen/Lichter 0,9–1,0 s, Licht und Farbe 0,1 s, Schärfen 0,1 s.
  Einzelne Pixel zu überspringen brächte also nur rund 2 %; die teuren Stufen brauchen Nachbarn oder schätzen über das ganze Bild.
  Deshalb ein Rechteck statt einer Pixelmaske.
- **Nur aus sichtbaren Pixeln (seit 0.7.6 beta):** Pixel unter Alpha 1/255 bekommen Alpha 0 und Farben, die aus dem Sichtbaren
  fortgesetzt sind (`FillFromVisible`, Pull-Push), nicht mehr die des alten Hintergrunds. So sehen ihn weder die Filter noch
  steht er in der gespeicherten Datei (Fehlergedächtnis #93).

| Bild | unsichtbar | alter Hintergrund darunter, alt → neu | Motiv hängt am Hintergrund (außerhalb 300 px geschwärzt), Mittel in Stufen, alt → neu | PNG, alt → neu |
|---|---|---|---|---|
| Gruppe | 87,5 % | 12,6 → 0 % | 1,97 → 0,06 | 6,8 → 2,3 MB |
| Zuckerwatte | 54,9 % | 38,2 → 0 % | 0,56 → 0,16 | 6,7 → 3,9 MB |
| Kleid | 83,0 % | 8,5 → 0 % | 0,20 → 0,18 | 6,4 → 2,8 MB |

Ganz 0 wird die Abhängigkeit nicht: Kanten rechnen zu Recht mit dem Hintergrund in ihrer Nähe, und einzelne Pixel weichen weiter
ab (max 27–33 Stufen). Die Füllung sehen die Filter nur noch innerhalb des Rechtecks (siehe unten).

**Zuschnitt auf das Sichtbare (seit 0.7.8 beta, `VisibleArea`):** Die Filter rechnen bei jedem transparenten Bild nur im Rechteck um die
sichtbaren Pixel, als wäre es darauf zugeschnitten; das Ergebnis ist pixelgleich mit einem echten Zuschnitt (Test). Das gilt für Export,
Größenschätzung und Vorschau, auch beim Ziehen. Opake Bilder sind unverändert: Export alt gegen neu 0 abweichende Werte, Vorschau gleiche
Prüfsumme.

Gemessen im Wechsel, je 3 Läufe, Rauschen 0,3, Dunst 40–45, Tiefen/Lichter 20, Helligkeit 10, Schärfen 0,5, Notebook mit integrierter
Grafik:

| Bild | Rechteck | Vorschau, erste | Vorschau, nur Dunst geändert | Export als PNG | Motiv alt gegen neu, Mittel |
|---|---|---|---|---|---|
| Gruppe | 21 % | 4,7–5,1 → 2,5–2,6 s | 3,0–3,3 → 1,3–1,5 s | 45–48 → 8–9 s | 4,4 Stufen (10,9 % der Pixel über 8) |
| Kleid | 30 % | 5,0–5,5 → 2,6–3,1 s | 3,1–3,4 → 1,0–1,1 s | 44–45 → 11–13 s | 1,8 Stufen (2,5 % über 8) |
| Zuckerwatte | 75 % | 5,5–6,4 → 4,6–5,7 s | 3,5–3,8 → 2,4–2,8 s | 34–35 → 25–26 s | 0,8 Stufen (0,1 % über 8) |

Unter voll transparenten Pixeln steht in der Datei Schwarz statt der Füllung (`Pixels.ClearInvisible`, seit 0.7.9 beta): Die Füllung brauchen
nur die Filter, gerastert ist sie Rauschen, das PNG langsam packt. In der App, alt gegen neu im Wechsel: Export Gruppe 8–11 → 4–6 s, Kleid
11 → 5–7 s, Zuckerwatte 25–27 → 14–19 s; PNG 7,7 → 5,3, 10,9 → 7,0, 19,1 → 12,5 MB; Sichtbares unverändert, opake Bilder pixelgleich.

Die Radien der Filter hängen an der langen Kante des gerechneten Bildes, also jetzt an der des Rechtecks: daher die Änderung am Motiv.
Vorschau gegen Export (Blöcke 16 × 16, Mittel) wurde dadurch nicht schlechter: 1,74 → 1,60, 2,18 → 1,83, 3,25 → 2,94 Stufen.

## Rechnung (`ImageConverter.Core/Ai/BackgroundRemover.cs`)

1. **Erkennen:** Ausschnitt auf 1024² (Modellkante, Lanczos) und auf die Arbeitsgröße (lange Kante ≤ 2048, Kastenfilter: die
   Führung für Kanten, Farben und Zauberstab, siehe „Zauberstab“), Modell rechnen, Logits → Sigmoid, Maske auf die Arbeitsgröße.
2. **Pinsel:** Objekte = zusammenhängende Flächen mit Alpha > ½, bis in ihre weichen Ränder (Alpha > 0,02) erweitert.
   Grün zuerst (vergrößerter zweiter Lauf, berührte Objekte dazu), dann Rot (berührte Objekte und Pixel unter dem
   Strich auf 0, außer grün geschützte Objekte).
3. **Kanten:** Guided Filter (σ 2, ε 10⁻³) mit dem Foto als Führung; die Koeffizienten bei Arbeitsgröße, angewendet mit
   dem Foto in voller Auflösung (Fast Guided Filter) — keine Treppen auch bei 24 MP.
4. **Farbsaum:** Vordergrundfarbe per Blur Fusion (Forte & Pitié 2021, zwei Durchgänge r ≈ 90 und 6) — sonst bleibt an
   Haaren und Armen ein Rand in der alten Hintergrundfarbe (an den Testbildern weg).
5. **Ergebnis:** transparent = Alpha (16 Bit) mit geschätzter Vordergrundfarbe; unscharf = F·α + B·(1 − α), B = Gauß
   (σ = Stärke × 2 % der langen Kante) nur über den Hintergrund (normierte Faltung, das Motiv färbt nicht ab).
   Speichern: PNG, WebP, TIFF, AVIF, JPEG XL mit Transparenz; JPEG/BMP mit Weiß. Upscaling vergrößert die Maske mit.

Zeiten nach dem Modell (8 Testbilder bis 3000 px, CPU): Kanten + Farben 0,2–2,9 s, unscharf 0,2–1,5 s.
Bei 24 MP (Desktop mit 32 Threads, BiRefNet lite auf der CPU): Erkennen 5 s, roter Pinsel 0,05 s, grüner Pinsel mit
Zoom-Lauf 5 s, Kanten + Farben 0,4–1,5 s, unscharf 0,4–0,8 s.

Speicher: Das Modell braucht auf der CPU je Lauf 6–7 GB Zwischenspeicher. Hintergrund-Modelle laufen deshalb ohne
den Speicher-Pool der ONNX Runtime – sonst blieb er nach dem Lauf belegt und wuchs (7,0 → 11,7 GB, Fehlergedächtnis
#88). Danach hält das Programm rund 1 GB. Auf der Grafikkarte wird die Sitzung nach dem Lauf geschlossen (#92).

Je Modell (Notebook mit integrierter Grafik, je eigener Prozess, 1024², MB privater Speicher, 30.10.2026):

| Modell | Weg | Laden | Rechnen | Spitze | danach, offen | geschlossen |
|---|---|---|---|---|---|---|
| BiRefNet lite | CPU | 5,0 s | 12,0 s | 5 213–6 262 | 331 | 32 |
| BiRefNet lite | Grafikkarte | 6,0 s | 9,1 s | 15 647 | 15 631 | 338 |
| BEN2 | CPU | 3,2 s | 15,5 s | 3 674 | 493 | 33 |
| BiRefNet general | CPU | 6,8 s | 23,8 s | 6 016–7 101 | 1 108 | 36 |
| BiRefNet general (fp16) | Grafikkarte | 19,3 s | 17,8 s | 8 797 | 8 781 | 89 |
| RMBG-2.0 (nicht mehr dabei) | CPU | 10,7 s | 27,7 s | 6 096–7 154 | 1 075 | 33 |
| RMBG-2.0 (nicht mehr dabei) | Grafikkarte | 9,0 s | 16,0 s | 13 505 | 13 490 | 323 |

Die Spitze auf der Grafikkarte bleibt: Sie ist der Preis des Rechenwegs. BiRefNet lite rechnet deshalb seit 0.7.5 beta nur
noch auf der CPU (3 s langsamer, rund 10 GB weniger); BiRefNet general nur mit dem optionalen Zusatz auf der Grafikkarte.
Prüfung: `BackgroundTests` (Ersatzmodell: Kanten, Rot, Grün mit Zoom, Farbsaum, Unscharf, Ausschnitt);
`<testordner>/hintergrund-probe` (Kern an den Testbildern), `hintergrund-ui` (Rubrik im unsichtbaren
Fenster: Automatik, Rot, Grün, Unscharf, Export PNG, Rückgängig).

## Messplatz

`<testordner>/hintergrund/` (`messplatz.py`: CPU-Zeiten, Masken, Vergleichsbögen; `gpu.py`: Zeit mit
DirectML und Abweichung zur CPU). Acht Testbilder: lange Haare, Zuckerwatte, Zopf vor Palmen, ganze Person mit Blumen,
Schildkröte mit zwei Personen, Gruppe am Strand, Fliegenpilz, kahle Äste vor Himmel (Bilder bis 3000 px).

### Ergebnis (29.10.2026, Notebook mit integrierter Grafik)

| Modell | CPU je Bild | Grafikkarte (DirectML) | Qualität |
|---|---|---|---|
| BiRefNet general | 24 s | 11–13 s mit `onnx-community/BiRefNet-ONNX` `model_fp16.onnx` und **ohne Graph-Optimierung**; Abweichung zu fp32 im Mittel 0,02–0,05 Stufen, > 8 Stufen an 0,005–0,05 % der Pixel. fp32 auf der Grafikkarte: bricht ab (Speicher) | am saubersten: Zuckerwatte ohne die Leute daneben, Pilz, Gruppe |
| BiRefNet lite | 11 s | 7–9 s (fp32, ohne Graph-Optimierung), bitgleich bis 1 Stufe | gut, lässt öfter Reste stehen (Beine im Hintergrund) |
| BEN2 | 17 s | 9 s, aber **weicht ab** (bis 122 Stufen, Mittel 0,7) — vorerst CPU | feinste Haare (abstehende Strähnen), behält aber Personen im Hintergrund (Zuckerwatte) |
| RMBG-2.0 (nicht mehr dabei) | 23 s | 14 s, gleich (höchstens 1 Stufe), mit Optimierung | etwa wie BiRefNet general |
| BiRefNet HR-matting | 116–196 s | lädt nicht | **verworfen**: zu langsam, Speicher reichte beim 6. Bild nicht, Schleier und falsche Reste (Blatt beim Pilz, Sand) |

- **DirectML und BiRefNet:** Mit Graph-Optimierung bricht das Laden ab („Split … Cannot parse data from external tensors“) —
  bei allen BiRefNet-Dateien; RMBG-2.0 (gleiches Netz, anders exportiert) lädt. Ohne Optimierung geht es.
- **Grenze:** Landschaft ohne klares Motiv (Äste vor Himmel): BiRefNet entfernt alles, BEN2/RMBG-2.0 behalten zufällige
  Teile. Das Verfahren stellt ein Motiv frei — Himmel ersetzen bräuchte ein eigenes Himmel-Modell.
- **Farbsaum:** An Armen vor Grün bleibt ein grüner Rand (alle Modelle) — der Schritt „Farbsaum entfernen“ ist nötig.

## Analyserunde (29.10.2026, 0.6.38–0.6.42 beta)

Geprüft mit BiRefNet lite auf der CPU (Desktop, 32 Threads), Ersatzmodellen und künstlichen Bildern; Prüfprogramme
außerhalb des Projekts: `<testordner>/hintergrund-ui` (unsichtbares Fenster: Blättern und neue
Bilder während der Berechnung) und `hintergrund-probe` (Modi `eingaben`, `grau`, `modelle`, `formate`, `messen`,
`arena`, `fuzz`).

| Bereich | Ergebnis |
|---|---|
| Blättern während der Berechnung | **Fehler #85** (Bild freigegeben, aus dem gerechnet wurde – betraf alle KI-Bildschritte) und **#86** (Ergebnis des falschen Bildes gemerkt) – behoben |
| Bildarten | CMYK, Palette, schon transparent: in Ordnung. **Graustufen: Fehler #87** – behoben |
| Größen | 1 × 1, 2 × 2, 4000 × 3, 3 × 4000, Ausschnitt 10 × 10 am Rand: in Ordnung |
| Präparierte Modellausgaben | falsche Länge, leer, NaN: **#87** – jetzt klare Meldung; ±unendlich ohne Absturz |
| Rundläufe transparent | PNG/TIFF 16 Bit mit Alpha, WebP/AVIF/JPEG XL mit Alpha, JPEG/BMP mit weißem Hintergrund: in Ordnung |
| Speicher | **#88**: Speicher-Pool der ONNX Runtime hielt bis 11,7 GB – für Hintergrund-Modelle aus, pixelgleich |
| Modell-Import | **#89**: Verknüpfung abgelehnt – behoben; falsche Größe/Inhalt, Abbruch, gleiche Datei: in Ordnung |
| Fuzzing | 2500 + 1500 Läufe (Größen, Ausschnitte, Striche außerhalb, NaN-Punkte, Radius bis 10⁶, Stärke −1…5): keine Fehler, langsamster Lauf 0,36 s. Speicher stabil (220–255 MB), sobald der Pufferpool wie im Programm nach jedem Lauf geleert wird – ohne Leeren wuchs er im Prüfprogramm, kein Fehler des Programms |
| Tempo | nichts zu holen: Pinsel 0,05 s, Kanten + Farben unter 1,5 s bei 24 MP; den Rest braucht das Modell |

Nicht geprüft: Grafikkarte (DirectML gibt es nur unter Windows), die anderen Hintergrund-Modelle (nur BiRefNet
lite ist hier geladen), echte Fotos.
