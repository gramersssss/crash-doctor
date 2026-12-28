# Crash Doctor — design notes

## What it is
A desktop tool for people who mod Cyberpunk 2077. One job: after a crash, tell you *why* and *what to do*,
in plain language, using the evidence already on the machine (RED4ext, CET, ArchiveXL, redscript, crash reporter,
Windows driver events, settings, mod list). Secondary job: before a crash, list the standing problems.

Audience: PC players with 20–300 mods, Vortex or manual, who currently post "game crashes, help" threads.
The page's single job: the diagnosis. Everything else supports it.

## Direction: a ripperdoc's chart, not a neon dashboard
Modded Cyberpunk tooling defaults to black + neon. This tool reads like a clinical chart instead: light, precise,
paper-and-ink, with red/amber/green used *only* as diagnosis marks, never as decoration. The dark element is the
instrument bezel across the top (game / patch / GPU / driver), which frames the chart like a monitor housing.

### Tokens
Color
- Paper   #EDF0F3  page background (cool clinical, not cream)
- Card    #FFFFFF  panels
- Ink     #10141A  text, bezel background
- Steel   #5B6472  secondary text, rules
- Line    #D6DBE2  hairlines
- Signal  #D93A3A  crash / high risk
- Amber   #E09A1B  suspect / medium risk / attention
- Mint    #1F9D6A  clean / low risk / fixed
- Trace   #2F6FED  links, selection, focus ring

Type (system fonts only; the app is offline)
- Display / labels: Bahnschrift (Windows 10+). Condensed DIN-style; used in SemiCondensed for headings and
  uppercase eyebrows. It reads as signage/instrument labelling, which is the point.
- Body: Segoe UI.
- Data / logs / timestamps: Cascadia Mono, falling back to Consolas.

Scale: 12 / 13 / 15 / 18 / 24 / 34 px. Eyebrows 12px uppercase, letter-spacing .08em.

Layout
```
+-------------------------------------------------------------------------------+
| BEZEL  Cyberpunk 2077 2.31 · Steam · RTX 2070 Laptop 8 GB · driver 616.56 · 160 mods · [Scan] |
+----------+--------------------------------------------------------------------+
| Diagnosis|  DIAGNOSIS                                   Sep 6, 01:29 · 19 min |
| Sessions |  "Script error in Sexual encounters Clouds nude patch, 5 s        |
| Health   |   before the crash. Not a GPU fault."                              |
| Mods     |  confidence ● ● ● ○     what to do → [3 actions]                   |
| Settings |  EVIDENCE  T-5s  …   T-0  …                                        |
| Report   |--------------------------------------------------------------------|
|          |  SESSION TRACE  (signature)                                        |
|          |  ▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬▬|   ▬▬▬▬▬▬|  ▬▬|  ▬▬▬▬▬▬▬▬| |
|          |  Sep 2 21:26 3h52 clean   Sep 3 01:18 7m GPU  …                    |
+----------+--------------------------------------------------------------------+
```

Signature element: the **session trace**. Every play session is a bar on a telemetry strip; length = duration,
end cap = how it ended (mint = clean exit, red = GPU fault, amber = script/mod crash, grey = unknown).
Hovering a bar shows the verdict. It is drawn in on load (0.6 s, respects reduced motion). It encodes something
true: the pattern of *when* it crashes is the diagnosis half the time (e.g. "every 3 minutes" vs "after 4 hours").

Structure that carries information: evidence is listed as T-minus seconds before the crash, because proximity
in time *is* the evidence. Nothing is numbered unless it is a sequence.

Motion: the trace draws in; verdict card fades up 120 ms after. Nothing else moves. Hover states only.

Copy: verdicts are one sentence, active voice, name the mod, say what to do. Errors say what went wrong and what
to try. Empty states invite the scan.

## How it reasons — the diagnostic philosophy

This is the part that decides whether the tool is worth installing. It was written after a full day of using the
engine against a real, badly-behaved 168-mod install, during which the author's own analysis reached the wrong
conclusion three times in a row. Those three failures are the source of every rule below.

### The honest claim
Crash Doctor does **not** promise to fix every crash. It promises to do, reliably and in ten seconds, the evidence
work that people currently do badly over days: read what is actually on the machine, sort many crashes into the
few distinct problems they really are, and rule things out. Naming the culprit is a bonus, not the contract.

Any tool promising to solve every crash is lying, and this audience can tell.

### The three failures, and what they taught
1. **"It's video memory."** Twelve crashes had the card at 91–102 %. Real problem, genuinely fixed — and the
   crashes continued. *A strong correlation that explains many cases can still not be the cause of the one in front
   of you.*
2. **"It's mod world-streaming load."** The crash actually happened while streaming had gone almost silent.
   *The number being measured was not the number that mattered.*
3. **"It's the version-mismatched trainer."** Loaded in 24 of 30 crash dumps. The user then played with it and did
   not crash. *Correlation across a set is not causation for a member of it.*

Every wrong answer came from reasoning about **what happened just before one crash**. Every right answer came from
**comparing many sessions against each other**. That is the whole lesson, and the architecture encodes it.

### Five layers, and only the bottom two may be confident
**1 — Facts.** Read, never inferred: faulting instruction address and exception code (from the minidump), loaded
modules, video memory used vs total, player position, tracked quest, engine OOM flag, framework versions, mod
inventory, settings, the crash screenshot. Since 0.6 also video memory *through* a session, sampled from the Windows
GPU counters while the app's window is open, because the crash report only ever gives the instant of death and the
question that decides whether a settings change was safe is how the card ran the rest of the time. And what changed
between the last clean session and the crash: Vortex's install log, deployment counts, native plugin versions from
the two sessions' logs, hand-written mod files, a game update. The most useful question on the worst night was not
"what was logged before the crash" but "what is different from the install that played fine for five days". No other tool in this ecosystem opens the minidump at all.

**2 — Grouping.** Cluster crashes by faulting address. The headline is *"you do not have 30 crashes, you have 3
problems"*, which is a completely different conversation from "the game crashes sometimes". Deterministic, and on
the real install it separated 30 crashes into 4 families instantly.

**3 — Elimination.** For every suspect, ask whether the same evidence also appears in sessions that ended
**cleanly**. If it does, it is background noise and must be demoted and labelled as such — never ranked high.
This is the layer whose absence caused all three failures above. It requires at least two clean sessions before it
is allowed to conclude anything; with no clean baseline it must say so rather than assume.

**4 — Known fixes, keyed on crash signature.** This is the answer to "but every crash is different". The *fixes*
differ; the *evidence gathering* does not. So evidence collection is universal code, and fixes are a lookup table
keyed on a stable signature (faulting address + game version). The table starts with what has been verified
first-hand and grows.

**5 — Verdict, with an honest confidence and a real "not enough evidence" state.** Always accompanied by what was
*ruled out* and why. Four eliminated suspects is genuinely valuable to someone who is stuck.

### Guided bisect
The reliable way to find a cause nobody has seen before, including one with no log signature at all. The app knows
the mod list, the session history and the crash signatures, so it can drive the experiment instead of leaving the
user to guess: disable this group, play, halve, repeat. Mechanical, honest, and the thing that would have solved
the real case fastest. Two rules make it trustworthy:

- **It never enables or disables anything itself.** It says what to switch off, and then verifies that what it
  asked for is what is actually deployed before it will accept a result. Mistrusting the toggle is the point:
  "I disabled that mod" and "that mod is disabled" are different statements, and a bisect built on the first one
  silently produces the wrong answer. In the real case the user disabled the right mod and it was worth proving.
- **"It didn't crash" is not proof.** A clean run only counts when it lasts meaningfully longer than that fault's
  own typical time-to-crash, a threshold computed from the crash history and shown to the user so they can judge
  it themselves. Anything shorter is reported as not yet conclusive rather than quietly counted as a pass.

The result is read out of the logs on the next scan, so the loop is play, scan, repeat, with no button to press
wrongly. Only faults that have happened more than once are offered: chasing a one-off costs days and proves little.

### Rules the copy must obey
- Never name a mod the evidence does not support. "Its script errored 48 s before the crash" is not a cause.
- State correlation as correlation, with the counts visible ("in 24 of 30 crashes"), never as a conclusion.
- Anything appearing in clean sessions is noise. Say the word "noise" and show the clean-session count.
- "I don't know yet, here is what is ruled out and here is the next test" is a valid, respectable verdict.
- Confidence must be able to reach zero.

## Quality floor
Responsive to 900 px (the window can be small). Visible focus ring (Trace). Reduced-motion respected.
Keyboard: rail is a list of buttons; sessions are focusable rows.

## Things tried / rejected
- Dark + neon: rejected *as the default*, because it is the default for anything Cyberpunk and reads as fan art, not
  an instrument. It came back later as opt-in skins (Terminal, Neon) chosen under Settings, at the owner's
  request. That is consistent with the rejection rather than a reversal of it: the default is still Instrument, the
  skins are palette, type and texture over the same tokens, and nothing about the reasoning or the wording changes
  with them. Every colour lives in the theme tokens at the top of index.html; add a skin there, never by hand in a rule.
- Graphics profiles write the game's settings file, the second sanctioned write after known fixes. Same contract:
  only when asked, confirmed natively, backed up first, read back after, one-click undo, and never while the game runs.
- Numbered steps in the diagnosis: rejected unless the actions truly must happen in order (they usually don't).

## Languages (0.8.0)
Every sentence is a key in `ui/lang/en.json`, English being the reference, translated into the 18 languages the game
ships. The engine never writes finished text: it writes tokens (key + arguments, `src/Engine/Lang.cs`) and the words
are chosen only when something is shown, so remembered sessions, the bisect plan and a language switch all stay right
without a rescan. Copy rules apply to every language equally: a translation may not soften "correlation, not a cause",
drop a count, or turn a lead into a finding. Switching must be impossible to get stuck in: the language button is
always in the bezel, with a globe and each language in its own name; English is first and marked; Ctrl+L goes back to
English from anywhere. The command line stays English unless asked (`--lang`). Pasted summaries can be copied in
English whatever the window shows, because the people answering them mostly read English.

## Mod Organizer 2, Advanced Crash Reporter, game updates (0.8.0)
- MO2 is read, never driven: the instance, the profile's `modlist.txt` and every mod folder are merged the way MO2
  would merge them over the game folder (`GamePaths.Dirs/Find/FilesIn`), and every collector reads through that merge.
- Advanced Crash Reporter's reports are evidence from another tool: read by landmarks because its layout changes,
  matched to the crash by process id, and its verdict quoted as its reading. A mod's own code on the faulting thread
  is a direct observation and may be a high suspect; on a frozen thread it is a lead (medium), an overlay a low one.
- After a game update the answer is usually "your frameworks do not support this version yet". Crash Doctor says so
  from what each framework's log wrote on the new build first. Patch 2.5 (22 Oct 2026) showed the limit of logs alone:
  RED4ext 1.30.0 started on 2.5 without a word of complaint though 1.31.0 is the release for 2.5, and ArchiveXL took
  the game down before it could log anything. So since 0.8.0 there is a small table (`knowledge\releases\frameworks.json`,
  `KnownReleases.cs`) holding only checkable facts: the first release that supports a game version, shown with the date
  the table was checked. That is a minimum: it carries forward to later game versions (0.8.4; 2.51 showed that matching
  versions exactly drops every minimum on the next small patch) and never back to an older one. A version newer than
  the table knows is never flagged. It still keeps no guess about what a future release will support, and it says
  nothing when it has nothing to add. A line may also quote what a release's own changelog fixed in the one before
  (TweakXL 1.13.0): Requirements shows it as a reason to update, never as the cause of a crash.
- A RED4ext log whose last line is "Loading plugin from '...X.dll'" ended inside X's start-up: that is an observation,
  like ACR seeing a mod's code on the faulting thread, so X is a high suspect for that crash.

## Old crashes, clearing history, the in-game mod menu (0.8.1)
- A verdict is true about its night, not about now. Remembered crashes kept their warnings for days after everything
  was updated (LyciaPintella, Nexus, 8 Nov 2026). The fix is the missing half, not deletion: on every scan `Settle.cs`
  works out what has happened since each crash - the normal sessions after it, and whether what it was blamed on has
  changed since. Only two checkable causes settle a crash: it came after a game update before the frameworks had run on
  the new build and they all have since; or every high/medium suspect that is a mod has been updated, switched off or
  removed since, with a normal session after the last change. A settled crash says why ("looks settled"), stops being
  the headline and stops flagging its suspects; it stays listed. Quiet time alone never settles anything: "normal
  sessions since this crash: 3" is shown as exactly that. Settings, the video memory ceiling, the driver and "a script
  problem" cannot be updated away, so a crash blamed on them is never settled.
- "Clear history" is Crash Doctor's own data only: native confirmation, a copy of history.json first, Undo. It hides
  every crash and freeze from before that moment from the scan as well (or the game's crash reports would bring them
  straight back) and keeps normal sessions, which warn about nothing and are what elimination needs.
- Mods from the game's mod menu (mod.io SDK v2, game 5784) are read from mod.io's storage root, never from the user's
  mod.io sign-in (user.json). Their keys are looked up by landmarks under several spellings: no install with menu mods
  was available to check on 8 Nov 2026, so a missing key means less detail, never a failed scan. They are counted
  apart from the mod manager's mods, because no manager knows about them.

## Mox save repair, Find it understands dependencies (0.8.2)
- The first write to a save. Male V + Phantom Liberty + Legendary Gorilla Arms + Mox can lose the first-person holstered
  Mox part from the save (`MoxSave.cs`, a byte-exact port of the prototype in glamdocs-unlock\tools\savefix, which the author
  proved in the game on 10 Nov 2026). Same contract as every other write, made stricter because a save is the player's
  progress: the original is never written; Repair makes a NEW save (the next free ManualSave-N) after a native
  confirmation, verifies before writing that nothing but the one node changed, and Undo removes only that copy and only
  while it is byte-identical to what was written. Everything the prototype refuses is refused: female V (not checked
  yet), a style other than Mox, any layout it does not know, a save already healthy. A scan only reads (about 150 KB
  per save: the chunk table, the node table and the chunks holding the arm node; 101 saves in 0.7 s on the author's PC).
- Find it keeps groups whole (`FindIt.cs`). WangChangZhang (10 Nov 2026) was asked to switch off AMM with its add-ons
  still on: the game could not load and the hunt was stuck. A round now switches a mod off together with every mod
  that needs it. "Needs" is only what can be read - Vortex "requires" rules (its state backup), redscript module
  imports, CET GetMod calls, files inside another mod's CET or plugin folder - plus what the player adds. MO2 keeps no
  dependency information and neither manager stores Nexus requirement lists, so those are not guessed. Links seen
  during a run are never dropped (a mod switched off stops being read). Pinned "always on" mods, and what they need, are
  never asked off. When a round cannot be set up as asked, "Continue with my current setup" takes what is actually
  enabled as the round; it still needs one tested mod off and one on, or nothing can be learned.
- The update check is ON by default since 0.8.2 (the author's decision, 10 Nov 2026), for new installs and for everyone who
  never used the switch (config `CheckForUpdates` stays null until the switch is used; only an explicit false keeps it
  off). It fetches version.json from GitHub once per start and sends nothing else. The Settings switch turns it off.
- One width for the main column: the notices above the views (new crashes, video memory, update, repairable save)
  used their own 1120px while the views grew to 1480px on wide windows. `--content-max` on `.main` now sets both.
- A save Crash Doctor can repair is the first Health item and gets a notice at the top of every page.

## Where in the story, Find it for a silent repeat, "what were you doing" (0.8.3)
- BarnieSandlers69 (Nexus bug 1176386, 18 Nov 2026): five crashes at one instruction in the game's own code, nothing
  logged before any of them. The logs had nothing; the save the game writes into every crash report did: all five at
  the same quest step (Send in the Clowns, meeting Ozob) with V in a car, honking for him. So since 0.8.3 the crash
  report's `attch\metadata.9.json` is read for `trackedQuestEntry` (by name, wherever it sits) and the telemetry for
  `Streaming/MountState` (`Clues.cs`). The quest step is a fact and is said plainly with the count ("All 5 crashes
  happened at the same quest step"), per fault, or among crashes with no dump. Quest names come from
  `knowledge\quests\quests.json`; an unknown path is shown tidied, never guessed.
- Mods whose name or file names mention that quest (its id, the NPC in its folder name, a few hand-kept keywords such
  as "clown" for mq035) are listed as "check these first" and as low suspects, always labelled "a lead from a name,
  not evidence". Frameworks are never listed.
- The same fault twice or more with nothing logged (no script error, no ArchiveXL error, no driver, no module named
  but the game's own) gets a sentence and a button for Find it: no log will ever name it, and a crash that comes back
  on demand is what bisecting is for.
- "What were you doing when it crashed?" is an optional box on the diagnosis. Its words are matched against the
  enabled mods' names and file names in the page only (a small table turns "honking" into horn/honk, "car" into
  vehicle/drive/traffic...) and shown as "Mods that react to <thing>", a hint and never a verdict. It understands
  English words, and says so in every language. It is never saved to disk; Copy summary and Copy for an AI include
  it when filled in, because that is where it helps.
- Crash Doctor never loads into the game, and now says so on the Report page, in the copied summary and on the Nexus
  page: the first question on Barnie's report was whether Crash Doctor itself could be the cause.
- Find it can test only the mods installed or updated recently (promised to hunthippie on Nexus, 24 Nov 2026: "When
  something breaks right after an update, the newest mods are the obvious place to start"). Chips above the fault list
  pick the window: since the last good session (the newest session that ended normally after 15+ minutes, the same
  floor a clean round must beat) when one is known, or the last 1 / 3 / 7 / 14 days. The session window is the honest
  one: mods installed after it are exactly the ones no clean session has played with. The days are there because a
  player often does not have a clean session on record, or knows when they updated.
- Dates are only what the PC records (`ModDates.cs`): Vortex's `installTime` in its state backup (set on install and on
  update), or the staging folder's creation time when the mod was installed after the backup was written (checked on
  the reference PC: the six newest folders were created within a second of their installTime, including ArchiveXL,
  updated into a folder that kept its old name); MO2's mod folder creation time; the mod menu folder's time; else the
  newest creation or write time of the mod's own files. Each row shows its date; mods with no readable date are
  counted and said to be left out. Frameworks and pinned mods are listed with their dates but stay on, as always.
- A recent-only hunt asks first whether it is one of them at all: round 1 switches every recent mod off together.
  Halving alone assumes the cause is among the candidates, which is true of "every mod" but not of "the newest few";
  without that round, a run whose candidates were all innocent would name the last one standing. If the fault comes
  back with them all off, the run ends "It is not one of the newest mods" with a button to hunt the same fault over
  every mod. If nothing falls in the window, the page says so and the hunt button tests every mod; if the window
  empties between drawing the page and the click, the confirmation says so and offers the full hunt.
