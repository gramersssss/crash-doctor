# tools

## make-fixtures.py

Builds synthetic Cyberpunk installs so Crash Doctor can be scanned in isolation, without a second PC and without
being judged against the developer's own crash history.

    python tools/make-fixtures.py C:\temp\fixtures

Two scenarios:

- `fresh` - game installed, never launched, no mods, no logs, no settings
- `healthy` - 12 mods, three sessions that all quit normally, nothing wrong anywhere

Scan one with the machine-data roots redirected, so the real profile is untouched:

    set CRASHDOCTOR_TEST_ROOT=C:\temp\fixtures\healthy
    CrashDoctor.exe --json out.json --html out.html --game C:\temp\fixtures\healthy\game

`CRASHDOCTOR_TEST_ROOT` redirects LocalAppData and AppData together, which is where the crash reports, the game
settings and Crash Doctor's own history live. Without it a pretend game folder is still measured against the real
machine, which is how a "never played" fixture first reported five sessions and named a mod it had never seen.

`CRASHDOCTOR_TIMING=1` prints how long each source and phase took. Useful when a scan crawls on someone else's
machine and there is nothing else to go on.

`CRASHDOCTOR_TEST_SYSTEM=vramgb=8;ramgb=16;driverdate=2023-04-01` replaces what WMI reported about the machine.
`CRASHDOCTOR_TEST_ROOT` is enough for every rule that reads a file, but two of them read the hardware - the card's
size and the driver's date - and no fixture can fake a graphics card. Without this seam those two rules could only
ever be watched firing on a PC that happened to have the wrong card in it. Ignored unless set.

Note that the GUI ignores `--game` and always locates the real install, so a fixture must be scanned through the
command line.

## Testing "play with this profile"

`Launcher.cs` starts the real game, so test it against a stand-in: a fixture whose `game\bin\x64\Cyberpunk2077.exe`
is a copy of `powershell.exe` (it stays open until killed, so the "game" can be seen running and then closed), a
copy of the real `UserSettings.json` under the fixture's LocalAppData, and `config.json` with `GamePath` set to the
fixture game folder so the store reads as manual and the exe is started directly. With `CRASHDOCTOR_TEST_ROOT` set:
`--profile-save "PlayTest"`, `--profile-set "PlayTest" TextureQuality "Low"`, then `--play "PlayTest" --restore`
in the background; kill the stand-in after a few seconds and the command prints "The game has closed. Your previous
settings are back." The fixture's settings file should end byte-identical to the real one. Only kill a
`Cyberpunk2077` process whose path is inside the fixture.

## Testing the update check

The check (`Updates.cs`) is on by default (once per start) and only the window runs it. To watch it work without a release: put a
`version.json` such as `{"version":"0.7.0","url":"https://...","notes":"..."}` in a folder, serve it with
`python -m http.server 8765 --bind 127.0.0.1` from there, set `CRASHDOCTOR_UPDATE_URL=http://127.0.0.1:8765/version.json`
and `CRASHDOCTOR_TEST_ROOT` to a fixture whose `AppData\CrashDoctor\config.json` has `"CheckForUpdates": true`, and
start the window. Within a minute the fixture's config.json carries `LatestVersion` and the window shows the notice.
Write that config with Python, not PowerShell's ConvertTo-Json, which turns the dates into `/Date(...)/` strings the
app cannot read and then rewrites the file without your flag.

## make-twobuild-fixture.py

    python tools/make-twobuild-fixture.py C:\temp\fixtures

Copies two real crash reports and rewrites the faulting module's VS_FIXEDFILEINFO in one of them, producing the
same faulting offset recorded under two different game builds. That is the case build-keyed signatures exist for,
and it is the one case a single machine's crash history cannot produce on its own: an install only ever crashes on
the build it is running. Scan it the same way and both offsets should appear as two separate groups, each saying
why.

## make-rules-fixture.py

    python tools/make-rules-fixture.py C:\temp\fixtures
    set CRASHDOCTOR_TEST_ROOT=C:\temp\fixtures\broken
    set OneDrive=C:\temp\fixtures\broken\OneDrive
    CrashDoctor.exe --json out.json --game C:\temp\fixtures\broken\game

