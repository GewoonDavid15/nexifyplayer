# Nexify Player

Nexify Player is een moderne mediaspeler voor Windows, gemaakt door Next Solutions. De speler draait op .NET 8 (WPF) en gebruikt LibVLC om audio en video af te spelen.

## Status

Versie **0.1.0**: deelproject 1 van 8 (**Basis**). Je kunt al audio- en videobestanden en complete mappen openen en afspelen, in een venster in de huisstijl van Next Solutions, met thema's, twee talen en opgeslagen instellingen.

Er is nog geen installer. De build is een losse map die je uitpakt en waaruit je `NexifyPlayer.exe` start.

Schermafbeeldingen komen in een later deelproject in deze README. Tot die tijd maakt elke CI-build ze automatisch; je vindt ze in het artefact `screenshots` (zie [Downloaden](#downloaden)).

## Wat werkt er nu

**Afspelen**
- Audio en video afspelen via LibVLC.
  - Audio: `.mp3 .wav .flac .aac .m4a .ogg .oga .opus .wma .alac`.
  - Video: `.mp4 .m4v .mkv .avi .mov .wmv .webm .mpeg .mpg .ts .m2ts`.
- Bedieningsbalk onderaan met afspelen/pauzeren, vorige, volgende, willekeurig (shuffle), herhalen (uit / alles / één), tijdlijn om te spoelen, dempen en volume.
- Titel en artiest uit de metadata van het bestand; zonder metadata de bestandsnaam.
- *Vorige* begint het huidige nummer opnieuw als het al langer dan 3 seconden speelt; anders ga je naar het vorige item.
- Er wordt bij het opstarten niet automatisch verdergegaan met wat je het laatst afspeelde.

**Openen**
- *Bestanden openen* en *Map openen* op de pagina Home. Een map wordt inclusief submappen doorzocht, op natuurlijke volgorde ("2" vóór "10"); verborgen en systeemmappen worden overgeslagen.
- Bestanden en mappen naar het venster slepen.
- Bestanden of mappen meegeven op de opdrachtregel, bijvoorbeeld `NexifyPlayer.exe "D:\Muziek\nummer.mp3" "D:\Video's"`.
- Niet-ondersteunde bestanden worden overgeslagen met één samenvattende melding.

**Wachtrij** (pagina *Nu speelt*)
- Items verslepen, verwijderen, *als volgende afspelen*, wachtrij wissen; dubbelklikken speelt een item af.
- Instelbaar of openen de wachtrij vervangt of aanvult.

**Recent geopend** (pagina Home)
- De laatste 20 bestanden die je hebt afgespeeld. Klikken speelt af; je kunt losse items verwijderen of de lijst wissen.
- Bestanden die (tijdelijk) niet bestaan, bijvoorbeeld op een losgekoppelde USB-schijf, worden niet getoond maar ook niet uit de lijst gewist.

**Instellingen**
- Thema: Donker, Licht of Systeem (volgt het app-thema van Windows, ook live).
- Taal: Nederlands of English. Bij de eerste start Nederlands als Windows in het Nederlands staat, anders Engels.
- Afspelen: standaardvolume bij opstarten, spoelstap (5, 10 of 30 seconden) en wachtrij vervangen of aanvullen bij openen.
- Over Nexify Player: versie, licenties van derden en een knop om de map met logbestanden te openen.
- Wijzigingen worden direct opgeslagen.

**Venster**
- Eigen titelbalk in de huisstijl; Snap Layouts van Windows 11 werken op de maximaliseerknop.
- Venstergrootte en -positie worden onthouden. Staat het venster buiten de huidige schermen (bijvoorbeeld na het loskoppelen van een tweede monitor), dan komt het terug op het hoofdscherm.
- De zijbalk klapt onder een vensterbreedte van 900 pixels in tot alleen iconen.

**Meldingen en fouten**
- Meldingen verschijnen rechtsonder, verdwijnen na 6 seconden en er staan er maximaal 3 tegelijk in beeld.
- Een bestand dat niet bestaat, niet toegankelijk is of niet kan worden afgespeeld, wordt met een melding overgeslagen. Na drie fouten op rij stopt het afspelen.
- Een beschadigd of onleesbaar instellingenbestand wordt bewaard als `settings.corrupt.json`; de app gaat verder met standaardinstellingen en meldt dat. Een bestand dat even bezet is, wordt eerst een paar keer opnieuw gelezen en nooit zomaar overschreven. Voor de lijst met recente bestanden geldt hetzelfde (`recent.corrupt.json`).
- Kan LibVLC niet worden geladen, dan blijft de app open met een uitleg en is afspelen uitgeschakeld.
- Bij een onverwachte fout krijg je een venster met een knop *Logmap openen*.

## Sneltoetsen

| Toets | Actie |
|---|---|
| Spatie | Afspelen / pauzeren |
| ← / → | Terug / vooruit met de ingestelde spoelstap |
| ↑ / ↓ | Volume +5 / −5 |
| M | Dempen aan/uit |
| N / P | Volgende / vorige |
| Ctrl+O | Bestanden openen |
| Ctrl+Shift+O | Map openen |
| Ctrl+, | Instellingen |

De speltoetsen (Spatie, pijltjes, M, N, P) werken niet terwijl een tekstveld de focus heeft of een menu open staat. Op een keuzelijst, schuifregelaar of keuzerondje gebruiken Spatie en de pijltjes dat element zelf; in een lijst verplaatsen de pijltjes de selectie.

## Downloaden

Elke push naar een branch van de repository wordt op GitHub Actions gebouwd en getest (workflow `build`, op een Windows-runner). Zo haal je de build op:

1. Open de repository op GitHub en ga naar het tabblad **Actions** (je moet zijn ingelogd).
2. Kies de workflow **build** en open de bovenste geslaagde run van de branch die je wilt testen.
3. Download onderaan de pagina, bij **Artifacts**, het artefact voor jouw Windows:
   - `NexifyPlayer-win-x64`: voor 64-bits Windows (de meeste pc's);
   - `NexifyPlayer-win-x86`: voor 32-bits Windows.
4. Pak het zip-bestand uit naar een eigen map, bijvoorbeeld `C:\Programma's\Nexify Player`.
5. Start `NexifyPlayer.exe` in die map.

De build is *self-contained*: .NET hoeft niet op de pc te staan. Vereist is Windows 10 versie 2004 of nieuwer, of Windows 11. Omdat de exe nog niet digitaal is ondertekend, kan Windows SmartScreen bij de eerste start waarschuwen; via *Meer informatie* → *Toch uitvoeren* start je de app.

Bij een run staan ook de artefacten `screenshots` (schermafbeeldingen uit de UI-tests) en `test-results` (de `.trx`-testresultaten).

## Gegevens en logbestanden

| Wat | Locatie |
|---|---|
| Instellingen (`settings.json`) en recente bestanden (`recent.json`) | `%APPDATA%\Nexify Player\` |
| Logbestanden (`nexify-JJJJMMDD.log`, één per dag, laatste 7 bewaard) | `%LOCALAPPDATA%\Nexify Player\logs\` |

Is de omgevingsvariabele `NEXIFY_DATA_DIR` gezet, dan komen de gegevens in die map en de logbestanden in `<map>\logs`. De tests gebruiken dit om je eigen gegevens niet aan te raken.

## Gepland

De volgende deelprojecten zijn **gepland** en zitten nog niet in deze versie:

2. **Audio-engine:** equalizer, bass boost, normalisatie, crossfade, afspeelsnelheid, gapless afspelen.
3. **Muziekbibliotheek:** scannen, artiesten/albums/genres, hoesjes, playlists, favorieten, zoeken, metadata bewerken.
4. **Videospeler:** volledig scherm, Picture-in-Picture, frame voor frame, screenshots, zoom en beeldverhouding, audio- en ondertitelsporen.
5. **Films en series:** herkenning, seizoenen en afleveringen, posters, optionele online metadata.
6. **Windows-integratie:** mediabediening van Windows (SMTC), mediatoetsen, taakbalk, systeemvak, bestandskoppelingen, automatisch starten, één exemplaar tegelijk.
7. **Updates:** via GitHub Releases, met updategeschiedenis.
8. **Installer:** installatiewizard in eigen huisstijl voor x64 en x86, met verwijderprogramma en vermelding in *Apps en onderdelen*.

## Documentatie

- [docs/BUILD.md](docs/BUILD.md): zelf bouwen, testen en publiceren.
- [docs/TESTING.md](docs/TESTING.md): automatische tests en de handmatige testlijst voor Windows.

## Licenties van derden

Nexify Player gebruikt onder meer:

- **LibVLC** en **LibVLCSharp** (VideoLAN), onder de LGPL-2.1 (of later). LibVLC wordt als losse DLL's meegeleverd in de map `libvlc` en dynamisch geladen.
- De lettertypen **Inter** en **Archivo**, onder de SIL Open Font License 1.1. De licentieteksten staan in de map `Licenses` naast `NexifyPlayer.exe`.

Het volledige overzicht staat in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Dit bestand wordt als `THIRD-PARTY-NOTICES.txt` met de app meegeleverd en is te openen via *Instellingen* → *Licenties van derden*.
