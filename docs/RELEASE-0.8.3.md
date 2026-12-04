# Crash Doctor 0.8.3 - release texts

Approved by the author 3 Dec 2026 after testing 0.8.3-test3 (commit 1ee85ac): C1-C5, R1-R4 (R4 optional, skipped) and B1-B4
passed. B3: "Scan now" goes back to the LATEST crash (it does not keep the older crash you picked); the author OK'd that, so
it stays.

Zip: `dist\CrashDoctor-0.8.3-manual.zip` - 61,976,834 bytes (59.1 MB), MD5 FC8ECCC79C17AA54FCC6AFCFBE4A825A,
SHA-256 F7FD9567B9467EE11F0EEB71107BD717C810206EC40975A6BD1ED24A3C627507
(built 3 Dec 2026 from commit e58b197, tag v0.8.3 = the test3 code plus the Nexus page text, no code change. The exe
says 0.8.3+e58b19799482f52c600566915503301ba40bfd04, exe 138,447,779 bytes, MD5 36EFD902E71E3FC6BD93B259027E3E4A,
SHA-256 306FAB25B7EDAFFF4393D6CE03A43D3083B32F97DE8F36B2143BC9E03AF21402; ui\index.html MD5
61A4BA37C55C9BFEC86CA7AF5FE77988). 32 files; all 31 besides the exe are byte-identical to the tested test3 folder.
Over 10 MB: the author uploads it to Nexus himself.

Why test3's report header said "(3396622)": the commit in the header is the one git had checked out when the exe was
built (the .NET SDK stamps it into the version). test3 was built at 20:39 and committed at 20:40, so its exe carries
test2's commit. The release was committed first and built after, so its header shows e58b197, the tagged commit.

Checked: both exes scanned 11 fixtures (tools\run-fixtures.py, CRASHDOCTOR_TEST_ROOT on fresh copies); the only
differences are the version (0.8.3-test3 vs 0.8.3) and Find it's install dates, which are the fixture copy times and
change every run (run-fixtures.py does not count `findIt.dated` as timing noise yet).

## Push order (main chat)
1. `git push origin v0.8.3` (the tag only), then create the GitHub release from it: title "Crash Doctor 0.8.3",
   notes `dist\GITHUB-RELEASE-0.8.3.txt`, attach `CrashDoctor-0.8.3-manual.zip`.
2. Upload the Nexus file (below).
3. Only when both are live: push main (its last commit is `version.json` 0.8.3, which tells every running copy that
   0.8.3 is out). If main has to go up earlier, push up to the commit before it: `git push origin HEAD~1:main`.

## GitHub release (tag v0.8.3, title "Crash Doctor 0.8.3")

Notes: `dist\GITHUB-RELEASE-0.8.3.txt` (same text as below). Attach `CrashDoctor-0.8.3-manual.zip`.

**What's new**
- **Find it: which mods to test.** When the trouble started right after an install or an update, a hunt can cover only
  the mods installed or updated since your last good session, or in the last 1, 3, 7 or 14 days (dates from Vortex,
  Mod Organizer 2, the game's mod menu, or the mod's own files). The first round switches all of them off together:
  if the crash comes back anyway, none of them is the cause, and "Hunt again with all mods" widens the hunt.
  Frameworks and pinned mods stay on as always.