Builds an install that deliberately trips every rule in src/Engine/Rules.cs. A rule that has never been seen to
fire is not a rule, it is a hope, and real crash data cannot produce these on demand - the whole point of them is
that they go wrong on other people's machines. What it manufactures:

- an upscaler enabler sitting beside the game, and two archives that downloaded as nothing
- saves inside a synced folder (the scan is run with OneDrive pointed at the fixture)
- three copies of real crash reports, each doctored for one rule: a module renamed to a capture hook, an exception
  code rewritten to a stack overflow, and the engine's own out-of-memory flag flipped on in the telemetry
- three RED4ext logs for sessions that each die about a minute in, one of which also names a native plugin the
  loader refused, and an ArchiveXL log with a failing world-sector patch and a missing resource
- a redscript log with one script that does not compile and one method two mods both replace, plus a mod still hooking the
  no-argument `UpdateAvailableItems` that game 2.5 changed (ScriptsWrittenForTheOldInventoryFilters)
- a CET mod log with twenty-one identical errors, and one script bundled byte-for-byte by two mods
- graphics settings with frame generation, ray tracing and path tracing all on
- a Vortex deployment manifest listing five files, three of which are not on disk
- a video memory recording (the CSV `VramMonitor.cs` writes while the game runs) for the newest of the three
  sessions, climbing to 97 % of an 8006 MB card over two and a half minutes
- for "what changed since your last clean session" (`Changes.cs`): a fourth session, four days back, that quit
  through the menu with ArchiveXL 1.27.1, and a `AppData\Vortex\vortex.log` recording an install and a deployment
  the day after it. Every crash should then list three things: the install, the deployment, and the ArchiveXL
  version change 1.27.1 to 1.27.2

`CrashDoctor.exe --vram-probe` prints the graphics adapters DXGI reports and one reading of the Windows GPU memory
counters, the way the recorder takes it. It is the thing to ask someone with an AMD or Intel card to run and paste,
because it says which adapter was picked and how big it is without anyone having to play first.

The crash reports are copied from the real machine rather than generated, because a minidump is not worth writing
by hand and because the rest of the report staying real is what makes the fixture honest.

Every rule should fire here and none of them should fire against a healthy install or the `healthy` fixture. The
fixture is self-sufficient on purpose: several of these conditions happen to be true on the author's own machine
too, and verification that leans on that quietly stops covering them the day they get fixed.

## make-icon.py

    python tools/make-icon.py            # writes src/app.ico
    python tools/make-icon.py --sheet    # every palette side by side, writes nothing

Draws `src/app.ico`, which `<ApplicationIcon>` embeds in the exe. The mark is a vital-signs trace that runs flat,
spikes once and carries on, on a tile with its top-right corner cut away. The shipped palette is the game's own -
Night City yellow tile, black trace, hot-red spike - chosen by the author on 14 Sep so the icon matches the game; the
original grey Instrument version and two dark ones (pause-menu yellow, terminal cyan) are kept as alternatives in
`PALETTES`. No game art, logo or typeface is used.

Nine sizes are drawn separately rather than resized from one, because the detailed trace turns to mush at 16 px;
below 48 px a simplified trace with a heavier stroke is used instead. It also writes `test/icon-sheet.png` (not
committed), which shows every size on light and dark backgrounds. Judge the 16 px one there before committing -
that is the size Explorer and the taskbar actually use.

The icon was a generated placeholder with no source for the first eleven commits. This file is that source now;
change the geometry here, never the .ico.

## make-header.py

    python tools/make-header.py docs/screenshots/01-diagnosis-vram.png docs/screenshots/00-header.png

Composes the Nexus page header (1300x372) with PIL: the app icon from `src/app.ico`, "Crash Doctor" and the
tagline in the Neon theme's colours and the app's own fonts (Bahnschrift, Segoe UI, Consolas), a cut-corner crop
of the real diagnosis card from the first gallery screenshot, and the icon's vital-signs trace along the foot. No
generated imagery anywhere in it, at the author's request. Re-run it after re-rendering the screenshots.

## make-screenshots.py

    CrashDoctor.exe --json out.json --html report.html
    python tools/make-screenshots.py report.html docs/screenshots [--size 1920x1080] [--theme pause]

