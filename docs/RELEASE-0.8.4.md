# Crash Doctor 0.8.4 - release texts

Texts final, 28 Dec 2026; waiting for the author's approval. Nothing here is live. Windows only: game 2.51 support. The Linux / Steam Deck work is not in it.

Zip: `dist\CrashDoctor-0.8.4-manual.zip` - 61,979,460 bytes (59.1 MB), MD5 C54C1A5D42A5CD4812CE2DA23A48BECD,
SHA-256 BE900767333160DF1EF731E54A0646B7B2903D6AE298508986B96F850A4D940F
(built 28 Dec 2026 from commit 9bee334, tag v0.8.4 = the tested rc2 code, no code change. The exe says
0.8.4+9bee3346f72663af2e32f416cce381d0205bc412, 138,447,779 bytes, MD5 2AC4F3A3841D01DB0FBBAA814B299897,
SHA-256 01C3AAB80E74EBF0ED948AFB1EEC0AB19D45E912AAFF6A8406DD3BA3263FB98D). 32 files.

Same as rc2 except the version: the other 31 files are byte-identical; of the 226 files packed in the exe only
CrashDoctor.deps.json (the version text) and CrashDoctor.dll differ, and in that dll all 3,109 methods, all 1,933 strings
and the metadata counts are the same; the only attribute that differs is the version.

Checked on the final exe: 2.51 test 94/94, account name test 100/100, Find it 32/32, save repair 45/45, profiles 24/24, language
files 0 problems, private word check clean on the folder and the zip, 13 fixtures and a real 2.51 install the same as rc2.

## Checked before the release
- Played on 2.51 (28 Dec, clean exits), then scanned with rc2: every framework "ok", Codeware 1.23.1 shown again, nothing
  outdated. The update notice is rightly gone there: once every framework has run, it stays for 7 days after the update
  (15 Dec on that PC). With the update dated the same day it reads "Your game updated to 2.51, and your frameworks loaded
  on it".
- `knowledge\releases\frameworks.json` checked against the frameworks' GitHub releases on 28 Dec 2026. If the release is more
  than a few days later, check them again and update `asOf`.

## Release order
1. Done 28 Dec: committed, tagged v0.8.4 (local), built from the tag, compared with rc2.
2. Done: hashes above.
3. `git push origin v0.8.4` (the tag only). Create the GitHub release from it: title "Crash Doctor 0.8.4", the text below,
   attach `dist\CrashDoctor-0.8.4-manual.zip` (text file: `dist\GITHUB-RELEASE-0.8.4.txt`).
4. Upload the Nexus file (below). Over 10 MB, so the author uploads it himself.
5. Only when both are live: bring main up to date (next section) with `version.json` as its last commit, and push main.
   That file on main is what tells every running copy that 0.8.4 is out. Check the raw file afterwards.
6. Pinned post first line, description edits, Version field.

## Bringing it into main, and the version names
0.8.4 is this Windows release; Linux becomes the version after it, 0.8.5 (next test build: 0.8.5-test1).

The local main has one unpushed commit, d12cdc3 (0.8.4-test2). Everything in it is in this branch, in a newer form, so it
is replaced rather than merged:
1. On main: `git reset --keep b3e8e42` (what GitHub has; `--keep`, not `--hard`, so uncommitted edits stay), then
   `git merge release-0.8.4`. Tried with `git merge-tree`: four conflicts, all small.
   - `tools\README.md`: both sides added sections at the end. Keep both.
   - `src\Engine\HtmlExporter.cs`: keep this branch's version of `ScrubPaths` and put main's `Privacy.ScrubLinux(json)`
     line (with its comment) back as its first step.
   - `src\Program.cs`, the `--json` line: this branch's `HtmlExporter.ScrubPaths(json)`; it then covers Linux names too.
   - `ui\index.html`, the two copied texts: `scrubLinux(scrubUser(...))`, and keep both functions.
2. Run the Proton suite and `test-scrub.py` on the merged code.
3. The Linux part calls itself 0.8.4 in these places; change them to 0.8.5: `docs\LINUX-PROTON-GUIDE.md` (3),
   `docs\LINUX-ESTIMATE.md` (1), `src\Engine\HtmlExporter.cs` (1 comment), `tools\README.md` (the make-proton-fixture
   heading), `tools\make-proton-fixture.py`, `tools\test-proton.py`, `tools\run-fixtures.py` (1 each). The 0.8.4 marks on
   check-names and update251 are right and stay.
