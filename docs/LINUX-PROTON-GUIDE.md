# Crash Doctor on Linux and Steam Deck (Proton): guide draft

DRAFT for 0.8.4 (route A1 in `docs\LINUX-ESTIMATE.md`). Not published anywhere yet. Nobody on the team has a Linux PC:
this has been tested against made-up Proton installs on Windows (`tools\test-proton.py`) and, once the GitHub Actions
job has run, under Wine on Linux. It has **not** been tried on a real Linux PC or Steam Deck yet. Change the wording
below once a volunteer has run it.

Two texts follow: a short one for the Nexus page (BBCode) and a longer one for the GitHub README (Markdown). They say
the same things.

---

## A. Nexus page (description section, BBCode)

```
[size=4][b]Linux and Steam Deck (Proton) - test, read-only[/b][/size]
Crash Doctor has no Linux version. What does work: running the Windows exe inside the game's own Proton prefix, once, with no window. It reads the game's logs and crash reports and writes the usual report as an HTML file, which you open in your browser.
[b]This is new and has not been tried on a real Linux PC or Steam Deck yet.[/b] If you try it, please tell me in the Posts tab whether it worked.

[b]You need[/b]
[list]
[*]Cyberpunk 2077 from Steam, run with Proton 9.0-4 or newer
[*]protontricks (Steam Deck: Discover > "Protontricks"; most distros have a "protontricks" package)
[*]Crash Doctor's zip, unpacked to a folder in your home, for example ~/CrashDoctor
[/list]
[b]Run it[/b] (Steam Deck: Desktop Mode, then the Konsole app). The game should be closed.
[code]protontricks-launch --appid 1091500 ~/CrashDoctor/CrashDoctor.exe --html ~/crashdoctor-report.html[/code]
Flatpak protontricks (Steam Deck):
[code]flatpak run --command=protontricks-launch com.github.Matoking.protontricks --appid 1091500 ~/CrashDoctor/CrashDoctor.exe --html ~/crashdoctor-report.html[/code]
Then open crashdoctor-report.html from your home folder in Firefox or Chrome. The scan takes up to a minute; the terminal may print nothing at all, which is fine as long as the file appears.

[b]If it says Cyberpunk 2077 was not found[/b], add the game folder:
[code]... --html ~/crashdoctor-report.html --game "/home/YOU/.local/share/Steam/steamapps/common/Cyberpunk 2077"[/code]
[b]Which Proton version[/b]: use Proton 9.0-4 or newer (Proton 10, 11 and Experimental are fine). Proton 8 and Proton 9.0-3 or older stop it at once with "Failed to create CoreCLR, HRESULT: 0x8007046C". If you have to stay on one of those, put this in front of the command:
[code]DOTNET_PELoader_DisableMapping=1 protontricks-launch --appid 1091500 ...[/code]
or, with Flatpak protontricks, right after "flatpak run":
[code]flatpak run --env=DOTNET_PELoader_DisableMapping=1 --command=protontricks-launch ...[/code]
[b]--appid 1091500 matters.[/b] It runs Crash Doctor inside the game's own Proton prefix, where the game keeps its settings and crash reports. Do not add Crash Doctor to Steam as a non-Steam game: that gives it a prefix of its own.

[b]What the Linux report does not have[/b]
[list]
[*]No buttons that change anything: no Find it, no fixes, no graphics profiles, no video memory recorder. The report is read-only.
[*]No graphics driver events and no Windows crash records: Proton has no Windows event log. The report says so where they would be.
[*]No graphics driver version: under Proton, Windows only sees a made-up one, so the report leaves it out.
[/list]
[b]Before you post the report[/b]: your Linux user name is replaced with %USER% in every path (/home/%USER%/...), the same way a Windows account name is. Still look through it once before posting it anywhere.
```

---

## B. GitHub README section (Markdown)

### Linux and Steam Deck (Proton) - test, read-only

Crash Doctor has no Linux build. On Linux the game runs through Steam's Proton, and so can Crash Doctor's Windows exe:
run once inside the **game's own Proton prefix**, without a window, it scans exactly what it scans on Windows and
writes the usual report as an HTML file you open in any browser.