Defaults are what Nexus asks for in a gallery image (1920x1080) in the app's default theme, Neon (stored id
`pause`). Two flags change that. Ten views are rendered; the what-changed shot scrolls its panel into view.
`--run-all-compositor-stages-before-draw` is what makes the page's fade-in finish before the capture - without it
the main panel came out empty - and the script waits for each PNG because Edge returns before writing it.

Renders the Nexus screenshots from a saved report with headless Edge: one image per view, all the same size and
zoom, reproducible after a UI change. Photographing the window by hand gives eight slightly different pictures and
has to be redone from scratch every time the layout moves.

A saved report hides the Scan button and replaces the rail footer with a "saved copy" notice. The harness puts
both back, because the screenshots are of the app, not of a saved file. That is the only thing it changes - there
is no invented data anywhere in them.

The three diagnosis shots name a session id, because the newest crash on a machine is whatever happened last and
is rarely the one worth showing. Those ids are in the report; update them when the report changes.

Re-rendering writes all eight files even when nothing has changed, because the header carries the time of the
scan. Check `git diff` before committing them: if the only difference is a few pixels in the "Last scan" chip,
revert them rather than committing eight new binaries.

## test-profiles.py

    python tools/test-profiles.py <scratch folder>

End-to-end test of graphics profiles: save, edit, reject invalid values, apply, apply again, undo twice back to a
byte-identical file, and a refused third undo. It runs against a copy of this machine's real UserSettings.json in
`<scratch folder>/profile-sandbox`, with `CRASHDOCTOR_TEST_ROOT` pointed there, and its last check hashes the real
file before and after - it fails if the real one changed at all.

It needs a real settings file because the fixtures' ones are simplified stand-ins in an older shape that the profile
code does not read. So it only runs on a PC where the game has been launched at least once.

What it cannot test from the command line: the refusal to apply while Cyberpunk 2077 is running (the check is a
process lookup; start the game and click Apply to see it), and the native confirmation dialogs in the window.

## make-mo2-fixture.py

    python tools/make-mo2-fixture.py C:\temp\fixtures
    set CRASHDOCTOR_TEST_ROOT=C:\temp\fixtures\mo2
    CrashDoctor.exe --json out.json --game C:\temp\fixtures\mo2\game

A Mod Organizer 2 install (lynsis, Sep 2026): the game folder holds only the exe; the mods live in a global MO2
instance whose `base_directory` points elsewhere, with Root Builder's `Root` folder for RED4ext, loose archives in one
mod, a separator, an unmanaged DLC line, a disabled mod, an enabled mod with no folder, one mod whose script another
hides, a `.mohidden` file, and three clean sessions whose logs exist only in MO2's overwrite folder. A second instance
for another game must be ignored. Expected: manager "Mod Organizer 2", 8 mods (7 enabled), 3 clean sessions, RED4ext,
CET and ArchiveXL found, and the two MO2 rules (Mo2EnabledModsMissing, Mo2HiddenCode) in Health. Instance discovery
looks only at the test root while `CRASHDOCTOR_TEST_ROOT` is set (no registry, no running MO2, no drive scan).

## make-acr-fixture.py

    python tools/make-acr-fixture.py C:\temp\fixtures
    set CRASHDOCTOR_TEST_ROOT=C:\temp\fixtures\acr