4. Last commit: `version.json` (below).
The folders `dist-test\CrashDoctor-0.8.4-test1` and `-test2` keep their names: they are history, were never public, and
must not be released. GitHub's Linux job names its artifact by `version.json`, so until 0.8.5 it says 0.8.4: never release
that artifact.

Check before pushing: `git log origin/main..main` must not list d12cdc3, and `git grep` must not find a private word.

`version.json` for main (not changed yet):
```json
{
  "version": "0.8.4",
  "url": "https://www.nexusmods.com/cyberpunk2077/mods/33934",
  "notes": "0.8.4: knows game 2.51 and which RED4ext, Cyber Engine Tweaks, ArchiveXL, TweakXL, Codeware and RedFileSystem releases are the first for it, and says when yours are older. Also on GitHub: https://github.com/gramersssss/crash-doctor/releases/tag/v0.8.4"
}
```

## GitHub release (tag v0.8.4, title "Crash Doctor 0.8.4")

**What's new**
- **Game 2.51.** Crash Doctor knows the first release for 2.51 of RED4ext (1.32.0), Cyber Engine Tweaks (1.39.0),
  ArchiveXL (1.29.0), TweakXL (1.13.0), Codeware (1.22.0) and RedFileSystem (0.17.0), from their own release notes, checked
  on 28 December 2026. If yours is older, the game update notice in Health and the Requirements tab say so and name the
  version to update to.
- **TweakXL 1.13.0.** If you have exactly that version, Requirements quotes the one fix listed for 1.13.1 and suggests
  updating. It is not known to cause crashes.

**Fixed**
- After a small game patch, Crash Doctor stopped noticing frameworks that were already too old for the patch before it.
- Requirements could show an old framework version, read from an old log, after you had updated it. It now shows no
  version until the game has run once with the new file.
- The update notice mentions release notes only when it names a release from them.
- Your Windows account name is now hidden in the paths in saved reports, Copy summary, Copy for an AI and `--json` files,
  also when it has accented letters, spaces or an apostrophe. (The crash-log zips Crash Doctor keeps are the game's own
  logs, unchanged, so a path in them can still show it.)

It still changes nothing unless you press a button that says so.

gramersssss

## Nexus file
- Name: CrashDoctor 0.8.4 | Version: 0.8.4 | tick "Update mod version" | update of 0.8.3 | Main, primary
- File description (BBCode counted, under 255 characters):
  Knows game 2.51: names the first RED4ext, CET, ArchiveXL, TweakXL and Codeware releases for it and tells you when yours are older. Also try my [url=https://www.nexusmods.com/cyberpunk2077/mods/34227]Skin Changer Plus[/url]
- Changelog:
  - New: supports game 2.51. Tells you when RED4ext, Cyber Engine Tweaks, ArchiveXL, TweakXL, Codeware or RedFileSystem is older than its first release for 2.51.
  - New: a note in Requirements if you have TweakXL 1.13.0, quoting what 1.13.1 fixed.
  - Fixed: after a small game patch, frameworks that were too old for the patch before it were no longer noticed.
  - Fixed: Requirements could show an old framework version after you had updated it.
  - Fixed: your Windows account name is now hidden in the paths in saved reports, copied texts and --json files, also when it has accented letters, spaces or an apostrophe.
  - Changed: the game update notice is shorter when there is nothing to update.

## Nexus description - edits
Do not paste the whole of `docs\NEXUS-description.md` over the live page. Form-field Version: 0.8.4. One edit, the install
line: replace both `v0.8.3` in the GitHub link (the url and the visible text) with `v0.8.4`:
```bbcode
[url=https://github.com/gramersssss/crash-doctor/releases/tag/v0.8.4]github.com/gramersssss/crash-doctor/releases/tag/v0.8.4[/url]
```

## Pinned post (sticky 177076443) - new first line
> **0.8.4 is out, for game 2.51:** it knows which RED4ext, Cyber Engine Tweaks, ArchiveXL, TweakXL and Codeware releases
> are the first for 2.51, and tells you if yours are older.
