# Nexify Player testen

Er zijn twee soorten tests: automatische tests (xUnit, ook in CI) en een handmatige testlijst die je op een echte Windows-pc doorloopt. Bouw eerst de solution zoals beschreven in [BUILD.md](BUILD.md); de commando's hieronder gebruiken `--no-build` en gaan uit van een Release-build in de hoofdmap van de repository.

## Overzicht van de testprojecten

| Project | Wat | Waar |
|---|---|---|
| `tests/Nexify.Core.Tests` | Wachtrij, formaatdetectie, mapscan, natuurlijke sortering, foutclassificatie | Windows en Linux |
| `tests/Nexify.Infrastructure.Tests` | Instellingen, recente bestanden, atomisch schrijven, gegevensmap, taalbestanden | Windows en Linux |
| `tests/Nexify.Presentation.Tests` | Viewmodels met een nep-afspeelengine, sneltoetsregels, vensterpositie | Windows en Linux |
| `tests/Nexify.Playback.Tests` | Afspelen met echte LibVLC: alle formaten, spoelen, einde, fouten, speciale tekens in paden | Alleen Windows, met `NEXIFY_TEST_MEDIA` |
| `tests/Nexify.App.UiTests` | WPF-thema's (`ThemeResourcesTests`), schermafbeeldingen (`ShellScreenshotTests`) en UI-smoketests met FlaUI (`SmokeTests`) | Alleen Windows |

## Unittests (elk besturingssysteem)

```bash
dotnet test tests/Nexify.Core.Tests -c Release --no-build
dotnet test tests/Nexify.Infrastructure.Tests -c Release --no-build
dotnet test tests/Nexify.Presentation.Tests -c Release --no-build
```

Deze drie projecten zijn `net8.0` en draaien op Windows, Linux en macOS.

**Op Linux** kun je beter niet de hele solution testen. `dotnet test NexifyPlayer.sln` slaat daar de afspeeltests over (ze melden *Playback integration tests run on Windows only.*), maar `Nexify.App.UiTests` kan niet starten omdat de Windows Desktop-runtime ontbreekt. Het commando eindigt dan met exitcode 1, ook als alle andere tests slagen.

## Alle tests op Windows

Op Windows draai je alles in één keer:

```powershell
dotnet test NexifyPlayer.sln -c Release --no-build
```

Let op:

- Zonder `NEXIFY_TEST_MEDIA` worden de afspeeltests overgeslagen en faalt de smoketest `StartWithFile_PositionAdvances`. Maak eerst testmedia (zie hieronder).
- De UI-tests starten de echte app en gebruiken muis en toetsenbord. Raak de pc niet aan zolang ze lopen.
- De UI-tests zetten `NEXIFY_DATA_DIR` per test op een nieuwe tijdelijke map. Je eigen instellingen en recente bestanden blijven dus onaangeroerd.

### Testmedia maken

Hiervoor heb je ffmpeg en PowerShell 7 nodig.

```powershell
pwsh tests/media/generate-test-media.ps1 -OutDir "$env:TEMP\nexify-media"
$env:NEXIFY_TEST_MEDIA = "$env:TEMP\nexify-media"

pwsh tests/media/generate-showcase-media.ps1 -OutDir "$env:TEMP\nexify-showcase"
$env:NEXIFY_SHOWCASE_MEDIA = "$env:TEMP\nexify-showcase"
```

`generate-test-media.ps1` maakt bestanden van 3 seconden in MP3, WAV, FLAC, OGG, M4A (AAC en ALAC), WMA, MP4, MKV, AVI, MOV, WebM, WMV en MPEG, plus een toon van 60 seconden (`tone-long.mp3`) voor de smoketest. `generate-showcase-media.ps1` maakt langere bestanden met titel en artiest voor de schermafbeeldingen.

### Afspeel-integratietests

```powershell
dotnet test tests/Nexify.Playback.Tests -c Release --no-build
```

Vereist `NEXIFY_TEST_MEDIA`. Video wordt afgespeeld zonder zichtbaar venster.

### WPF-thematests