Copies four real crashes - the engine's crash report folder and Advanced Crash Reporter's report for each - from this
PC (read only) and writes a session log around each: two watchdog freezes (CET on a blocked worker after three stall
reports; Steam's overlay on the main thread), one native fault in game code, and one report doctored so a mod's own
native code is on the faulting thread. Expected: two "froze" sessions, one "crashed inside the native code of
TrainerBridge", the function names in the evidence and the crash groups, and Advanced Crash Reporter "installed" in
Requirements. Needs ACR's reports on this PC (`<game>\bin\x64\plugins\AdvancedCrashReporter\reports`).

## make-update-fixture.py

    python tools/make-update-fixture.py C:\temp\fixtures
    set CRASHDOCTOR_TEST_ROOT=C:\temp\fixtures\updated

The morning after a game update: three clean sessions on 2.31, the exe rewritten, then one launch on a made-up new
build (2.5 / 3.0.81.10000) in which RED4ext refuses ArchiveXL and TweakXL and Cyber Engine Tweaks says it does not
support the game version, ending in a crash. Expected: the high "Your game updated to 2.5, and your frameworks do not
all support it yet" item first in Health, those three "outdated" in Requirements, and the crash's verdict pointing at
the update. Scan it twice: the second scan reads the change remembered in config.json and must say the same.

## check-lang.py

    python tools/check-lang.py [code ...]

Every sentence lives in `ui/lang/<code>.json`; `en.json` is the reference (Lang.cs explains the token design). This
checks that every key the engine (`L.T`, `L.P`, `L.TF`) and the page (`t`, `tp`, `data-i18n`) use exists in en.json,
that every engine call passes as many arguments as the English text has placeholders, and that each translation has
the same keys, the same placeholders, the plural forms its language needs and the same `<b>` tags. Run it after any
wording change; 0 problems is the bar.

## make-modio-fixture.py

    python tools/make-modio-fixture.py C:\temp\fixtures
    set CRASHDOCTOR_TEST_ROOT=C:\temp\fixtures\modio

Mods from the game's own mod menu (mod.io, 2.5), in the layout seen on the author's PC on 9 Nov 2026 (state.json entries
with ID, PathOnDisk, Profile.name, Profile.modfile.version, State ...; the mod folder with about.json,
r6\scripts\<mod>\*.reds and the game's own r6\cache\final.redscripts): three installed under `Public\mod.io\5784\mods`
(one the game's EnabledMods.json does not switch on; one with no state.json entry, named from its about.json), a
state.json entry whose folder is gone, the storage root given in `LocalAppData\mod.io\globalsettings.json`, and a
fake sign-in token in `user.json` that must never appear in any output. Expected: three rows marked mod.io (two
enabled, one disabled, the uninstalled one absent), the script mod typed "redscript" but not listed as needing
redscript in Requirements, the chip "+ in-game mod menu (mod.io): 2", and each install under "what changed since
your last clean session". Then delete `mods\6481578` and its state.json entry (what an in-game uninstall does) and
scan again: its install must still be listed, "(no longer installed)", from `AppData\CrashDoctor\modio-seen.json`.
Still unseen for real: an archive-only menu mod's layout and the format of EnabledMods.json's "enabled_mods" entries.

## Clear history

    set CRASHDOCTOR_TEST_ROOT=<a copy of the broken fixture>
    CrashDoctor.exe --clear-history         CrashDoctor.exe --undo-clear-history

The same two actions as Settings → History (History.cs), without the confirmation the window asks for. On a copy of
`broken`: before, 6 crashes and every crash-based rule; after clearing, 0 crashes, the one clean session kept, only
the rules about what is installed now, a `history-before-clear-*.json` copy beside history.json, and the game folder
and LocalAppData byte-identical; after Undo, the same sessions and Health as before and the copy gone; a second Undo
says there is nothing to bring back.

## make-update25-fixture.py

    python tools/make-update25-fixture.py C:\temp\fixtures
    set CRASHDOCTOR_TEST_ROOT=C:\temp\fixtures\updated25        (or ...\updated25-new)

the author's launches of 22 Oct 2026, rebuilt: game 2.5 (3.0.88.46235) with the 2.31-era frameworks. RED4ext 1.30.0 refuses
AppearanceRuntimePlugin ("requested runtime ... 3.0.80.51928"), starts loading ArchiveXL 1.27.5, and the log stops
there; the first launch has an Advanced Crash Reporter report (synthetic, the real one's landmarks), the second has
nothing (Windows' own crash record cannot be faked). Expected in `updated25`: the high update item first in Health,
naming RED4ext 1.30.0 < 1.31.0, CET 1.37.1 < 1.38.0, RedFileSystem 0.15.1 < 0.16.0, ArchiveXL 1.27.5 < 1.28.0,
TweakXL 1.11.5 < 1.12.0 and Codeware 1.20.6 < 1.21.0 (the first 2.5 releases; table dated 25 Oct 2026),
AppearanceRuntimePlugin refused "in plain words", and the "update these" advice; those six "outdated" in Requirements; both 2.5 sessions
"closed 3 s after it started, while RED4ext was loading the native plugin ArchiveXL" with ArchiveXL the high suspect.
Scan it twice; the second scan must say the same. `updated25-new` has no 2.31 session at all (a new user, or the old
logs rotated away): the update item must still appear, led by "Your game is 2.5, the update released on 22 Oct" -
from the release table (`knowledge\releases\frameworks.json`), and only until 30 days after that date.
`updated25-fixed` (0.8.1) is the day after: frameworks replaced by their 2.5 releases twelve hours ago and one normal
90-minute session on 2.5 since. Expected: nothing outdated, both crashes "look settled" (ArchiveXL, updated since),
the first page is the no-crash panel naming the last crash, and no "suspect" flag on ArchiveXL. `updated25-fixed-rotated`
is the same with the two crash logs gone: scan `updated25` first and copy its `AppData\CrashDoctor\history.json` and
`config.json` in, so the crash comes from history with that night's "frameworks do not all support it yet" verdict -
it must still look settled, for the other reason. (Only one of the two crashes comes back from history: they started
45 s apart and History.Merge treats starts within 90 s as one session - a known limit, not part of this test.)
`updated25-redeployed` is `updated25` after the frameworks were replaced (the author's state on 25 Oct) and the game not
started since: every framework file is newer than the last launch (the fixture dates each log by its last line).
Expected: a MEDIUM "Your game updated to 2.5" item saying each framework was installed or updated after the game last
ran, then one "start the game once and scan again"; nothing "outdated" in Requirements; no AppearanceRuntimePlugin
refusal anywhere (its file was replaced too).

The "no release for this game yet" sentence (`known.noRelease`) was removed in 0.8.4: nothing had set it off since the
table gained the 25 Oct releases, and on a small patch it would have overruled logs that say a framework runs.

Notes (24 Oct 2026): `make-acr-fixture.py` writes a stand-in `config.ini` when ACR itself has been purged (its reports
stay behind). `make-twobuild-fixture.py` needs the two 6 Sep 2026 crash folders, which the game has since rotated out
of this PC's ReportQueue, so it cannot be rebuilt here any more.

## run-fixtures.py (0.8.2)

    python tools/run-fixtures.py <CrashDoctor.exe> <fixtures folder> <results folder>
    python tools/run-fixtures.py --compare <results A> <results B>

Scans every fixture the make-*.py scripts built (a fresh copy each, CRASHDOCTOR_TEST_ROOT on the copy) and keeps the
normalised JSON, so two builds can be compared. The comparison ignores what differs between two runs of the same
build (crash-log zip times and sizes, copy times, a session still counted up to now). Close the game first:
`game.running` and a session the fixture leaves open both change when Cyberpunk 2077 is running on the PC (seen
10 Nov 2026).

## test-savefix.py (0.8.2)

    python tools/test-savefix.py <CrashDoctor.exe> <glamdocs-unlock\tools\savefix\testvectors> <scratch folder>

The Mox Gorilla Arms save repair against the prototype's test vectors: every repaired sav.dat, its data, node table and
metadata must have the prototype's md5s; healthy, not-Mox and female saves are refused with nothing written; damaged
input is refused; a scan of a save folder offers Repair for exactly the broken saves; the Repair button's copy and
Undo leave every original byte-identical. The test vectors are player saves: they are copied into the scratch folder,
never into this repository.

## test-findit.py (0.8.2)

    python tools/test-findit.py <CrashDoctor.exe> <scratch folder>

Builds a Vortex install whose mods need each other (an AMM with two add-ons, a redscript library and its user, a Vortex
"requires" rule, a framework link that must be dropped) and drives Find it through the command line
(`--findit-pin/--findit-unpin/--findit-link/--findit-unlink`, `--bisect-start/--bisect-continue/--bisect-stop`, each
followed by the usual `--json` scan): the links read, a pin and what it keeps on, rounds that keep groups whole, a round
redrawn when a pin arrives before it is under way, the "AMM off, add-ons on" warning and "continue with my current
setup", and no Find it names in a `--no-mods` report.

## make-quest-fixture.py (0.8.3)

    python tools/make-quest-fixture.py C:\temp\fixtures [<folder with a crash report's Cyberpunk2077.dmp>]

BarnieSandlers69's case (Nexus bug 1176386): five crashes in the game's own code with nothing logged, all at Send in
the Clowns (mq035, meeting Ozob) with V in a car. Builds `quest` from the small sample in `tools\fixtures\quest`
(stack text, the telemetry lines that are read, a cut-down metadata.9.json) and a Vortex install that includes React
To Horn, Night City Living Streets and Evil Clown. No dump is committed: pass the folder of a real crash report and
every report gets that dump, so the five share one fault and the verdict reads "All 5 crashes happened at the same
quest step: Send in the Clowns - Meet Ozob. Each time, V was in a vehicle.", lists Evil Clown to check first and
pushes Find it. Without a dump the crashes cannot be grouped by fault and it says "5 of your crashes happened at the
same quest step" instead, with no Find it push (Find it needs a fault to hunt).

## make-quest-names.py (0.8.3)

    python tools/make-quest-names.py ..\job-tracker\data\jobs-2.5.json

Writes `knowledge\quests\quests.json` (quest path -> English name, 379 quests of game 2.5, from the Job Tracker's
table, which was generated from the game's journal) plus the few hand-added keywords in the script.

## make-proton-fixture.py and test-proton.py (0.8.4)

    python tools/make-proton-fixture.py C:\temp\fixtures
    python tools/test-proton.py <CrashDoctor.exe> C:\temp\fixtures <scratch folder> [--wine]

Linux and Steam Deck players run the Windows exe headless in the game's Proton prefix (route A1,
`docs\LINUX-ESTIMATE.md`, guide in `docs\LINUX-PROTON-GUIDE.md`). The builder makes two stand-in Linux installs, each
with its own `linuxroot` folder playing Linux's `/` (Wine's `Z:\`): `proton` (the game on an SD card library listed in
the home Steam's libraryfolders.vdf, the Steam Deck layout) and `proton-home` (the game in `~/.local/share/Steam`). The
game's crash report, settings and saves are only in its Proton prefix; the scenario's own LocalAppData is empty, so
the scan has to find the game through the Linux Steam folders and read the game's prefix. Logs carry the
`Z:\home\tester\...` and `/home/tester/...` paths a real Proton run writes.

Two test seams, honoured only together with `CRASHDOCTOR_TEST_ROOT`: `CRASHDOCTOR_TEST_WINE=1` (behave as under Wine
on Windows) and `CRASHDOCTOR_TEST_LINUXROOT=<folder>` (the stand-in for `/`). `run-fixtures.py` sets both for the
`proton*` scenarios and scans them without `--game`. `test-proton.py` checks: the game found in the right library, two
sessions and the crash from the game prefix, the Proton system line, the driver "not readable under Proton", no
driver-age rule, the event-log line in place of an error, no WebView2/Visual C++ rows, the name `tester` nowhere in
the JSON or HTML, Linux paths given to `--game` and `--html`, no redirect when run inside the prefix, `fresh` and
`healthy` quiet under Wine, and `--scrub-test` on every path form. With `--wine` it starts the exe through `wine` and
hands it Z:\ paths: that is what the GitHub Actions job (`.github/workflows/linux-proton.yml`) runs.

`CrashDoctor.exe --scrub-test <in> <out>` runs the saved report's path scrub on any text file.

## check-names.py (0.8.4)

    python tools/check-names.py private-words.txt <built folder or zip> [...]

Fails when a private word (this PC's login name, for one) is anywhere in what ships. `build.ps1` runs it on the folder and the zip and stops the build. `private-words.txt` (one word per line) is
git-ignored and must be made by hand on a new PC.

## make-update251-fixture.py and test-update251.py (0.8.4)

    python tools/make-update251-fixture.py C:\temp\fixtures
    python tools/test-update251.py <CrashDoctor.exe> C:\temp\fixtures <scratch folder>

The release table on both sides of patch 2.51: outdated, current and first-release frameworks on 2.51, the right
frameworks on 2.5 and 2.31 (a newer minimum must not reach back), a made-up 2.52 (the 2.51 minimums carry forward), and an
exe that names no game version at all. The expected results are in the test and in the builder's header.

## test-scrub.py (0.8.4)

    python tools/test-scrub.py <CrashDoctor.exe> C:\temp\fixtures <scratch folder>

No Windows account name in anything made for sharing: `--json`, the saved report (English and German) and the two copied
texts, with made-up names holding accents (composed and decomposed), spaces, an apostrophe, other alphabets and an emoji.
Needs the `healthy` fixture and Microsoft Edge (headless, its own profile folder) for the page's copy functions.