**Status:** new in 0.8.4 and not yet tried on a real Linux PC or Steam Deck. It is tested against made-up Proton
installs (`tools/make-proton-fixture.py`, `tools/test-proton.py`) and under Wine in GitHub Actions
(`.github/workflows/linux-proton.yml`). Reports from real machines are very welcome (Nexus Posts tab or an issue here).

**You need:** Cyberpunk 2077 from Steam run with Proton 9.0-4 or newer; [protontricks](https://github.com/Matoking/protontricks)
(Steam Deck: Discover > Protontricks; most distributions package it); the Crash Doctor zip unpacked to a folder in
your home, e.g. `~/CrashDoctor`.

**Run it** (Steam Deck: Desktop Mode, Konsole), with the game closed:

```sh
protontricks-launch --appid 1091500 ~/CrashDoctor/CrashDoctor.exe --html ~/crashdoctor-report.html
```

Flatpak protontricks (the Steam Deck's):

```sh
flatpak run --command=protontricks-launch com.github.Matoking.protontricks --appid 1091500 \
  ~/CrashDoctor/CrashDoctor.exe --html ~/crashdoctor-report.html
```

Open `~/crashdoctor-report.html` in Firefox or Chrome. The scan can take a minute. The terminal may stay silent (the
exe is a Windows GUI program); the file appearing is what counts. When it does print, the last lines say where the
report went and whether it read the game's Proton prefix.

- **"Cyberpunk 2077 not found"**: add `--game "/path/to/steamapps/common/Cyberpunk 2077"`. Linux paths are fine;
  Crash Doctor turns them into the `Z:\...` paths Wine uses.
- **`Failed to create CoreCLR, HRESULT: 0x8007046C`**: the Proton version is too old. Use Proton 9.0-4 or newer (10, 11
  and Experimental are fine); Proton 8 and Proton 9.0-3 or older have this problem, and so does plain Wine before 9.2
  (Ubuntu 24.04's own `wine` package is 9.0). It is a Wine bug ([56122](https://bugs.winehq.org/show_bug.cgi?id=56122)),
  fixed there since. If you have to stay on an old version, set `DOTNET_PELoader_DisableMapping=1`, which makes .NET
  copy its files into memory instead of mapping them:

  ```sh
  DOTNET_PELoader_DisableMapping=1 protontricks-launch --appid 1091500 ~/CrashDoctor/CrashDoctor.exe --html ~/crashdoctor-report.html
  # Flatpak protontricks: flatpak run --env=DOTNET_PELoader_DisableMapping=1 --command=protontricks-launch ...
  ```

- **Why `--appid 1091500`**: it starts Crash Doctor in the game's prefix
  (`<library>/steamapps/compatdata/1091500/pfx`), where the game keeps `UserSettings.json`, its crash reports
  (`AppData/Local/REDEngine/ReportQueue`) and its saves. Don't add Crash Doctor to Steam as a non-Steam game, which
  gives it a prefix of its own. (0.8.4 tries to read the game's prefix even then, when it finds the game in a Steam
  library, but the protontricks way is the one to use.)
- **Where it looks for the game**: `~/.local/share/Steam`, `~/.steam/steam`, Flatpak Steam
  (`~/.var/app/com.valvesoftware.Steam/...`), Snap Steam, and every library in their `libraryfolders.vdf`
  (SD cards and other drives included).

**What the Linux report leaves out**

- Anything that changes something: Find it, known fixes, graphics profiles and the video memory recorder live in the
  window, which does not run under Proton. The HTML report is read-only.
- Graphics driver events and Windows' own crash records: Proton has no Windows event log. The report says so instead
  of showing an error.
- The graphics driver's version and date: under Proton Windows only sees a made-up one, so the report says "not
  readable under Proton" and the "old driver" check is off. The card's name and memory are real.
- The Microsoft WebView2 and Visual C++ rows in Requirements (the first is only for the window; Proton brings its own
  C++ runtime).

**Privacy:** every path is cleaned before the report is written: the Linux user name becomes `%USER%`
(`/home/%USER%/...`, `Z:\home\%USER%\...`, `/run/media/%USER%/...`), as `C:\Users\<name>` becomes `%USERPROFILE%` on
Windows. Look through the report once before posting it anyway.

**Not supported yet:** GOG or Epic through Heroic or Lutris (the `--game` option may work, untested), and a native Linux
version with buttons (planned once Proton reports from real machines exist).