- **The quest step of repeating crashes.** Every crash report the game writes carries a copy of the save. When the
  same crash keeps happening at one quest step, Diagnosis says so ("All 5 crashes happened at the same quest step:
  Send in the Clowns - Meet Ozob"), says whether V was in a vehicle, and lists the enabled mods whose names or files
  mention that quest - a lead from a name, not evidence.
- **"What were you doing when it crashed?"** An optional box on Diagnosis: type a plain word (horn, door, phone) and it
  lists the enabled mods whose names or file names match, as a hint. What you type is added to Copy summary and Copy
  for an AI as "What I was doing".
- **Find it for a silent repeat.** The same fault twice or more with nothing logged: the verdict says Find it is made
  for this, and "What to do" starts with a button that opens a hunt for that crash.
- **Back to latest crash.** After you open an older crash from Sessions, Diagnosis says "older crash (date)" and a
  button takes you back to the newest one.

**Changed**
- The Report page and the copied summary say that Crash Doctor runs outside the game and never loads into it.

**Footer:** "Changes nothing unless you press a button that says so." - still true (nothing new writes anything; Find
it still only tells you what to switch).

## Nexus file
- Name: CrashDoctor 0.8.3 | Version: 0.8.3 | tick "Update mod version" | update of 0.8.2 (0.8.2 to Old files) | Main, primary
- File description (245 characters, BBCode counted):
  Find it can hunt only the mods installed or updated recently, repeating crashes name their quest step, a "what were you doing" box, Back to latest crash. Also try my [url=https://www.nexusmods.com/cyberpunk2077/mods/34227]Skin Changer Plus[/url]
- Changelog:
  - New: repeating crashes at one quest step say so, and whether V was in a vehicle each time; mods whose names or files mention that quest are listed as a lead.
  - New: a "What were you doing when it crashed?" box on Diagnosis names the mods whose names or files match what you type (a hint, not a verdict).
  - New: Find it "Which mods to test" - hunt only the mods installed or updated since your last good session, or in the last 1, 3, 7 or 14 days (asked for by hunthippie).
  - New: the same crash with nothing logged points you to Find it, with a button that starts a hunt for it.
  - New: "Back to latest crash" on Diagnosis when you are looking at an older crash.
  - Changed: the Report page says Crash Doctor runs outside the game; Copy summary adds that line and "What I was doing" when you filled the box in.

## Nexus description - edits
The live description has changed since 0.8.2 (Ko-fi line), so do NOT paste the whole of `docs\NEXUS-description.md`
over it; make these four edits in the editor. Form-field Version: 0.8.3. Short description: no change needed.

1. Install line - replace both `v0.8.2` in the GitHub link (the url and the visible text) with `v0.8.3`:
   ```bbcode
   [url=https://github.com/gramersssss/crash-doctor/releases/tag/v0.8.3]github.com/gramersssss/crash-doctor/releases/tag/v0.8.3[/url]
   ```
2. New paragraph, after the "[b]It changes nothing unless you ask.[/b] ..." paragraph and before "[b]What it has never
   seen:[/b]":
   ```bbcode
   [b]It runs outside the game.[/b] Crash Doctor is a separate program that you start yourself. It never loads into Cyberpunk 2077 - no plugin, no script, nothing in the game's memory - so it cannot cause a crash, slow the game down or show up in a crash report. It only reads the files the game and your mods leave behind.
   ```
3. New bullet under Main features, after the "[b]Thirty crashes sorted into the few problems they really are.[/b]" bullet:
   ```bbcode
   [*][b]Where you were in the story.[/b] Every crash report the game writes carries a copy of your save. When the same crash keeps happening at one quest step, Crash Doctor says so ("All 5 crashes happened at the same quest step: Send in the Clowns - Meet Ozob"), says whether V was in a vehicle, and lists the mods whose names or files mention that quest as the ones to check first - a lead from a name, never a verdict. When nothing was logged at all, it points you to Find it, which is made for a crash you can bring back. You can also type what you were doing (honking, opening a door, a phone call) and it shows which mods' names mention that, as a hint.
   ```
4. In the "[b]Find it, a guided bisect.[/b]" bullet, insert this sentence right before "It never enables or disables
   anything itself.":
   ```bbcode
   When the trouble started right after an install or an update, you can hunt only the mods installed or updated since your last good session, or in the last 1, 3, 7 or 14 days; its first round switches all of them off together, so if the crash comes back anyway you know it is not one of them and can widen the hunt to every mod.
   ```

(The same four changes are in `docs\NEXUS-description.md`, sections 2 and 3, commit e58b197.)

## Pinned post (sticky 177076443) - new first line
> **0.8.3 is out:** Find it can now hunt only the mods you installed or updated recently, repeating crashes say which
> quest step they happen at, and a new box matches what you were doing to the mods that could react to it.

## Message (comment reply to hunthippie, post 180484968; no links; after the Nexus file is live)
```
Hi again - the recent-mods option you asked for is in 0.8.3, which is up now. Find it has a new "Which mods to test" row above the list of crashes: pick "Since my last good session" or the last 1, 3, 7 or 14 days, and the hunt only covers the mods installed or updated in that window. Its first round turns all of them off together, so you find out straight away whether a new mod is behind it at all - and if the crash comes back anyway, "Hunt again with all mods" widens the search. If the install dates it shows for your mods look off, tell me and I'll dig into it. Good idea, thank you.
```

## After both are live
- Push main (version.json 0.8.3, notes line + GitHub link .../releases/tag/v0.8.3), check the raw file.
- Post the hunthippie reply above.
- Pinned post first line, description edits, Version field.
