# Nexify Player bouwen

Deze handleiding beschrijft hoe je Nexify Player zelf bouwt, test en publiceert. De commando's zijn dezelfde als in de CI-workflow [`.github/workflows/build.yml`](../.github/workflows/build.yml). Voer ze uit vanuit de hoofdmap van de repository.

## Vereisten

- **.NET 8 SDK**, versie 8.0.400 of een nieuwere 8.0-versie (vastgelegd in `global.json`).
- **Windows 10 (versie 2004 of nieuwer) of Windows 11** om de app te starten en de Windows-tests te draaien.
- Optioneel: **Visual Studio 2022 versie 17.8 of nieuwer** met de workload *.NET-desktopontwikkeling*. Open daarin `NexifyPlayer.sln`.
- Voor de afspeel- en UI-tests: **ffmpeg** (om testmedia te maken) en **PowerShell 7** (`pwsh`).

De NuGet-pakketten, waaronder LibVLC voor x64 en x86, worden bij `dotnet restore` automatisch opgehaald.

## Projecten

| Map | Inhoud | Target framework |
|---|---|---|
| `src/Nexify.Core` | Modellen, wachtrij, formaatdetectie, mapscan | `net8.0` |
| `src/Nexify.Infrastructure` | Instellingen, recente bestanden, logging, lokalisatie | `net8.0` |
| `src/Nexify.Presentation` | Viewmodels (zonder WPF) | `net8.0` |
| `src/Nexify.Playback` | Afspeelengine op LibVLCSharp | `net8.0-windows10.0.19041.0` |
| `src/Nexify.App` | WPF-app, levert `NexifyPlayer.exe` | `net8.0-windows10.0.19041.0` |
| `tests/…` | Testprojecten, zie [TESTING.md](TESTING.md) | |

## Bouwen

```powershell
dotnet restore NexifyPlayer.sln
dotnet build NexifyPlayer.sln -c Release --no-restore
```

De build hoort te eindigen met `0 Warning(s)` en `0 Error(s)`.

Na de build staat de app in `src\Nexify.App\bin\Release\net8.0-windows10.0.19041.0\NexifyPlayer.exe`. Die map bevat LibVLC voor zowel x64 als x86 en vereist dat de .NET 8 Desktop Runtime op de pc staat. Voor een losse map die je kunt verspreiden gebruik je `dotnet publish` (zie hieronder).

## Testen

Kort (alle details in [TESTING.md](TESTING.md)):

```powershell
dotnet test tests/Nexify.Core.Tests -c Release --no-build
dotnet test tests/Nexify.Infrastructure.Tests -c Release --no-build
dotnet test tests/Nexify.Presentation.Tests -c Release --no-build
```

## Testmedia maken

De afspeeltests en de UI-tests hebben korte mediabestanden nodig. Die staan niet in de repository; je maakt ze met ffmpeg:

```powershell
pwsh tests/media/generate-test-media.ps1 -OutDir "$env:TEMP\nexify-media"
$env:NEXIFY_TEST_MEDIA = "$env:TEMP\nexify-media"
```

Het script zoekt `ffmpeg` op het `PATH` en anders in `C:\ProgramData\chocolatey\bin\ffmpeg.exe`. Een ander pad geef je mee met `-Ffmpeg <pad>`.

Voor de schermafbeeldingen van de speler is er een tweede set met langere bestanden en metadata:

```powershell
pwsh tests/media/generate-showcase-media.ps1 -OutDir "$env:TEMP\nexify-showcase"
$env:NEXIFY_SHOWCASE_MEDIA = "$env:TEMP\nexify-showcase"
```

Dit script gebruikt standaard `ffmpeg` van het `PATH`; ook hier kun je `-Ffmpeg <pad>` meegeven.

In CI wordt ffmpeg geïnstalleerd met `choco install ffmpeg -y --no-progress`.

## Publiceren

Een publicatie is *self-contained* (.NET hoeft niet op de pc te staan), gebruikt ReadyToRun voor een snellere start en bevat alleen de LibVLC-versie die bij de architectuur past:

```powershell
# 64-bits
dotnet publish src/Nexify.App/Nexify.App.csproj -c Release -r win-x64 --self-contained -p:PublishReadyToRun=true -p:VlcWindowsX86Enabled=false -o out/x64

# 32-bits
dotnet publish src/Nexify.App/Nexify.App.csproj -c Release -r win-x86 --self-contained -p:PublishReadyToRun=true -p:VlcWindowsX64Enabled=false -o out/x86
```

Elke map in `out` bevat onder meer:

- `NexifyPlayer.exe`;
- `Languages\en.json` en `Languages\nl.json`;
- `libvlc\win-x64\` of `libvlc\win-x86\` (alleen de eigen architectuur);
- `Licenses\` met de lettertypelicenties;
- `THIRD-PARTY-NOTICES.txt` met het overzicht van licenties van derden.

De map is meteen bruikbaar: kopieer hem naar een andere pc en start `NexifyPlayer.exe`. Een installer is er nog niet; die volgt in deelproject 8.

## Bouwen op Linux

Alle projecten hebben `EnableWindowsTargeting=true`, zodat de hele solution ook op Linux compileert. Op Linux kun je:

```bash
dotnet build NexifyPlayer.sln -c Release
dotnet test tests/Nexify.Core.Tests -c Release --no-build
dotnet test tests/Nexify.Infrastructure.Tests -c Release --no-build
dotnet test tests/Nexify.Presentation.Tests -c Release --no-build
```

De app starten, publiceren voor gebruik en de Windows-tests (afspelen, UI) kan alleen op Windows. Zie [TESTING.md](TESTING.md) voor wat er gebeurt als je op Linux de hele solution test.

## CI (GitHub Actions)

De workflow `build` draait op `windows-latest` bij elke push naar een branch van de repository, en bij pull requests vanuit een fork. Een nieuwere push naar dezelfde branch annuleert een run die nog bezig is, behalve op `main`: daar houdt elke commit zijn eigen run en artefacten. De stappen:

1. `dotnet restore` en `dotnet build -c Release`.
2. Unittests van Core, Infrastructure en Presentation, plus de WPF-thematests (`ThemeResourcesTests`).
3. ffmpeg installeren en beide sets testmedia maken (`NEXIFY_TEST_MEDIA`, `NEXIFY_SHOWCASE_MEDIA`).
4. Schermafbeeldingen van de app maken (`ShellScreenshotTests`, met `NEXIFY_SCREENSHOT_DIR`) en uploaden.
5. Afspeel-integratietests met echte LibVLC (`Nexify.Playback.Tests`).
6. Publiceren voor win-x64 en win-x86 met de commando's hierboven, en controleren dat elke map `NexifyPlayer.exe`, de taalbestanden en alleen de eigen LibVLC bevat.
7. UI-smoketests tegen de gepubliceerde x64-versie (`SmokeTests`, met `NEXIFY_APP_EXE`).
8. Artefacten uploaden.

| Artefact | Inhoud |
|---|---|
| `NexifyPlayer-win-x64` | Publicatie voor 64-bits Windows (`out/x64`) |
| `NexifyPlayer-win-x86` | Publicatie voor 32-bits Windows (`out/x86`) |
| `screenshots` | Schermafbeeldingen uit de UI-tests |
| `test-results` | Testresultaten als `.trx`-bestanden |

Hoe je een artefact downloadt en start, staat in de [README](../README.md#downloaden).

## Versienummer

Het versienummer staat in `Directory.Build.props` (nu `0.1.0`) en is te zien in de app onder *Instellingen* → *Over Nexify Player*.
