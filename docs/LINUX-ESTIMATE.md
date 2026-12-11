# Crash Doctor on Linux: estimate (11 Dec 2026)

Research only. No code was changed, nothing was built. Asked for by two Nexus users (Mas7erRoshi 27 Nov, Jax843
10 Dec). the author has no Linux PC, and on Linux the game nearly always runs through Steam Proton.

Code read: `src\CrashDoctor.csproj`, `src\Program.cs`, `src\MainForm.cs`, all of `src\Engine\` (about 9,900 lines),
`ui\index.html`, `build.ps1`, `tools\run-fixtures.py`.

---

## Short answer: two routes

| | **A. FAST: "run the Windows exe in the game's Proton prefix, headless"** | **B. GOOD: native Linux build, "browser mode"** |
|---|---|---|
| What the player gets | A command that runs a full scan and writes the usual HTML report. They open it in their own browser. It is the full Crash Doctor page, read-only (no buttons that change anything). | A real Linux app. It runs a small local server and opens the same page in the system browser, with every button working. |
| Agent time | A0 (guide only): 1-2 h. A1 (guide + small Proton-aware changes to the Windows exe): 5-7 h | 35-45 h (about 5-6 working days of agent sessions) |
| Test rounds | 1 CI/Wine round by the agent, then 1-2 volunteer rounds | 2 fixture/CI rounds, 2 WSL rounds with the author (how the page looks), 3 or more volunteer rounds with real crashes |
| Calendar time | About 1 week, mostly waiting for a volunteer | 3-5 weeks, mostly waiting for volunteers |
| Can't do | No buttons: no Find it, no fixes, no graphics profiles, no live VRAM recorder, no driver events. Finding the game automatically may fail (A1 fixes that). | Driver events and VRAM recorder are off at first. Linux equivalents can come later. |

**Do A1 first, then B.** A1 is not wasted work. Its three changes (finding Steam libraries on Linux, the Proton
prefix layout, removing `/home/<name>` from reports) are the same code B needs, just reached through `Z:\` instead
of `/`. A1's first volunteer reports also give B its first real Proton fixture, which B can't be built safely
without. Section 6 has the details.

---

## 1. Every Windows-only dependency (file:line)

### Window and page host
| Where | What | On Linux |
|---|---|---|
| `src\CrashDoctor.csproj:5-6` | `net8.0-windows`, `UseWindowsForms` | Needs a second target, or splitting into an engine library (`net8.0`) plus hosts |
| `src\CrashDoctor.csproj:33` | `Microsoft.Web.WebView2` package | Windows only. Under Wine, unreliable (section 2) |
| `src\MainForm.cs:4-5, 11, 47-53` | WebView2 control, `CoreWebView2Environment`, virtual host `app.crashdoctor` mapped to `ui\` | Replaced by the host's own way to serve `ui\` |
| `src\MainForm.cs:76-77, 83` | `PostWebMessageAsJson` / `WebMessageReceived`: the whole page-to-app bridge | Same JSON messages over a different pipe |
| `ui\index.html:1464, 1608, 1653, 1693, 1694, 1702, 1724, 1770, 1882, 1883` | the 10 `chrome.webview.postMessage` call sites (plus the listener) | Replace with one `host.send()` shim |
| `src\MainForm.cs` (23 `case` branches in `OnMessage`) | Command handling lives in the WinForms form | Move into a shared, platform-neutral router (the key step against drift) |
| `src\MainForm.cs:65, 68, 200, 208, 211, 217, 312, 326, 368, 393, 426-451, 497, 541` | 13+ `MessageBox.Show` confirmations (apply profile, Find it, clear history, install ...) | Must become confirmations inside the page. This is a safety rule: every write has to be confirmed |
| `src\MainForm.cs:310` | `FolderBrowserDialog` (pick game folder) | A path box in the page, or a server-side folder list |
| `src\MainForm.cs:330` | `SaveFileDialog` (save report) | A browser download (Blob) |
| `src\MainForm.cs:234-250` | `dwmapi.dll` P/Invoke: dark title bar / caption colour | Off (the browser draws its own frame) |
| `src\MainForm.cs:348, 377, 384` | `explorer.exe /select,` | `xdg-open <folder>` (can't select a file; opens the folder) |
| `src\MainForm.cs:460` | `Clipboard.SetText` (WinForms) | Use `navigator.clipboard` in the page |
| `src\MainForm.cs:21` | `System.Windows.Forms.Timer` for the VRAM recorder | A normal timer (the recorder itself is off, see below) |
| `src\MainForm.cs:539-551` | `InstallAsync`: downloads `vc_redist`/WebView2 `.exe` and runs it | Off on Linux |
| `src\MainForm.cs:554-555` | `Process.Start(UseShellExecute)` for URLs | Works in .NET on Linux (calls `xdg-open`) |

### Registry
| Where | What | On Linux |
|---|---|---|
| `src\Engine\GameLocator.cs:4, 254` | GOG install path, `HKLM/HKCU\SOFTWARE\GOG.com\Games\1423049311` | Heroic/Lutris config files instead (later) |
| `src\Engine\GameLocator.cs:260-261` | Steam path, `HKCU\Software\Valve\Steam` | `~/.steam/steam`, `~/.local/share/Steam`, Flatpak path (section 3) |
| `src\Engine\Collectors.cs:6, 451` | VRAM size from the display class key (`HardwareInformation.qwMemorySize`) | `/sys/class/drm/card*/device/mem_info_vram_total` (AMD), `nvidia-smi` (NVIDIA), or off |
| `src\Engine\Requirements.cs:2, 92-100` | WebView2 version (EdgeUpdate key), VC++ 2015-22 x64 runtime key | Off (Proton brings its own VC runtime; there is no WebView2) |

### Windows Event Log (driver events)
| Where | What | On Linux |
|---|---|---|
| `src\CrashDoctor.csproj:35` | `System.Diagnostics.EventLog` package | Windows only |
| `src\Engine\Collectors.cs:116, 333-358` | `EventLogReader`: nvlddmkm, amdkmdag, TDR 4101, Kernel-Power 41, Application Error 1000 for Cyberpunk2077 | Off at first. Later: `journalctl -k` for `NVRM: Xid` and `amdgpu ... ring timeout`. That is a new rule set, not a port |

### WMI
| Where | What | On Linux |
|---|---|---|
| `src\CrashDoctor.csproj:34` | `System.Management` | Windows only |
| `src\Engine\Collectors.cs:3, 387-400` | OS name, machine model, RAM, laptop flag, GPU name/driver/date/VRAM | `/etc/os-release`, `/proc/meminfo`, `/sys/class/dmi/id/product_name`, `/sys/class/drm` + `/sys/module/nvidia/version` or `/sys/module/amdgpu` |

### P/Invoke (other than dwmapi above)
| Where | What | On Linux |
|---|---|---|
| `src\Engine\Lang.cs:182-200` | `kernel32 GetUserPreferredUILanguages` (display language) | `LANG` / `LC_MESSAGES` environment variables |
| `src\Engine\VramMonitor.cs:87-143` | DXGI COM (`dxgi.dll CreateDXGIFactory1`) for the card list | Off at first |
| `src\Engine\VramMonitor.cs:163-167, 194+` | PDH GPU counters (per-process dedicated VRAM) for the recorder and `--vram-probe` | Off at first. Later: `nvidia-smi --query-compute-apps` or AMD `fdinfo`. Under Proton the game is a Wine process, so matching a PID is harder |

### Minidump
`src\Engine\MiniDump.cs` is a **pure managed reader** (header, module list, exception record). No dbghelp. It ports
as is, **if** the game writes `Cyberpunk2077.dmp` under Proton at all (not confirmed: section 2).

### Windows paths
| Where | What | On Linux |
|---|---|---|
| `src\Engine\GameLocator.cs:139-157` (`GamePaths`) | `LocalApplicationData`, `ApplicationData`, `UserProfile\Saved Games`, `PUBLIC\mod.io` | All have to point **inside the Proton prefix** (`.../compatdata/1091500/pfx/drive_c/users/steamuser/...`), not at the Linux home. This one class is the switch. `CRASHDOCTOR_TEST_ROOT` already shows the pattern |
| `src\Engine\Rules.cs:142` | Saves path built directly from `UserProfile` (skips `GamePaths.SavedGames`) | Must use `GamePaths.SavedGames`. A small bug even on Windows under a test root |
| `src\Engine\GameLocator.cs:238` | Epic manifests in `CommonApplicationData` | Heroic (later) |
| `src\Engine\GameLocator.cs:275-278` | `DriveInfo` fixed-drive guesses (`Games\Cyberpunk 2077` ...) | Drop, or guess `~/Games` |
| `src\Engine\ModOrganizer.cs:121-122` | Global MO2 instances in `%LOCALAPPDATA%\ModOrganizer` | In the prefix where MO2 runs (often not the game's prefix) |
| `src\Engine\Requirements.cs:83` | `C:\Program Files (x86)\Steam\...` DSX check | Off |
| about 95 string literals with backslashes across `src\Engine\*.cs` (80 `@"..\.."` + 15 `"..\\.."`), e.g. `GameLocator.cs:24-26` `RelBin = @"bin\x64"`, `GameUpdate.cs:205`, `Requirements.cs:34` `@"engine\tools\scc.exe"`, `Settle.cs:85` | On Linux, `\` is part of a file name, so `Path.Combine(dir, @"bin\x64")` finds nothing | Send them all through one helper (`Rel("bin/x64")`), or normalise in `GamePaths.Find/Dirs/FilesIn` |
| case sensitivity (whole engine) | Windows paths ignore letter case; Linux ones don't. Wine/Proton also ignores case, so a mod installed as `R6\Scripts` works in the game but a native scan won't see it | Needs a case-insensitive resolver in `GamePaths`. **This is the biggest hidden risk in B** |
| Paths read out of logs (`Collectors.cs:325`, `CrashReports.cs:103`, `Clues.cs:54`) | Logs written under Proton contain `Z:\home\...` or `C:\users\steamuser\...` | Translate `Z:` to `/` and `C:` to `<pfx>/drive_c` before `File.Exists` |
| `src\Engine\HtmlExporter.cs:69-81` `ScrubPaths` | Removes `C:\Users\<name>` only | **Privacy:** under Proton the report contains `Z:\home\<name>\...` (and natively `/home/<name>/...`). The Linux user name would go out in every report people post. Must be fixed **before any Linux route ships, including A** |

### How the game is found (GameLocator.cs)
`Locate()` (`GameLocator.cs:206`): saved `config.json` path, then the Steam registry and `libraryfolders.vdf`
(`:257-268`), then GOG registry (`:233-236`, `:252-255`), Epic manifests (`:238-245`), then fixed-drive guesses
(`:275-278`). `IsGameDir` checks `bin\x64\Cyberpunk2077.exe` (`:214`). On Linux the `.exe` still exists
(Proton runs the Windows build), so the check stays; only the search places change.

### Process checks
`GameLocator.cs:285`, `GraphicsProfiles.cs:337`, `VramMonitor.cs:272`, `ModOrganizer.cs:159`, `Program.cs` (`--vram-probe`):
`Process.GetProcessesByName("Cyberpunk2077")`. On Linux .NET matches the kernel's process name, which Wine shows as
`Cyberpunk2077.e` (cut to 15 characters) or `wine64-preloader`, so this returns **nothing while the game runs**.
That matters for safety: graphics profiles refuse to apply while the game runs, and that check would silently
pass. Linux needs a `/proc/*/cmdline` scan for `Cyberpunk2077.exe`.

### Launcher
`src\Engine\Launcher.cs:34` `steam://rungameid/1091500` works through `xdg-open`. `:38` starting `Cyberpunk2077.exe`
directly doesn't (Steam only, or off).

### Updater
`src\Engine\Updates.cs`: one HTTPS GET of `version.json` and a link to the release page. **Portable as is.** The
Linux build needs its own download link in `version.json` notes (or a second `urlLinux` field; older Windows builds
ignore unknown fields).

### Installer and packaging
`build.ps1:13`: `dotnet publish -r win-x64 --self-contained -p:PublishSingleFile=true`, then copies `ui\`, `fixes\`,
`knowledge\` and `*.dll` (WebView2Loader) and zips them. Linux: the same with `-r linux-x64`, packed as a `.tar.gz`
with a small launcher script and a `.desktop` file. No root needed, no installer. `build.ps1` can stay PowerShell
(`dotnet` cross-publishes to linux-x64 from Windows), so the author builds both zips on his PC.
`src\app.manifest` and `app.ico` are Windows only and harmless.

---

## 2. Cheapest path: the Windows exe under Proton/Wine

### WebView2 under Wine/Proton (as of late 2026)
Not reliable. The WebView2 runtime has to be **installed into the prefix**. Several reports say it won't install
under stock Proton 9/10. Others get it working with GE-Proton/Bottles plus a Windows-version override for
`msedgewebview2.exe`. A WineHQ bug about WebView2 failing with "Windows 8.1 or newer" was still being discussed in
early 2026. Installing a browser runtime into the **game's** prefix also changes the player's game setup, and Crash
Doctor's rules are against doing that quietly. **So a guide to "run the window under Proton" is not realistic.** It
would turn into a support burden of prefix tweaks that the author can't reproduce.

### What does work without WebView2: headless mode
The exe already has a full headless scan (`Program.cs`, `--json` / `--html` / `--game`). It never creates a window
or touches WebView2. The HTML it writes is the **same `index.html` with the data built in**, so the player gets the
full Diagnosis page in Firefox/Chrome on Linux, read-only. A .NET 8 self-contained console run under Wine is
ordinary ground. The only unknown is that `CrashDoctor.exe` is a WinExe (GUI subsystem), so console text may not
show in the terminal. The written file doesn't depend on that.

The command (with `protontricks`, which is on the Steam Deck through Discover/Flatpak):
```
protontricks-launch --appid 1091500 CrashDoctor.exe --html ~/crashdoctor-report.html --game "Z:\home\<you>\.local\share\Steam\steamapps\common\Cyberpunk 2077"
```
`--appid 1091500` is the important part. It runs the exe **inside the game's own prefix**, so `%LOCALAPPDATA%`,
`Saved Games` and the crash reports all resolve to the game's files. Adding Crash Doctor to Steam as a "non-Steam
game" gives it a **separate** prefix, so it would find no crashes at all and say "healthy". The guide has to
warn about that.

### What would still break under Wine (and A1 fixes)
- **Finding the game.** Inside the prefix, `HKCU\Software\Valve\Steam` points at Proton's stub Steam
  (`C:\Program Files (x86)\Steam`), not the real libraries, so `Locate()` usually fails. A0 needs `--game`. A1: when
  running under Wine (registry key `HKCU\Software\Wine` exists), also read
  `Z:\home\*\.steam\steam\steamapps\libraryfolders.vdf`, `Z:\home\*\.local\share\Steam\...` and the Flatpak path.
- **Driver events.** Wine's `wevtapi` has no real logs. `EventLogReader` throws, and `Collectors.cs:356` catches it
  and adds a "could not read the event log" warning. Harmless but alarming. A1 should replace it with one "not
  available under Proton/Wine" line.
- **WMI** (`Collectors.cs:387-400`): Wine's `wbemprox` answers `Win32_OperatingSystem` / `Win32_VideoController`
  with Wine's own values ("Windows 10", a generic driver version). The report might quote a fake driver
  version, so A1 should mark system info as "under Proton" and not compare driver versions.
- **Privacy:** the `Z:\home\<name>` paths described above. **Fix this before publishing even the A0 guide**, or tell
  players to check the report before posting it. A1 fixes it properly in `ScrubPaths`.
- **VRAM recorder, profiles, Find it, fixes:** only exist in the window, so they are not part of A.

### Where things live under Proton (Steam)
| What | Path | Status |
|---|---|---|
| Steam root | `~/.local/share/Steam` (also `~/.steam/steam` symlink). Flatpak Steam: `~/.var/app/com.valvesoftware.Steam/.local/share/Steam`. Steam Deck SD card: `/run/media/<card>/steamapps` (listed in `libraryfolders.vdf`) | known layout |
| Game | `<library>/steamapps/common/Cyberpunk 2077` (from `appmanifest_1091500.acf` `installdir`) | known; same as Windows |
| Prefix | `<library>/steamapps/compatdata/1091500/pfx` (the compatdata of the library the game is in) | known |
| Settings | `pfx/drive_c/users/steamuser/AppData/Local/CD Projekt Red/Cyberpunk 2077/UserSettings.json` | confirmed by ProtonDB user reports |
| Crash reports | `pfx/drive_c/users/steamuser/AppData/Local/REDEngine/ReportQueue/Cyberpunk2077-<date>.../` (and `CrashReporter.log` beside it) | **expected, NOT confirmed.** Whether the RED crash reporter runs and writes a `.dmp` under Proton is the first thing to ask a volunteer |
| Saves | `pfx/drive_c/users/steamuser/Saved Games/CD Projekt Red/Cyberpunk 2077` | widely reported, confirm with volunteer |
| Mod logs (RED4ext, CET, redscript, ArchiveXL, ACR reports) | inside the game folder, same places as Windows | known; these are where most diagnoses come from, so most rules keep working |
| Wine drives | `Z:` = Linux `/`, `C:` = `pfx/drive_c` | known |
| GOG/Epic via Heroic | game usually `~/Games/Heroic/Cyberpunk 2077`, prefix `~/Games/Heroic/Prefixes/default/<name>`, config `~/.config/heroic/GamesConfig/<id>.json` (`winePrefix`) | less certain; later |

---

## 3. Native Linux: which host keeps the HTML/JS front end

The front end is one file (`ui\index.html`, about 2,000 lines) plus `ui\lang\`. It talks to the app through 10
`chrome.webview.postMessage` calls and one message listener. Whichever host is chosen, the page change is the same:
a 15-line `host` shim that picks WebView2 or the new pipe.

| Option | How | Effort | Linux risk |
|---|---|---|---|
| **Local server + system browser** ("browser mode") | `HttpListener` (managed on Linux in .NET 8) serves `ui\` on `127.0.0.1:<random port>`, with a WebSocket or `fetch`+SSE bridge and a random token in the URL. `xdg-open` the URL. App exits when the page closes (heartbeat). | **Medium (8-12 h for the host)** | **Lowest.** No native libraries, so it works on Steam Deck (read-only system, no webkit installed) and every distro. Must check the token and `Host` header so other websites can't call it. It's a browser tab, not an app window |
| Photino.NET | Native window: WebView2 on Windows, WebKitGTK on Linux. API very close to WebView2 (`SendWebMessage`/`ReceiveWebMessage`, custom scheme for `ui\`) | Medium (6-10 h) | **High.** Needs `libwebkit2gtk` on the system. Official Photino.Native still builds against webkit2gtk-4.0, which newer distros dropped (the PhotinoX fork uses 4.1). Steam Deck doesn't ship it and its system is read-only. The "missing library" support reports would land on the author |
| Avalonia + webview | Avalonia window with a webview control | High | The good Linux webview is in Avalonia's paid tier. **Out (no paid services)** |
| Electron-style shell | Electron/Tauri front plus the .NET engine as a sidecar process | High (two runtimes, IPC, about 150 MB) | Medium. Too heavy for one tool |

**Pick: browser mode.** It also runs on Windows (useful for testing and as a fallback when WebView2 fails, which
has happened, see `MainForm.cs:61` caniscanem). Photino can be added later as an optional "app window" wrapper over
the same bridge if players ask.

### Engine features on Linux (first native version)
**Ported (reads files, needs only the path layer):** crash reports + minidump reader, CrashReporter.log, RED4ext / CET /
redscript / ArchiveXL / TweakXL logs, ACR reports, mod inventory, MO2 (when the instance is reachable), mod.io
(path inside prefix), Nexus Mods App (game folder), clues/rules/knowledge/fixes catalogue, history and crash
archive, Find it, Bisect, settle, saves (MoxSave), graphics profiles (`UserSettings.json` in the prefix), log
cleaner, updater, HTML export, language files.

**Need a Linux version:** game/Steam/prefix finding, `GamePaths` roots, system info (os-release, meminfo, sysfs GPU),
display language, "is the game running" (`/proc`), open folder (`xdg-open`), clipboard (page side),
confirmations and the folder/save dialogs (in the page), launcher (`steam://` only), path scrub (`/home/<name>`),
Windows-path-in-log translation, case-insensitive lookup.

**Off on Linux (say so on the page):** Windows event log driver events, VRAM recorder and `--vram-probe` (DXGI/PDH),
registry VRAM fallback, WebView2 and VC++ requirement checks and their installers, title-bar theming, Vortex
install history (Vortex doesn't run on Linux), Epic/GOG registry finding (replaced later by Heroic). Later
add-ons, each 3-6 h: `journalctl -k` GPU driver events (NVIDIA Xid, amdgpu timeouts) and a VRAM recorder through
`nvidia-smi`/amdgpu sysfs.

---

## 4. Testing without a Linux PC

- **GitHub Actions (ubuntu-latest), free for a public repo, no new sign-up.** Build the `net8.0` engine and run the
  fixture scans headless on Linux with `CRASHDOCTOR_TEST_ROOT`. The `make-*.py` fixture builders are plain Python and
  run there as is. The rule stays the same: every rule fires on the rules fixture, none on fresh/healthy. A second
  job can install `wine64` and run the **Windows** exe headless against the same fixtures, which tests route A
  before any volunteer sees it. This catches backslash/case bugs at once if one fixture is built with mixed-case
  mod folders. Pushing the workflow file is the main chat's step.
- **WSL2 + WSLg on the author's Windows 11.** Runs Linux GUI apps (Firefox inside WSL) and lets the author see browser mode on
  real Linux: the page, the confirmations, `xdg-open`. It can't run the game. Fixtures with a fake Proton prefix
  stand in for it. Turning on WSL is a Windows feature change on his PC, so it's the author's decision. Ubuntu from the
  Store is free.
- **Volunteers (Mas7erRoshi, Jax843).** The only way to see real Proton crashes. The first ask is a zip of
  `compatdata/1091500/pfx/drive_c/users/steamuser/AppData/Local/REDEngine/` after a crash, plus the game's `r6/logs`,
  `red4ext/logs` and the CET log. That gives a real Proton fixture and settles whether `.dmp` files are written.
  After that, one run of each test build per round. Their turnaround sets the calendar, not the coding.
- **Not possible here:** Steam Deck behaviour (gaming mode, read-only system) until a volunteer on a Deck tries it.

---

## 5. Estimates

### A0: guide only (no code)
- Agent: 1-2 h (a Nexus article / README section: protontricks command, `--game` with the `Z:\` path, "don't add
  it as a non-Steam game", what the report won't show, **check your report for your user name before posting**).
- Tests: 1 agent round under Wine in CI or WSL, 1 volunteer round.
- Risk: the user-name leak; the game not being found without `--game`; WinExe console output not showing (the
  file is still written).

### A1: guide + small Proton-aware changes to the Windows exe (recommended start)
- Changes: detect Wine; Steam libraries through `Z:\home\*\...`; `ScrubPaths` also removes `Z:\home\<name>` and
  `/home/<name>`; event log and WMI marked "not available under Proton" in place of warnings and fake driver
  numbers; a "Proton" line in the report header; a Proton-prefix fixture (`make-proton-fixture.py`); `Rules.cs:142`
  through `GamePaths.SavedGames`.
- Agent: 5-7 h. Tests: 1 fixture round (no change on Windows fixtures, the Proton fixture finds its crashes), 1 Wine
  CI round, 1-2 volunteer rounds. Ships as a normal Windows release (0.8.4 or 0.9.0): Windows users see no change.
- Risk: low. All changes are behind "running under Wine" or in the scrub, which Windows fixtures cover.

### B: native Linux, browser mode
| Piece | Agent hours |
|---|---|
| Split: engine to `net8.0` library, Windows-only parts behind `OperatingSystem.IsWindows()` / small interfaces; WinForms + WebView2 host stays as is | 6-8 |
| Shared command router: move the 23 `OnMessage` cases out of `MainForm` behind an `IHostUi` (Confirm, PickFolder, SaveFile, OpenFolder, Post) so both hosts run the same code | 4-6 |
| Path layer: about 95 backslash literals, case-insensitive resolver, `Z:`/`C:` to Linux translation of paths in logs | 6-8 |
| Linux finding: Steam native/Flatpak/Deck SD, compatdata prefix, `GamePaths` roots into the prefix (A1's code reused) | 2-3 |
| Linux system info, language, `/proc` game-running check | 3-4 |
| Browser host: static server, WebSocket bridge, token + Host check, heartbeat exit, page-side confirmations replacing 13 `MessageBox`es (copy already exists as `host.*` keys), report download, path box | 8-12 |
| Packaging: `linux-x64` publish in `build.ps1`, `.tar.gz` + launcher script + `.desktop`, `version.json` Linux link | 1-2 |
| CI workflow (Linux build + fixtures, Wine job) | 2 |
| Fixtures: Proton layout with mixed case and `Z:\` paths in logs; `run-fixtures.py` Linux mode | 3-4 |
| **Total** | **35-45 h** |

- Test rounds: 2 fixture/CI rounds (Windows unchanged, Linux same results as Windows on the shared fixtures), 2 WSL
  rounds with the author (page, confirmations), 1 Windows regression round by the author (the router move touches every
  button), 3 or more volunteer rounds with real crashes.
- Risks: (1) case sensitivity and path translation: a missed spot shows as "mod not found" or "no crashes", which
  reads as a wrong diagnosis; (2) the router move can break Windows buttons, so it needs the author's full button pass;
  (3) Proton crash reports might not include a `.dmp` or a ReportQueue at all, which would weaken the strongest
  evidence (known only after the first volunteer zip); (4) the local server must be locked to the token, or
  any website could press "apply profile"; (5) everything depends on two volunteers, and the author can't reproduce
  their bugs himself.

### Does the HTML front end stay shared?
Yes, and it should stay **one file**. Windows (WebView2) and Linux (browser) load the same `ui\index.html` and
`ui\lang\`. The only difference is the `host` shim, which picks the pipe at start-up. The real drift risk is on the
C# side, because today the command handling sits inside `MainForm.cs`. B's router step fixes that: both hosts
become thin shells over one command router, so a new button is written once. The page can hide off-on-Linux
features from a new `platform` field sent with the report. No second copy of anything.

---

## 6. Recommendation

1. **Now: A1 (5-7 h + 1-2 volunteer rounds, about a week).** Linux players get a real report quickly, the
   user-name leak is closed before it happens, and the volunteers send back the first real Proton crash folder.
2. **Then B (35-45 h, 3-5 weeks with volunteer rounds), only once that crash folder confirms what Proton writes.**
   If Proton writes no ReportQueue or dump, B is still worth it (most diagnoses come from mod logs), but the page
   has to say clearly what is missing.
3. Skip Photino/Avalonia/Electron for now. Don't write a "run the window under Proton (WebView2)" guide.

**A to B without waste:** A1's Wine detection becomes B's "which platform" switch. Its Steam-library and prefix code
is the same logic with `/` instead of `Z:\`. Its path scrub and Proton fixture carry over unchanged. The only
A-only work is the guide text, about 1 h. The headless command stays useful after B as the support fallback
("run this and send me the HTML").

Sources: WineHQ bug 58921 (WebView2 and Windows 8.1+ setting,
https://list.winehq.org/archives/list/wine-bugs@list.winehq.org/thread/6KGGMKX5IAC64ZWI457PWA6UIZW7H3RY);
Bottles WebView2 write-up (https://dev.to/lionthehoon/fixing-webview2-issues-in-linux-bottles-how-i-got-it-working-1ab6);
itch.io report that WebView2 fails to install in Proton 9/10 (https://itch.io/post/13480541);
sewnie/wine webview2 notes on Proton's built-in override (https://pkg.go.dev/github.com/sewnie/wine/webview2);
Photino.NET 4.x on NuGet (https://www.nuget.org/packages/Photino.NET/), photino.Native build notes
(https://github.com/tryphotino/photino.Native), PhotinoX fork on WebKitGTK 4.1 (https://packages.nuget.org/packages/PhotinoX);
ProtonDB Cyberpunk 2077 reports giving the prefix and UserSettings.json path (https://protondb.com/app/1091500).