```powershell
dotnet test tests/Nexify.App.UiTests -c Release --no-build --filter "FullyQualifiedName~ThemeResourcesTests"
```

### Schermafbeeldingen

```powershell
$env:NEXIFY_SCREENSHOT_DIR = "$env:TEMP\nexify-screenshots"
dotnet test tests/Nexify.App.UiTests -c Release --no-build --filter "FullyQualifiedName~ShellScreenshotTests"
```

- Zonder `NEXIFY_SCREENSHOT_DIR` komen de afbeeldingen in `%TEMP%\nexify-screenshots`.
- Zonder `NEXIFY_SHOWCASE_MEDIA` worden de schermafbeeldingen van de speler en van *Recent geopend* overgeslagen; die van de lege app worden wel gemaakt.

### UI-smoketests

```powershell
$env:NEXIFY_APP_EXE = "$PWD\out\x64\NexifyPlayer.exe"
dotnet test tests/Nexify.App.UiTests -c Release --no-build --filter "FullyQualifiedName~SmokeTests"
```

- `NEXIFY_APP_EXE` wijst naar de app die getest wordt. In CI is dat de gepubliceerde x64-versie (zie [BUILD.md](BUILD.md#publiceren)).
- Laat je de variabele weg, dan gebruiken de tests `src\Nexify.App\bin\Release\net8.0-windows10.0.19041.0\NexifyPlayer.exe` (of de Debug-build).
- De smoketests controleren:
  - dat het venster binnen 15 seconden verschijnt;
  - dat het thema *Licht* in `settings.json` wordt opgeslagen;
  - dat *English* het label *Instellingen* verandert in *Settings*;
  - dat starten met een testbestand de tijdlijn laat lopen.

### Omgevingsvariabelen

| Variabele | Gebruikt door | Betekenis |
|---|---|---|
| `NEXIFY_TEST_MEDIA` | Playback-tests, `SmokeTests` | Map met de uitvoer van `generate-test-media.ps1` |
| `NEXIFY_SHOWCASE_MEDIA` | `ShellScreenshotTests` | Map met de uitvoer van `generate-showcase-media.ps1` |
| `NEXIFY_SCREENSHOT_DIR` | `ShellScreenshotTests` | Waar de schermafbeeldingen komen |
| `NEXIFY_APP_EXE` | UI-tests | Pad naar de `NexifyPlayer.exe` die getest wordt |
| `NEXIFY_DATA_DIR` | De app zelf | Andere map voor gegevens en logs (logs in `<map>\logs`); de UI-tests zetten deze zelf |

## Handmatige testlijst (Windows)

Doorloop deze lijst op een echte pc met **Windows 11**, en waar mogelijk ook met **Windows 10**. Gebruik de build uit het artefact `NexifyPlayer-win-x64` (zie de [README](../README.md#downloaden)). Vink een punt af als de verwachte uitkomst klopt, en noteer anders bij *Bevindingen* wat er gebeurde.

Testgegevens: een paar eigen muziekbestanden (MP3, FLAC en M4A), een video in 1080p en een in 4K, een map met submappen, en een USB-stick.

Windows-versie(s) getest:

### 1. Uiterlijk en thema's

- [ ] **Donker thema.** Start de app en ga langs Home, Nu speelt en Instellingen.
  Verwacht: zwarte achtergrond met een zachte groene gloed linksboven, limoengroene accenten, alle tekst goed leesbaar, nergens witte vlakken of afgekapte tekst.
- [ ] **Licht thema.** Zet *Instellingen* → *Thema* op *Licht*.
  Verwacht: de app wordt direct licht, ook de titelbalkrand; groene tekst en iconen blijven leesbaar.
- [ ] **Systeem.** Zet het thema op *Systeem* en wissel in Windows (*Instellingen* → *Persoonlijke instellingen* → *Kleuren*) de app-modus tussen licht en donker.
  Verwacht: Nexify Player wisselt mee zonder herstart.
- [ ] **Taal.** Wissel tussen *Nederlands* en *English*.
  Verwacht: alle teksten wisselen direct, ook in de bedieningsbalk en de tooltips.

Bevindingen:

### 2. Venster en zijbalk

- [ ] **Zijbalk inklappen.** Maak het venster smaller dan ongeveer 900 pixels.
  Verwacht: de zijbalk toont alleen iconen; met de muis erop zie je het label als tooltip. Weer breder maken klapt hem uit.
- [ ] **Snap Layouts (Windows 11).** Houd de muis stil boven de maximaliseerknop.
  Verwacht: het menu met Snap-indelingen verschijnt en een indeling kiezen werkt.
- [ ] **Minimale grootte.** Maak het venster zo klein mogelijk.
  Verwacht: niet kleiner dan 720 × 480; de bedieningsbalk blijft bruikbaar.
- [ ] **Positie onthouden.** Verplaats en vergroot het venster, sluit de app en start opnieuw. Herhaal met het venster gemaximaliseerd.
  Verwacht: zelfde plek, grootte en gemaximaliseerde staat.
- [ ] **Tweede scherm (als je er een hebt).** Zet het venster op het tweede scherm, sluit de app, koppel het scherm los en start opnieuw.
  Verwacht: het venster verschijnt op het hoofdscherm.

Bevindingen:

### 3. Openen en afspelen

- [ ] **Bestanden openen.** Kies *Bestanden openen* en selecteer een paar muziekbestanden (MP3, FLAC, M4A).
  Verwacht: het eerste bestand speelt met geluid; titel en artiest staan in de bedieningsbalk (zonder metadata de bestandsnaam).
- [ ] **Map openen.** Kies *Map openen* en kies een map met submappen.
  Verwacht: tijdens het zoeken een laadindicator; daarna staan alle ondersteunde bestanden in de wachtrij, op natuurlijke volgorde ("2" vóór "10"). Zitten er andere bestanden in, dan zie je één melding met het aantal overgeslagen bestanden.
- [ ] **Video 1080p en 4K.** Open beide video's.
  Verwacht: vloeiend beeld met geluid op *Nu speelt*; spoelen werkt zonder lang zwart beeld.
- [ ] **Tijdlijn.** Sleep de tijdlijn en klik op een punt.
  Verwacht: tijdens het slepen zie je de doeltijd; bij loslaten of klikken springt het afspelen naar die plek.
- [ ] **Volgende en vorige.** Laat een nummer langer dan 3 seconden spelen en klik *Vorige*; klik meteen nog eens *Vorige*.
  Verwacht: de eerste keer begint het nummer opnieuw, de tweede keer ga je naar het vorige nummer.
- [ ] **Shuffle en herhalen.** Zet shuffle aan en probeer *Herhalen: uit*, *alles* en *één*.
  Verwacht: shuffle speelt in willekeurige volgorde zonder dubbele nummers en de lijst zelf verandert niet; *alles* begint na het laatste nummer opnieuw, *één* herhaalt het huidige nummer; *uit* stopt na het laatste nummer. Klik met shuffle aan een nummer in de wachtrij aan en laat de rest uitspelen: elk nummer komt precies één keer langs, ook de nummers die in de oude volgorde vóór het gekozen nummer stonden.
- [ ] **Opdrachtregel.** Start `NexifyPlayer.exe "<pad naar een bestand>"` vanuit een opdrachtprompt.
  Verwacht: het bestand begint te spelen zodra de speler geladen is.
- [ ] **Geen automatisch verder.** Sluit de app tijdens het afspelen en start opnieuw.
  Verwacht: er speelt niets vanzelf.

Bevindingen:

### 4. Slepen en neerzetten

- [ ] **Bestanden en mappen.** Sleep bestanden en daarna een map uit Verkenner naar het venster (op Home en op Nu speelt).
  Verwacht: de sleepzone op Home licht op; na loslaten wordt alles geopend volgens de instelling *vervangen* of *toevoegen*.
- [ ] **Wachtrij ordenen.** Sleep een item in de wachtrij naar een andere plek. Probeer met de rechtermuisknop *Als volgende afspelen* en *Verwijderen*, dubbelklik een item en kies *Wachtrij wissen*.
  Verwacht: alles doet wat het zegt; het spelende item blijft gemarkeerd.

Bevindingen:

### 5. Sneltoetsen

Klik eerst ergens in het venster (niet in een tekstveld).

- [ ] **Spatie** pauzeert en hervat.
- [ ] **← / →** spoelt terug en vooruit met de spoelstap uit Instellingen (probeer 5, 10 en 30 s).
- [ ] **↑ / ↓** zet het volume 5 hoger of lager.
- [ ] **M** dempt en heft het dempen op.
- [ ] **N / P** gaat naar het volgende en vorige item.
- [ ] **Ctrl+O** opent het dialoogvenster voor bestanden, **Ctrl+Shift+O** dat voor mappen.
- [ ] **Ctrl+,** opent Instellingen.
- [ ] **Op de instellingenpagina** veranderen de pijltjes een geselecteerde keuzelijst of schuifregelaar en spoelen ze niet.

Bevindingen:

### 6. Instellingen en gegevens

- [ ] **Standaardvolume.** Zet *Standaardvolume bij opstarten* op 30%, zet het volume tijdens het afspelen op iets anders, sluit en start opnieuw.
  Verwacht: het volume begint weer op 30%.
- [ ] **Wachtrij vervangen of aanvullen.** Kies *Aan de wachtrij toevoegen* en open nog een bestand.
  Verwacht: het bestand komt achteraan de wachtrij en het huidige nummer speelt door.
- [ ] **Over Nexify Player.** Klik *Licenties van derden* en *Logmap openen*.
  Verwacht: de licentietekst opent (in Kladblok of je standaardteksteditor) en Verkenner opent `%LOCALAPPDATA%\Nexify Player\logs` met een logbestand van vandaag. De versie is 0.1.0.
- [ ] **Beschadigd instellingenbestand.** Sluit de app. Open `%APPDATA%\Nexify Player\settings.json` in Kladblok, vervang de inhoud door `dit is geen json` en sla op. Start de app.
  Verwacht: de app start met standaardinstellingen en meldt *"Je instellingen konden niet worden gelezen en zijn teruggezet. Een kopie is bewaard."* Naast `settings.json` staat `settings.corrupt.json` met de kapotte inhoud.
- [ ] **Beschadigde recentlijst.** Sluit de app. Vervang de inhoud van `%APPDATA%\Nexify Player\recent.json` door `dit is geen json` en start de app.
  Verwacht: de lijst *Recent geopend* is leeg en de app meldt *"Je lijst met recente bestanden kon niet worden gelezen en is leeggemaakt. Een kopie is bewaard."* Naast `recent.json` staat `recent.corrupt.json` met de kapotte inhoud.

Bevindingen:

### 7. Recent geopend en USB-schijf

- [ ] **Recent geopend.** Speel een paar bestanden af en ga naar Home.
  Verwacht: de bestanden staan bovenaan *Recent geopend* met icoon, naam, map en datum. Klikken speelt af; een item verwijderen en *Lijst wissen* werken.
- [ ] **Losgekoppelde USB-schijf.** Speel een bestand van een USB-stick af, sluit de app, haal de stick eruit en start de app.
  Verwacht: het bestand staat niet in *Recent geopend* en er verschijnt geen foutmelding.
- [ ] **USB-schijf terug.** Sluit de app, plaats de stick weer en start de app.
  Verwacht: het bestand staat weer in *Recent geopend* en speelt af.

Bevindingen:

### 8. Foutafhandeling

- [ ] **Kapot bestand.** Hernoem een tekstbestand naar `kapot.mp4` en open het samen met een paar goede bestanden.
  Verwacht: een melding dat het bestand niet kan worden afgespeeld; de speler gaat door met het volgende bestand.
- [ ] **Verdwenen bestand.** Zet een bestand in de wachtrij, verwijder of hernoem het in Verkenner en dubbelklik het daarna in de wachtrij.
  Verwacht: de melding *"Bestand niet gevonden: …"* en de speler slaat het over.
- [ ] **Meldingen.** Veroorzaak snel na elkaar meerdere meldingen.
  Verwacht: rechtsonder, maximaal 3 tegelijk, elk verdwijnt na ongeveer 6 seconden en is eerder weg te klikken.

Bevindingen:
