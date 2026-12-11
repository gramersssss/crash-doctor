using System.Text.Json.Serialization;

namespace CrashDoctor.Engine;

// The data contract between the engine and the interface (ui/index.html). Property names are camelCase on the wire.

public sealed class Report
{
    /// <summary>
    /// Which build produced this report, e.g. "0.5.1+745f2d4...". The support model is "post the saved report",
    /// and without this there is no way to tell whether a report came from the current version or one from three
    /// releases ago. It cannot be added retroactively: every report made before this existed is unattributable.
    /// </summary>
    public string AppVersion { get; set; } = App.Version;
    public DateTime GeneratedAt { get; set; } = DateTime.Now;
    public GameInfo Game { get; set; } = new();
    public SystemInfo System { get; set; } = new();
    public ModsSummary Mods { get; set; } = new();
    public Session? Latest { get; set; }
    public List<Session> Sessions { get; set; } = new();
    public List<HealthItem> Health { get; set; } = new();
    public List<CrashGroup> CrashGroups { get; set; } = new();   // the distinct bugs behind all the crashes
    public List<KnowledgeHit> Knowledge { get; set; } = new();   // what the messages in the evidence are known to mean
    public BisectView? Bisect { get; set; }                      // the guided hunt, when one is running
    public FindItInfo? FindIt { get; set; }                      // what Find it keeps together and keeps on (FindIt.cs)
    public List<ModRow> ModsList { get; set; } = new();
    public List<Requirement> Requirements { get; set; } = new();
    public Dictionary<string, string> Settings { get; set; } = new();
    public List<GraphicsOption> Graphics { get; set; } = new();       // the game's graphics options, editable ones marked
    public List<ProfileSummary> Profiles { get; set; } = new();       // saved graphics profiles
    public DateTime? SettingsBackup { get; set; }                     // newest backup an Undo would restore
    public ArchiveSummary? Archive { get; set; }                      // crash logs kept before the game rotates them
    public VramLogSummary? VramLogs { get; set; }                     // video memory recorded while the game ran
    public LogClearSummary? GameLogs { get; set; }                    // logs in the game folder, and the last clearing (LogCleaner.cs)
    public HistorySummary? History { get; set; }                      // what Crash Doctor remembers, and the last "Clear history" (History.cs)
    public Session? LatestSettled { get; set; }                       // the newest crash, when it looks settled and so is not Latest
    public UpdateInfo? Update { get; set; }                           // the opt-in update check's last result (Updates.cs)
    public bool? AskBeforeUnlink { get; set; }                        // Find it's Remove asks first (config.json); null in a saved report
    public List<Change> RecentChanges { get; set; } = new();          // what changed since the last clean session, up to now
    public DateTime? RecentChangesSince { get; set; }
    public string? RecentChangesNote { get; set; }
    public List<string> NewCrashes { get; set; } = new();             // crash session ids the user has not seen yet, newest first
    public List<SettingsNote> SettingsNotes { get; set; } = new();
    public List<string> Warnings { get; set; } = new();   // things the scan could not read
    public string? Privacy { get; set; }                 // what was removed from a saved copy, shown in the page
}

// All the crashes that faulted at one identical instruction. This is what turns a pile of crashes into a small
// number of separate problems, each of which can be chased, fixed or ruled out on its own.
public sealed class CrashGroup
{
    public string Signature { get; set; } = "";   // includes the build; two builds are two groups, deliberately
    public string Fault { get; set; } = "";       // the readable half
    public string? Build { get; set; }
    public int OtherBuilds { get; set; }          // same offset seen under this many other builds
    public string? BuildNote { get; set; }
    public string Exception { get; set; } = "";
    public string Plain { get; set; } = "";
    public string? Symbol { get; set; }           // the faulting function by name, when Advanced Crash Reporter saw it
    public int Count { get; set; }
    public DateTime FirstSeen { get; set; }
    public DateTime LastSeen { get; set; }
    public bool Current { get; set; }             // seen since the most recent clean session; still happening
    public string? Injector { get; set; }
    public int InjectorSessions { get; set; }     // how many of Count had it, so the correlation is visible
    public List<string> SessionIds { get; set; } = new();
    // What a Find it run on this fault would demand of a clean run, shown before anyone commits to one (Bisect.Threshold)
    public int MinutesToBeat { get; set; }
    public string? ThresholdNote { get; set; }
    public int TimedCrashes { get; set; }
}

// Everything the interface needs to render a bisect run. All the wording is decided in the engine so the reasoning
// and the words describing it cannot drift apart.
public sealed class BisectView
{
    public string Id { get; set; } = "";
    public string Signature { get; set; } = "";
    public string Status { get; set; } = "running";
    public string Headline { get; set; } = "";
    public string Detail { get; set; } = "";
    public int MinutesToBeat { get; set; }
    public string? ThresholdNote { get; set; }   // where MinutesToBeat came from, and whether it was capped
    public int Candidates { get; set; }
    public int Cleared { get; set; }
    public int StepNumber { get; set; }
    public int StepsLeft { get; set; }
    public bool Ready { get; set; }        // what is deployed matches what the step asked for
    public bool Playing { get; set; }      // the step is set up and waiting on a play session
    public string? Culprit { get; set; }
    public List<string> Off { get; set; } = new();       // the mods this step wants disabled
    public List<string> TurnOff { get; set; } = new();   // of those, still enabled
    public List<string> TurnOn { get; set; } = new();    // wrongly disabled, would spoil the test
    public List<string> History { get; set; } = new();
    // 0.8.2: groups, pins, "continue with my current setup" (FindIt.cs)
    public Dictionary<string, string> OffWhy { get; set; } = new();   // mod -> "needs X": on the list because it needs a mod being switched off
    public List<string> Kept { get; set; } = new();       // pinned, or needed by a pinned mod: never switched off in this run
    public List<string> Broken { get; set; } = new();     // "A needs B, which is off": the game may not load like this
    public bool Continued { get; set; }                   // this round is the player's own setup
    // 0.8.3: a hunt over only the recently installed or updated mods
    public string? Scope { get; set; }                    // "only mods installed or updated since ..."
    public string? ScopeNote { get; set; }                // the first round's question: is it one of them at all
    public bool Widen { get; set; }                       // it was none of them: offer a hunt over every mod
}

public sealed class GameInfo
{
    public string Name { get; set; } = "Cyberpunk 2077";
    public string Version { get; set; } = "";
    public string? PreviousVersion { get; set; }   // set when the game changed build recently (GameUpdate.cs)
    public DateTime? UpdatedAt { get; set; }
    public string Store { get; set; } = "";
    public string Path { get; set; } = "";
    public string FileVersion { get; set; } = "";
    public bool Running { get; set; }
}

public sealed class SystemInfo
{
    public string Gpu { get; set; } = "";
    public int VramGB { get; set; }
    public string Driver { get; set; } = "";
    public DateTime? DriverDate { get; set; }
    public int RamGB { get; set; }
    public string Os { get; set; } = "";
    public string Machine { get; set; } = "";
    public bool Laptop { get; set; }
    public string? Platform { get; set; }      // "proton" under Proton/Wine (Wine.cs); absent on Windows
}

public sealed class HistorySummary
{
    public int Sessions { get; set; }             // remembered in history.json
    public int Crashes { get; set; }              // of those, the ones that did not end normally
    public DateTime? ClearedAt { get; set; }      // crashes before this are hidden
    public bool CanUndo { get; set; }             // the copy taken when clearing is still there
}

public sealed class ModsSummary
{
    public int Installed { get; set; }
    public int Enabled { get; set; }
    // mods from the game's own mod menu (mod.io), counted apart: no mod manager handles them (Modio.cs)
    public int Modio { get; set; }
    public int ModioEnabled { get; set; }
    public string Manager { get; set; } = "manual";
    // "mods" when a mod manager told us what is installed. "pieces" when there is none: then every .archive, .xl,
    // CET folder, plugin folder and script folder is its own row, and one mod is usually several of those. Measured
    // on a 171-mod Vortex install read as if it had no manager: 373 rows, 2.2 times too many - the same ratio a
    // user reported (925 shown, 452 in their manager). Grouping by name cannot repair it (best attempt: 295 rows
    // and seven groups that glued different mods together), so the page says what the number is instead.
    public string Counted { get; set; } = "mods";
    public List<string> Frameworks { get; set; } = new();
    public string? Mo2Instance { get; set; }      // the Mod Organizer 2 instance read, and its profile
    public string? Mo2Profile { get; set; }
}

public enum EndKind { Clean, Gpu, Vram, Script, Engine, Unknown, Running, Hang }

public sealed class Session
{
    public string Id { get; set; } = "";
    public DateTime Start { get; set; }
    public DateTime? End { get; set; }
    public double Minutes { get; set; }
    public EndKind EndKind { get; set; }   // serialized camelCase by Scanner.Json: clean | gpu | vram | script | engine | unknown | running | hang
    public string Verdict { get; set; } = "";
    public int Confidence { get; set; }          // 0..3
    public bool Partial { get; set; }            // only a crash report exists; the session log has been rotated away
    public bool DurationKnown { get; set; } = true;
    public bool EndFromActivity { get; set; }    // no shutdown or crash on record; End = the last line any log wrote (a lower bound)
    public string? District { get; set; }
    public string? Quest { get; set; }
    // From the save the game writes into every crash report (attch\metadata.9.json, 0.8.3): the quest step V was on,
    // readable ("Send in the Clowns - Meet Ozob"), and whether V was in a vehicle (the telemetry's Streaming/MountState).
    public string? QuestStep { get; set; }        // the game's own path, e.g. "quests/minor_quest/mq035_ozob/mq035_ozob/02_meet_ozob"
    public string? QuestName { get; set; }
    public bool? Mounted { get; set; }
    // The signature of a repeating fault with nothing logged: the page offers Find it for it (Clues.SayFindIt)
    public string? FindItPush { get; set; }
    public List<Evidence> Evidence { get; set; } = new();
    public List<Suspect> Suspects { get; set; } = new();
    public Dictionary<string, string> SettingsAtCrash { get; set; } = new();
    // From the crash report folder the engine writes next to every crash (see CrashReports.cs).
    public int? VramUsedMB { get; set; }
    public int? VramTotalMB { get; set; }
    public string? Exception { get; set; }        // e.g. "EXCEPTION_ACCESS_VIOLATION (0xC0000005)"
    // From the minidump. Same signature means the same bug, however different the logs around it look.
    public string? Signature { get; set; }        // identity, build included: "Cyberpunk2077.exe+0x2A41E06@3.0.80.51928"
    public string? Fault { get; set; }            // the readable half: "Cyberpunk2077.exe+0x2A41E06"
    public string? Build { get; set; }            // build of the faulting module the offset was measured in
    public string? FaultingModule { get; set; }
    public string? Symbol { get; set; }           // the faulting function by name, from Advanced Crash Reporter
    public string? AcrFile { get; set; }          // ACR's report for this crash, when it wrote one
    public string? Injector { get; set; }         // a trainer / cheat tool found inside the game process
    public string? Position { get; set; }         // where the player was standing
    public string? Screenshot { get; set; }       // the frame the game was showing when it died
    public List<AreaMod> AreaMods { get; set; } = new();  // mods rewriting the ground the player was on
    public int AreaSectors { get; set; }                  // distinct map sectors that streamed in around them
    public List<RuledOut> RuledOut { get; set; } = new();  // looked suspicious, eliminated by the clean sessions
    // Video memory recorded by Crash Doctor while this session ran (see VramMonitor.cs). Re-read from its CSV on
    // every scan rather than trusted from history, so a recording that is still being written keeps updating.
    public VramLogView? VramLog { get; set; }
    // What changed between the last session that ended normally and this crash (Changes.cs). Facts, not suspects.
    public List<Change> Changes { get; set; } = new();
    public DateTime? ChangesSince { get; set; }   // when that clean session ended; null when there is none to compare with
    public string? ChangesNote { get; set; }
    // Worked out again on every scan, never trusted from history (Settle.cs): the normal sessions played since this
    // crash, and - when what it was blamed on has changed since and the game has ended normally after that - why it
    // looks settled. A settled crash stops being the headline; it is still listed with the rest.
    public int CleanSince { get; set; }
    public DateTime? CleanSinceLast { get; set; }
    public string? Settled { get; set; }
    [JsonIgnore] public string? Red4extLog { get; set; }
    [JsonIgnore] public DateTime? CrashTime { get; set; }
    [JsonIgnore] public string? EngineMessage { get; set; }
    [JsonIgnore] public string? CrashFile { get; set; }
    [JsonIgnore] public bool NothingNamed { get; set; }   // no log, no driver and no mod's code named anything for this crash
}

// Something that looked like a lead and was eliminated because it also happens in sessions that end cleanly.
// Showing this is half the value: knowing what is NOT the cause is what stops people disabling mods at random.
public sealed class RuledOut
{
    public string Mod { get; set; } = "";
    public string Why { get; set; } = "";
}

// One mod that was patching the map sectors streaming in around the player when the game died.
public sealed class AreaMod
{
    public string Mod { get; set; } = "";
    public string File { get; set; } = "";        // the .xl doing the patching
    public int Sectors { get; set; }              // how many of the sectors here it rewrites
    public int SharedWith { get; set; }           // how many other mods edit at least one of the same sectors
    public bool Failing { get; set; }             // ArchiveXL reported its patch did not fit this session
    public string? Note { get; set; }
}

public sealed class Evidence
{
    public int TMinus { get; set; }              // seconds before the crash (0 = at the crash)
    public string Source { get; set; } = "";     // e.g. "CET · DualSense Support"
    public string Text { get; set; } = "";
    public bool Hit { get; set; }                // highlighted as the key clue
    [JsonIgnore] public DateTime At { get; set; }
    [JsonIgnore] public string? Mod { get; set; }
}

public sealed class Suspect
{
    public string Mod { get; set; } = "";
    public string Level { get; set; } = "medium"; // high | medium | low
    public string Why { get; set; } = "";
    public List<UiAction> Actions { get; set; } = new();
}

public sealed class UiAction
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public UiAction() { }
    public UiAction(string id, string label) { Id = id; Label = label; }
}

public sealed class HealthItem
{
    public string Severity { get; set; } = "info"; // high | medium | low | info
    public string Title { get; set; } = "";
    public string Detail { get; set; } = "";
    public string? Mod { get; set; }
    /// <summary>
    /// Two or three words for the chip in the mods table, e.g. "plugin not loading". The title is a sentence and
    /// belongs in the Health list; squeezed into a table cell it truncates to nonsense. Any item that names a Mod
    /// should set this; without it the table falls back to a cut-off title.
    /// </summary>
    public string? Flag { get; set; }
    public UiAction? Action { get; set; }
}

public sealed class ModRow
{
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string Type { get; set; } = "";
    public string Status { get; set; } = "enabled";
    public string? NexusId { get; set; }
    public string? Source { get; set; }      // "mod.io" for the game's own mod menu; null for everything a mod manager or the game folder holds
    public string? ModioId { get; set; }
    public List<ModFlag> Flags { get; set; } = new();
    // the words of its name and file names (Clues.WordsOf), for "what were you doing" on the page; null in a saved copy
    public string? Words { get; set; }
    [JsonIgnore] public string Folder { get; set; } = "";
    [JsonIgnore] public List<string> Files { get; set; } = new();
}

public sealed class ModFlag
{
    public string Label { get; set; } = "";
    public string Level { get; set; } = "low";
    public string? Detail { get; set; }
    public string? SessionId { get; set; }   // the crash this came from, so the flag can be opened
    public string? When { get; set; }        // human date of that crash
}

public sealed class Requirement
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Version { get; set; }
    public string Status { get; set; } = "unknown"; // ok | missing | outdated | optional | unknown
    public string Detail { get; set; } = "";
    public List<string> NeededBy { get; set; } = new();
    public int NeededByCount { get; set; }        // kept when the names are withheld from a saved copy
    public bool DirectInstall { get; set; }
    public string? Url { get; set; }
}

public sealed class SettingsNote
{
    public string Level { get; set; } = "low";
    public string Title { get; set; } = "";
    public string Detail { get; set; } = "";
}
