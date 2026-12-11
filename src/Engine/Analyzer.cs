using System.Text.RegularExpressions;

namespace CrashDoctor.Engine;

// Turns collected facts into sessions, verdicts, suspects and health items.
//
// Every sentence is a token (Lang.cs): L.T("key", args) here, the words in ui\lang\<code>.json. Sentences that are
// added one after another go through L.Cat, which joins them the way the reader's language does.
public static class Analyzer
{
    const int EvidenceWindowSeconds = 120;
    const int DriverWindowSeconds = 30;

    public static void Analyze(CollectedData d, Report r)
    {
        ResolveNames(d);
        // "Clear history" (History.cs): crashes from before it are gone from the scan as well as from history.json, or
        // the game's own crash reports would bring them straight back. Normal sessions stay - they warn about nothing.
        var clearedAt = History.ClearedAt;
        if (clearedAt != null) d.CrashReports.RemoveAll(c => c.At < clearedAt.Value);
        var sessions = BuildSessions(d).Where(s => !History.Hidden(s, clearedAt)).ToList();
        VramLogs.Attach(d.VramLogs, sessions);
        // Nothing may be ranked until we know what this install does when it is NOT crashing.
        var elimination = Elimination.Build(d, sessions);
        foreach (var s in sessions) Judge(d, s, sessions, elimination);
        foreach (var s in sessions) SayWhenNothingSurvived(s, elimination);
        foreach (var s in sessions) SayAfterGameUpdate(d, s);
        r.CrashGroups = GroupBySignature(d, sessions);
        foreach (var g in r.CrashGroups) NoteGroupOnSessions(g, sessions);
        // repeating crashes at one quest step, the mods that mention it, and Find it for a fault nothing names (Clues.cs)
        Clues.SayQuestStep(d, r.CrashGroups, sessions);
        Clues.SayFindIt(r.CrashGroups, sessions);
        var merged = History.Merge(sessions, History.Load().Where(s => !History.Hidden(s, clearedAt)).ToList());
        // remembered sessions carry whatever recording they had when saved; refresh from the files that still exist
        VramLogs.Attach(d.VramLogs, merged);
        // What is different between this install and the one that last played without a problem. Done for every
        // crash on every scan: Vortex's history and file times cover remembered crashes whose logs have rotated, and
        // the plugin-version diff comes back for any whose logs still exist. Cheap, and it means a wording fix or a
        // new source reaches old crashes too instead of freezing whatever was written into history the first time.
        foreach (var s in merged.Where(x => x.EndKind is not (EndKind.Clean or EndKind.Running))) CompareWithLastClean(d, s, merged);
        // what has happened since each crash, worked out fresh: a remembered verdict is true about its night, not about now
        Settle.All(d, merged);
        History.Save(merged);
        r.Sessions = merged;
        // and the same question for right now, for the no-crash screen: what has changed since the last clean session
        var latestClean = merged.Where(x => x.EndKind == EndKind.Clean && x.End != null).OrderByDescending(x => x.End).FirstOrDefault();
        var latestLog = d.Red4ext.OrderByDescending(x => x.Start).FirstOrDefault();
        r.RecentChangesSince = latestClean?.End;
        r.RecentChanges = latestClean == null ? new() : ChangeLog.Between(d, latestClean.End!.Value, DateTime.Now, ChangeLog.LogOf(d, latestClean), latestLog);
        r.RecentChangesNote = ChangeLog.Note(d, r.RecentChanges, r.RecentChangesSince, forCrash: false);
        // the first page leads with the newest crash - unless it looks settled, and then with the clean bill of health,
        // which names that crash and why (Settle.cs)
        var newestCrash = merged.Where(s => s.EndKind is not (EndKind.Clean or EndKind.Running)).OrderByDescending(s => s.Start).FirstOrDefault();
        if (newestCrash?.Settled != null) r.LatestSettled = newestCrash; else r.Latest = newestCrash;
        r.Health = Health(d, merged, elimination, r);
        r.SettingsNotes = SettingsNotes(d, merged);
    }

    // Cluster crashes by the instruction that faulted. Deterministic, needs no interpretation, and it is the only
    // thing here that can say with certainty that two crashes are - or are not - the same problem.
    static List<CrashGroup> GroupBySignature(CollectedData d, List<Session> sessions)
    {
        var lastClean = sessions.Where(x => x.EndKind == EndKind.Clean).Select(x => x.Start).DefaultIfEmpty(DateTime.MinValue).Max();
        var groups = new List<CrashGroup>();
        foreach (var grp in sessions.Where(x => x.Signature != null).GroupBy(x => x.Signature!))
        {
            var list = grp.OrderBy(x => x.Start).ToList();
            var withReport = list.Select(x => d.CrashReports.FirstOrDefault(c => x.CrashTime != null && Math.Abs((c.At - x.CrashTime.Value).TotalSeconds) <= 90)).FirstOrDefault(c => c?.Dump != null);
            groups.Add(new CrashGroup
            {
                Signature = grp.Key,
                Fault = list[0].Fault ?? grp.Key,
                Build = list[0].Build,
                Exception = withReport?.Dump?.ExceptionName ?? "",
                Plain = withReport?.Dump?.Plain ?? "",
                Symbol = list.Select(x => x.Symbol).FirstOrDefault(x => x != null),
                Count = list.Count,
                FirstSeen = list[0].Start,
                LastSeen = list[^1].Start,
                Current = list[^1].Start > lastClean,
                Injector = list.Select(x => x.Injector).FirstOrDefault(x => x != null),
                InjectorSessions = list.Count(x => x.Injector != null),
                SessionIds = list.Select(x => x.Id).ToList(),
            });
        }
        // The same offset under two builds is two groups, because after a game patch it is two different
        // instructions. Say so rather than leaving someone to wonder why one fault is listed twice.
        foreach (var byFault in groups.GroupBy(g => g.Fault))
        {
            var builds = byFault.Select(g => g.Build).Distinct().ToList();
            if (builds.Count < 2) continue;
            foreach (var g in byFault)
            {
                g.OtherBuilds = builds.Count - 1;
                g.BuildNote = L.T("group.buildNote", L.List(builds.Where(b => b != g.Build).Select(b => b ?? L.T("word.unknownBuild")).ToList()));
            }
        }
        return groups.OrderByDescending(g => g.Count).ThenByDescending(g => g.LastSeen).ToList();
    }

    // Tell each crash how many others share its exact fault. A repeat is a pattern; a one-off is probably not worth
    // chasing, and saying which is which up front is most of the value.
    static void NoteGroupOnSessions(CrashGroup g, List<Session> sessions)
    {
        if (g.Count < 2) return;
        foreach (var s in sessions.Where(x => g.SessionIds.Contains(x.Id)))
            // Every freeze ends at the same instruction - the engine's watchdog - so the same address says the game
            // keeps freezing, not that each freeze has one cause. Saying "one repeating problem" there would be wrong.
            s.Verdict = s.EndKind == EndKind.Hang
                ? L.Cat(s.Verdict, L.P("verdict.repeatHang", g.Count, L.Date(g.FirstSeen), L.Date(g.LastSeen)))
                : L.Cat(s.Verdict, g.OtherBuilds > 0 && g.Build != null
                ? L.P("verdict.repeatFaultBuild", g.Count, g.Fault, g.Build, L.Date(g.FirstSeen), L.Date(g.LastSeen))
                : L.P("verdict.repeatFault", g.Count, g.Fault, L.Date(g.FirstSeen), L.Date(g.LastSeen)));
    }

    // A crash with no surviving suspect is a legitimate outcome, not a hole to paper over. When elimination has
    // cleared everything, the verdict must stop implying a culprit and hand over a concrete next step instead.
    static void SayWhenNothingSurvived(Session s, Elimination el)
    {
        if (s.EndKind is EndKind.Clean or EndKind.Running || s.Suspects.Count > 0 || s.Verdict.Length == 0) return;
        if (s.RuledOut.Count > 0)
        {
            var mods = s.RuledOut.Select(r => r.Mod).Distinct().ToList();
            s.Verdict = L.Cat(s.Verdict, L.P("verdict.ruledOutAll", mods.Count, L.List(mods)));
            if (s.Confidence > 1) s.Confidence = 1;
        }
        else if (el.HasBaseline) s.Verdict = L.Cat(s.Verdict, L.T("verdict.noModStandsOut"));
    }

    // A crash after a game update, before every framework has shown it runs on the new build, says so. That is the
    // likeliest reason of all the night after a patch, and the one a mod-by-mod hunt would never find.
    static void SayAfterGameUpdate(CollectedData d, Session s)
    {
        if (d.GameChange is not { } c || !c.Newer) return;
        if (s.EndKind is EndKind.Clean or EndKind.Running || s.Start < c.At.AddMinutes(-1)) return;
        if (!GameUpdate.FrameworksBehind(d.FrameworkChecks)) return;
        s.Verdict = L.Cat(s.Verdict, L.T("verdict.afterUpdate", c.To));
    }

    // Map raw event owners (CET folder, .xl file, dll) to mod display names once, up front.
    static void ResolveNames(CollectedData d)
    {
        foreach (var e in d.Events)
        {
            if (e.Source.StartsWith("CET · ") && e.Mod != null) { var owner = d.Mods.OwnerOfCetMod(e.Mod); if (owner != null) { e.Mod = owner; e.Source = "CET · " + owner; } }
            else if (e.Source == "ArchiveXL" && e.Mod != null && e.Mod.EndsWith(".xl", StringComparison.OrdinalIgnoreCase)) { var owner = d.Mods.OwnerOfXl(e.Mod); if (owner != null) e.Mod = owner; }
            else if (e.Kind == "appcrash" && e.Mod != null) { var owner = OwnerOfDll(d, e.Mod); if (owner != null) e.Mod = owner; }
        }
    }

    // ---------- sessions ----------
    /// <summary>A crash Windows or Advanced Crash Reporter recorded within a minute of a RED4ext log's last line.</summary>
    static DateTime? DeathNear(CollectedData d, Red4extSession x)
    {
        var from = x.LastLineAt.AddSeconds(-5); var to = x.LastLineAt.AddSeconds(60);
        var times = d.Events.Where(e => e.Kind == "appcrash" && e.At >= from && e.At <= to).Select(e => e.At)
                     .Concat(d.AcrReports.Where(a => a.Kind == "crash" && a.At >= from && a.At <= to).Select(a => a.At)).ToList();
        return times.Count > 0 ? times.Min() : null;
    }

    /// <summary>The version a plugin announced in its own log at the start of a session ("ArchiveXL 1.27.5 is starting...").</summary>
    static string? StartingVersion(CollectedData d, string plugin, DateTime from, DateTime to) =>
        d.Events.Where(e => e.At >= from.AddSeconds(-5) && e.At <= to.AddSeconds(5))
                .Select(e => Regex.Match(e.Text, "^" + Regex.Escape(plugin) + @" v?(\d+\.\d+(?:\.\d+)?) is starting", RegexOptions.IgnoreCase))
                .FirstOrDefault(m => m.Success)?.Groups[1].Value;

    static List<Session> BuildSessions(CollectedData d)
    {
        var list = new List<Session>();
        var red = d.Red4ext.OrderBy(x => x.Start).ToList();
        var gameRunning = GameLocator.GameRunning();
        for (int i = 0; i < red.Count; i++)
        {
            var x = red[i]; var next = i + 1 < red.Count ? red[i + 1].Start : (DateTime?)null;
            var s = new Session { Id = "s" + x.Start.ToString("yyyyMMddHHmmss"), Start = x.Start, Red4extLog = x.File };
            if (x.CleanShutdown != null) { s.EndKind = EndKind.Clean; s.End = x.CleanShutdown; }
            else if (x.CrashAt != null) { s.End = x.CrashAt; s.CrashTime = x.CrashAt; s.EngineMessage = x.CrashMessage; s.CrashFile = x.CrashFile; s.EndKind = IsGpuMessage(x.CrashMessage) ? EndKind.Gpu : EndKind.Engine; }
            else
            {
                var cr = d.CrashReporterTimes.Where(t => t >= x.Start && (next == null || t < next)).OrderBy(t => t).FirstOrDefault();
                if (cr != default) { s.End = cr; s.CrashTime = cr; s.EndKind = EndKind.Unknown; }
                // the log stops while RED4ext loads a plugin, and Windows or Advanced Crash Reporter recorded a crash
                // seconds later: the game died in that plugin's start-up (22 Oct 2026, ArchiveXL 1.27.5 on game 2.5)
                else if (x.DiedLoading != null && !(i == red.Count - 1 && gameRunning) && DeathNear(d, x) is DateTime died)
                { s.End = died; s.CrashTime = died; s.EndKind = EndKind.Unknown; }
                else if (i == red.Count - 1 && gameRunning) { s.EndKind = EndKind.Running; }
                else if (LastActivity(d, x.Start, next) is DateTime seen && seen > x.LastWrite.AddSeconds(30))
                {
                    // Closed without a shutdown or a crash. RED4ext stopped writing ~12 s in, which made these read as
                    // 0.2-minute sessions (28 Sep); the other logs kept going until the game went away.
                    s.End = seen; s.EndKind = EndKind.Unknown; s.EndFromActivity = true;
                }
                // a log that stops on "Loading plugin ..." ended at its last line, whenever the file itself was last touched
                else { s.End = x.DiedLoading != null && x.LastLineAt != default ? x.LastLineAt : x.LastWrite; s.EndKind = EndKind.Unknown; s.DurationKnown = false; }
            }
            var end = s.End ?? DateTime.Now;
            s.Minutes = Math.Max(0, (end - s.Start).TotalMinutes);
            list.Add(s);
        }
        // crash reports with no session log left: a partial session, time known, length unknown
        foreach (var t in d.CrashReporterTimes)
            if (!list.Any(s => s.Start <= t && (s.End ?? DateTime.Now).AddMinutes(1) >= t))
                list.Add(new Session { Id = "c" + t.ToString("yyyyMMddHHmmss"), Start = t, End = t, CrashTime = t, EndKind = EndKind.Unknown, Minutes = 0, Partial = true, DurationKnown = false });
        return list;
    }

    // The last sign of the game running in [start, next): a line from CET or ArchiveXL, or the end of Crash Doctor's own
    // video memory recording for this session. Null when nothing wrote after start-up.
    static DateTime? LastActivity(CollectedData d, DateTime start, DateTime? next)
    {
        DateTime? last = null;
        foreach (var t in d.ActivitySeconds)
            if (t >= start && (next == null || t < next) && (last == null || t > last)) last = t;
        foreach (var v in d.VramLogs)
            if (!v.Live && v.Start >= start.AddMinutes(-2) && (next == null || v.Start < next) && (last == null || v.End > last)) last = v.End;
        return last;
    }

    // What changed between the last session that ended normally and this crash (Changes.cs). The pool decides which
    // clean session counts: fresh sessions for the first pass, everything remembered for the second. A crash whose
    // clean predecessor is older than the history read for this scan gets an honest "no comparison" rather than an
    // empty list that would read as "nothing changed".
    static void CompareWithLastClean(CollectedData d, Session s, List<Session> pool)
    {
        var lastClean = pool.Where(x => x.EndKind == EndKind.Clean && x.End != null && x.End < s.Start).OrderByDescending(x => x.End).FirstOrDefault();
        var to = s.CrashTime ?? s.End ?? s.Start;
        s.ChangesSince = lastClean?.End;
        s.Changes = new();
        if (lastClean == null) { s.ChangesNote = ChangeLog.Note(d, s.Changes, null, forCrash: true); return; }
        if (lastClean.End < d.Since)
        {
            s.ChangesNote = L.T("changes.tooOld", L.Date(lastClean.End!.Value), Math.Round((DateTime.Now - d.Since).TotalDays));
            return;
        }
        s.Changes = ChangeLog.Between(d, lastClean.End!.Value, to, ChangeLog.LogOf(d, lastClean), ChangeLog.LogOf(d, s));
        s.ChangesNote = ChangeLog.Note(d, s.Changes, s.ChangesSince, forCrash: true);
    }

    static bool IsGpuMessage(string? m) => m != null && (m.Contains("Gpu Crash", StringComparison.OrdinalIgnoreCase) || m.Contains("DXGI_ERROR", StringComparison.OrdinalIgnoreCase) || m.Contains("device removed", StringComparison.OrdinalIgnoreCase));

    // ---------- verdict per session ----------
    static void Judge(CollectedData d, Session s, List<Session> all, Elimination el)
    {
        var fg = d.Settings.TryGetValue("FrameGeneration", out var fgv) && fgv != "Off";
        var rt = SettingOn(d, "RayTracing"); d.Settings.TryGetValue("RayTracedLighting", out var rtlRaw);
        var rtl = Gfx(rtlRaw);
        var settingsKnown = !(s.CrashTime != null && d.SettingsWritten != null && d.SettingsWritten > s.CrashTime.Value.AddMinutes(1));

        if (s.EndKind == EndKind.Clean) { s.Verdict = L.T("verdict.cleanExit", L.Dur(s.Minutes)); s.Confidence = 3; return; }
        if (s.EndKind == EndKind.Running) { s.Verdict = L.T("verdict.running"); s.Confidence = 3; return; }
        // No crash and no shutdown, only the last line some log wrote. Whatever was logged just before that is not
        // "what was happening when it crashed", so none of the crash analysis below applies.
        if (s.EndFromActivity && s.End is DateTime lastSeen)
        {
            var reset = d.Events.Any(e => e.Kind == "power" && e.At >= lastSeen && e.At <= lastSeen.AddMinutes(20));
            s.Verdict = reset
                ? L.T("verdict.pcDownAfter", L.Dur(s.Minutes))
                : L.T("verdict.noRecordAfter", L.Dur(s.Minutes), L.Date(lastSeen, "t"));
            s.Confidence = reset ? 2 : 1;
            return;
        }

        var crashAt = s.CrashTime ?? s.End ?? s.Start;
        var report = s.CrashTime == null ? null : d.CrashReports.FirstOrDefault(c => Math.Abs((c.At - s.CrashTime.Value).TotalSeconds) <= 90);
        if (report != null)
        {
            if (report.VramKnown) { s.VramUsedMB = report.VramUsedMB; s.VramTotalMB = report.VramTotalMB; }
            s.Exception = report.Exception; s.Position = report.Position; s.Screenshot = report.Screenshot;
            // where V was in the story, from the save inside the crash report (Clues.cs)
            s.QuestStep = report.QuestEntry; s.QuestName = Clues.QuestStepName(report.QuestEntry); s.Mounted = report.Mounted;
            if (report.Dump is { } dump)
            {
                s.Signature = dump.Signature;
                s.Fault = dump.Fault;
                s.Build = dump.ModuleVersion;
                s.FaultingModule = dump.FaultingModule;
                s.Injector = MiniDump.InjectorIn(dump.Modules);
                if (dump.Fault != null) s.Exception = dump.ExceptionName + " @ " + dump.Fault;
            }
        }
        // Advanced Crash Reporter's report for this crash, when it is installed (AdvancedCrashReporter.cs): the name of the
        // function that faulted, and whose native code was running on the thread that died.
        var winCrash = d.Events.Any(e => e.Kind == "appcrash" && Math.Abs((e.At - crashAt).TotalSeconds) <= 60);
        var acr = s.CrashTime == null && !winCrash ? null : AdvancedCrashReporter.For(d, crashAt, report?.Dir, s.Partial ? crashAt.AddMinutes(-30) : s.Start);
        if (acr != null)
        {
            s.AcrFile = acr.File; s.Symbol = acr.Symbol;
            if (s.Fault == null && acr.Module != null) s.Fault = acr.Module + "+0x" + acr.Offset;
        }
        // The card was full. The engine needs headroom for transient allocations, so failures start well before 100 %:
        // crashes have been observed from about 90 % up. The driver also reports more than the card holds once it has
        // spilled into system memory, which is worse, not better.
        var vramTight = report != null && report.VramKnown && report.VramRatio >= 0.90;
        var vramOver = report != null && report.VramKnown && report.VramUsedMB >= report.VramTotalMB;
        var badRead = report?.Exception != null && report.Exception.Contains("ACCESS_VIOLATION", StringComparison.OrdinalIgnoreCase);
        // Changing graphics settings makes the engine tear down and rebuild its render targets, which is the single
        // largest memory spike a session ever sees. On a card that is already close to full it is a common way to fall over.
        s.AreaMods = AreaMods(d, s, crashAt);
        s.AreaSectors = d.SectorPatches.Where(x => x.At <= crashAt.AddSeconds(2) && x.At >= crashAt.AddSeconds(-60))
                                       .Select(x => x.Sector).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var failingHere = s.AreaMods.Where(a => a.Failing).ToList();
        var settingsChanged = d.SettingsWritten is { } sw && s.CrashTime != null && sw <= s.CrashTime.Value.AddSeconds(5) && sw >= s.CrashTime.Value.AddMinutes(-5) && sw >= s.Start;
        var window = d.Events.Where(e => e.At <= crashAt.AddSeconds(5) && e.At >= crashAt.AddSeconds(-EvidenceWindowSeconds) && (s.Partial || e.At >= s.Start)).OrderBy(e => e.At).ToList();
        var driver = window.Where(e => e.Kind == "driver" && e.At >= crashAt.AddSeconds(-DriverWindowSeconds)).ToList();
        var appcrash = window.FirstOrDefault(e => e.Kind == "appcrash");
        var power = window.FirstOrDefault(e => e.Kind == "power");
        var sessionErrors = d.Events.Where(e => e.Kind == "error" && e.At >= (s.Partial ? crashAt.AddMinutes(-30) : s.Start) && e.At <= crashAt.AddSeconds(5)).ToList();
        var repeats = sessionErrors.GroupBy(Key).Where(g => g.Count() >= 5).Select(g => g.Key).ToHashSet();
        // Two independent noise tests: it repeats endlessly inside this session, or it also happens in sessions that
        // ended cleanly. Either way it cannot be the reason this one died, so it is kept out of the verdict entirely.
        bool IsNoise(LogEvent e) => repeats.Contains(Key(e)) || el.IsNoise(e);
        var scriptErrs = window.Where(e => e.Kind == "error" && !IsNoise(e)).ToList();
        var noiseErrs = window.Where(e => e.Kind == "error" && IsNoise(e)).GroupBy(e => e.Source).Select(g => g.OrderByDescending(e => e.At).First()).ToList();
        // Record what the clean sessions eliminated, so the interface can show what is NOT the cause.
        foreach (var e in noiseErrs)
        {
            var owner = e.Mod ?? e.Source.Replace("CET · ", "");
            var why = el.WhyRuledOut(owner);
            if (why != null && !s.RuledOut.Any(x => x.Mod == owner)) s.RuledOut.Add(new RuledOut { Mod = owner, Why = why });
        }
        var xlErrs = window.Where(e => e.Kind is "xl-error" or "xl-warning" && (crashAt - e.At).TotalSeconds <= 20 && !e.Text.StartsWith("[WorldStreaming] Some patches have not been applied")).ToList();
        var activity = window.Where(e => e.Kind == "activity").OrderByDescending(e => e.At).FirstOrDefault();

        foreach (var e in driver) s.Evidence.Add(Ev(e, crashAt, true));
        if (appcrash != null) s.Evidence.Add(Ev(appcrash, crashAt, true));
        var noisyMods = BrokenPluginMods(d);
        bool Noise(LogEvent e) => el.IsNoise(e) || noisyMods.Contains(e.Mod ?? e.Source.Replace("CET · ", ""));
        foreach (var e in scriptErrs.TakeLast(4)) s.Evidence.Add(Ev(e, crashAt, (crashAt - e.At).TotalSeconds <= 30 && !Noise(e)));
        foreach (var e in xlErrs.TakeLast(2)) s.Evidence.Add(Ev(e, crashAt, false));
        foreach (var e in noiseErrs.Take(2)) { var ev = Ev(e, crashAt, false); var n = sessionErrors.Count(x => x.Source == e.Source); ev.Text = ev.Text + "  " + L.P("ev.repeats", n); s.Evidence.Add(ev); }
        if (activity != null) s.Evidence.Add(Ev(activity, crashAt, false));
        if (power != null) s.Evidence.Add(Ev(power, crashAt, true));
        if (report != null && report.VramKnown) s.Evidence.Add(new Evidence { TMinus = 0, Source = L.T("src.crashVram"), Text = vramOver ? L.T("ev.crashVramOver", report.VramUsedMB, report.VramTotalMB, Pct(report.VramRatio)) : L.T("ev.crashVram", report.VramUsedMB, report.VramTotalMB, Pct(report.VramRatio)), Hit = vramTight });
        // Crash Doctor's own recording of the card through the session, when the window was open at the time. The crash
        // report gives the instant of death; this gives the run-up to it, and whether the card sat near the ceiling all along.
        if (s.VramLog is { } vl && vl.TotalMB > 0 && vl.Samples > 0)
        {
            var gap = Math.Max(0, (int)Math.Round((crashAt - vl.End).TotalSeconds));
            var lastRatio = (double)vl.LastMB / vl.TotalMB;
            s.Evidence.Add(new Evidence { TMinus = gap, Source = L.T("src.vramLog"), At = vl.End, Hit = lastRatio >= 0.90,
                Text = vl.MinutesAbove90 >= 1
                    ? L.T("ev.vramLogAbove", Pct(vl.Peak), Pct(vl.Median), Math.Round(vl.MinutesAbove90), vl.LastMB, Pct(lastRatio))
                    : L.T("ev.vramLog", Pct(vl.Peak), Pct(vl.Median), vl.LastMB, Pct(lastRatio)) });
        }
        if (settingsChanged) s.Evidence.Add(new Evidence { TMinus = Math.Max(0, (int)Math.Round((crashAt - d.SettingsWritten!.Value).TotalSeconds)), Source = L.T("src.settings"), Text = L.T("ev.settingsChanged"), Hit = false, At = d.SettingsWritten!.Value });
        if (report?.Exception != null) s.Evidence.Add(new Evidence { TMinus = 0, Source = L.T("src.exception"), Text = report.Exception + (report.ExceptionDetail != null ? " — " + report.ExceptionDetail : ""), Hit = false });
        var acrMods = acr == null ? new List<(string name, AcrModule m)>() : acr.Running.Select(m => (name: OwnerOfDll(d, m.Name) ?? m.Name, m)).ToList();
        var acrModCode = acrMods.Where(x => x.m.Tag.StartsWith("MOD", StringComparison.OrdinalIgnoreCase)).ToList();
        if (acr != null) AddAcrEvidence(s, acr, acrMods.Select(x => x.name).Distinct().ToList(), crashAt);
        s.Evidence = s.Evidence.OrderByDescending(e => e.TMinus).ToList();
        if (settingsKnown) s.SettingsAtCrash = new Dictionary<string, string>(d.Settings);
        if (d.CrashInfo is { } ci && all.Where(x => x.CrashTime != null).OrderByDescending(x => x.CrashTime).FirstOrDefault() == s)
        {
            if (ci.TryGetProperty("district", out var dist)) s.District = Pretty(dist.GetString());
            if (ci.TryGetProperty("trackedQuest", out var q) && q.TryGetProperty("name", out var qn)) s.Quest = qn.GetString();
        }
        var partialNote = s.Partial ? L.T("verdict.partialNote") : "";

        // ---- rules, in order of certainty ----
        if (s.EndKind == EndKind.Gpu || driver.Count > 0)
        {
            s.EndKind = EndKind.Gpu; s.Confidence = 3;
            if (!settingsKnown) s.Verdict = L.T("verdict.gpuSettingsUnknown");
            else if (fg && rt) s.Verdict = L.T("verdict.gpuFgRt", rtl);
            else if (fg) s.Verdict = L.T("verdict.gpuFg");
            else if (rt) s.Verdict = L.T("verdict.gpuRt", rtl);
            else s.Verdict = L.T("verdict.gpuNone");
            if (vramTight) s.Verdict = L.Cat(s.Verdict, L.T(vramOver ? "verdict.gpuVramOver" : "verdict.gpuVramAt", report!.VramUsedMB, report.VramTotalMB));
            s.Verdict = L.Cat(s.Verdict, partialNote);
            if (settingsKnown && fg) s.Suspects.Add(new Suspect { Mod = rt ? L.T("suspect.fgRt.name", rtl) : L.T("suspect.fg.name"), Level = "high", Why = d.System.VramGB > 0 && d.System.VramGB <= 8 ? L.T("suspect.fg.small", d.System.VramGB) : L.T("suspect.fg.why"), Actions = { new UiAction("settings", L.T("act.seeSettings")) } });
            else if (settingsKnown && !rt) s.Suspects.Add(new Suspect { Mod = L.T("suspect.gpuHw.name"), Level = "medium", Why = L.T("suspect.gpuHw.why"), Actions = { new UiAction("open:driver", L.T("act.deviceManager")) } });
            else if (!settingsKnown) s.Suspects.Add(new Suspect { Mod = L.T("suspect.settingsThen.name"), Level = "medium", Why = L.T("suspect.settingsThen.why"), Actions = { new UiAction("settings", L.T("act.seeSettings")) } });
            return;
        }
        // ... unless the message is the watchdog's and ACR saw the freeze: that is a freeze, handled just below. (9 Nov 2026:
        // the author's two freezes while installing a menu mod read "Watchdog timeout! (120 seconds)" and were counted as "one
        // repeating problem, 7 times" with five older freezes - which every freeze is, since all end at the watchdog.)
        if (s.EndKind == EndKind.Engine && s.EngineMessage != null && !(acr != null && (acr.Watchdog || acr.Kind == "hang")))
        {
            s.Confidence = 2;
            if (s.EngineMessage.Contains("scripts", StringComparison.OrdinalIgnoreCase))
            {
                s.Verdict = L.T("verdict.scriptsNotLoaded");
                foreach (var w in d.RedscriptErrors.Take(3)) s.Evidence.Add(new Evidence { TMinus = 0, Source = "redscript", Text = w, Hit = true });
                s.Suspects.Add(new Suspect { Mod = L.T("suspect.redscript.name"), Level = "high", Why = L.T("suspect.redscript.why"), Actions = { new UiAction("open:redscript", L.T("act.openRedscriptLog")) } });
            }
            else s.Verdict = s.CrashFile != null ? L.T("verdict.engineStoppedIn", s.EngineMessage, Path.GetFileName(s.CrashFile)) : L.T("verdict.engineStopped", s.EngineMessage);
            AddScriptSuspects(d, s, scriptErrs, xlErrs, crashAt, el);
            return;
        }
        // A frozen game the engine's watchdog put down. Not a crash in the usual sense: nothing faulted, a thread stopped
        // moving and the engine ended the process after about two minutes. Only ACR can tell these apart from crashes.
        if (acr != null && (acr.Watchdog || acr.Kind == "hang"))
        {
            s.EndKind = EndKind.Hang; s.Confidence = acrMods.Count > 0 ? 2 : 1;
            var stalled = AdvancedCrashReporter.HangsBefore(d, acr).Select(h => h.StalledSeconds).Where(x => x != null).DefaultIfEmpty(acr.StalledSeconds).Max();
            s.Verdict = L.Cat(stalled is double sec ? L.T("verdict.hang", Math.Round(sec)) : L.T("verdict.hangNoTime"),
                              acrMods.Count > 0 ? L.T("verdict.hangRunning", L.List(acrMods.Select(x => x.name).Distinct().ToList())) : L.T("verdict.hangNoMod"),
                              partialNote);
            foreach (var (name, m) in acrMods.GroupBy(x => x.name).Select(g => g.First()))
                if (!s.Suspects.Any(x => x.Mod == name))
                    s.Suspects.Add(SuspectFor(d, name, m.Tag.StartsWith("OVERLAY", StringComparison.OrdinalIgnoreCase) ? "low" : "medium", m.Tag.StartsWith("OVERLAY", StringComparison.OrdinalIgnoreCase) ? L.T("suspect.acrOverlay") : L.T("suspect.acrHang")));
            AddScriptSuspects(d, s, scriptErrs, xlErrs, crashAt, el);
            return;
        }
        // ACR saw a mod's own native code executing on the thread that faulted. That is the strongest evidence a crash
        // can leave - a direct observation, not a correlation - so it outranks everything below except the GPU.
        if (acr != null && acr.Kind == "crash" && acrModCode.Count > 0 && !vramOver)
        {
            var (name, _) = acrModCode[0];
            s.EndKind = EndKind.Script; s.Confidence = acr.KilledGame ? 3 : 2;
            s.Verdict = L.Cat(L.T("verdict.acrModCode", name, acr.Where ?? ""), partialNote);
            s.Suspects.Add(SuspectFor(d, name, "high", L.T("suspect.acrRunning", acr.Where ?? "")));
            AddScriptSuspects(d, s, scriptErrs, xlErrs, crashAt, el);
            return;
        }
        // RED4ext's log stops on "Loading plugin from '...\X.dll'": the game died inside that plugin's start-up. A
        // direct observation, like ACR seeing a mod's code on the thread - the process ended while X's own code ran.
        var redLog = s.Red4extLog == null ? null : d.Red4ext.FirstOrDefault(x => x.File == s.Red4extLog);
        if (redLog?.DiedLoading is { } plugin && !vramOver)
        {
            var owner = d.Mods.OwnerOfPlugin(plugin) ?? d.Mods.OwnerOfPlugin(plugin.Replace(" ", "")) ?? plugin;
            var secs = Math.Max(1, (int)Math.Round((crashAt - s.Start).TotalSeconds));
            var ver = StartingVersion(d, plugin, s.Start, crashAt) ?? redLog.PluginsLoaded.FirstOrDefault(p => p.name.Equals(plugin, StringComparison.OrdinalIgnoreCase)).version;
            var known = KnownReleases.Check(plugin, ver, KnownReleases.GameKey(redLog.FileVersion, redLog.ProductVersion));
            s.EndKind = EndKind.Script; s.Confidence = winCrash || acr != null ? 3 : 2;
            s.Evidence.Add(new Evidence { TMinus = Math.Max(0, (int)Math.Round((crashAt - redLog.LastLineAt).TotalSeconds)), Source = "RED4ext", Text = L.T("ev.diedLoading", plugin), Hit = true, At = redLog.LastLineAt });
            s.Evidence = s.Evidence.OrderByDescending(e => e.TMinus).ToList();
            s.Verdict = L.Cat(L.T("verdict.diedLoading", secs, plugin), report == null ? L.T("verdict.diedLoadingNoReport") : "", known?.Text ?? "", partialNote);
            s.Suspects.Add(SuspectFor(d, owner, "high", L.T("suspect.diedLoading", plugin)));
            return;
        }
        if (appcrash != null)
        {
            s.Confidence = 2; var mod = appcrash.Mod ?? "";
            var raw = appcrash.Module ?? "";
            if (Regex.IsMatch(raw, @"^(nvwgf2um|nvlddmkm|nvgpucomp|amdxc64|amdxx64|atidxx|igd)", RegexOptions.IgnoreCase)) { s.EndKind = EndKind.Gpu; s.Confidence = 3; s.Verdict = L.Cat(L.T("verdict.winDriver", raw), partialNote); s.Suspects.Add(new Suspect { Mod = L.T("suspect.gpuDriver.name"), Level = "high", Why = L.T("suspect.gpuDriver.why"), Actions = { new UiAction("open:driver", L.T("act.deviceManager")) } }); return; }
            if (mod != raw && d.Mods.Find(mod) != null) { s.EndKind = EndKind.Script; s.Confidence = 3; s.Verdict = L.Cat(L.T("verdict.winModDll", raw, mod), partialNote); s.Suspects.Add(SuspectFor(d, mod, "high", L.T("suspect.nativeCode"))); return; }
            s.NothingNamed = scriptErrs.Count == 0 && (raw.Length == 0 || raw.Equals("unknown", StringComparison.OrdinalIgnoreCase) || raw.StartsWith("Cyberpunk2077", StringComparison.OrdinalIgnoreCase));
            s.Verdict = raw.Length == 0 || raw.Equals("unknown", StringComparison.OrdinalIgnoreCase)
                ? L.Cat(L.T("verdict.winUnknown"), partialNote)
                : L.Cat(L.T("verdict.winModule", raw), raw.StartsWith("Cyberpunk2077", StringComparison.OrdinalIgnoreCase) ? L.T("verdict.winGameItself") : "", partialNote);
            AddScriptSuspects(d, s, scriptErrs, xlErrs, crashAt, el);
            return;
        }
        // A full card, with the engine dying on a read of memory that was never handed to it, is the commonest
        // "crash with nothing in the logs". Nothing writes an error for it, so it has to be read out of the crash report.
        if (vramTight && report != null)
        {
            s.EndKind = EndKind.Vram;
            s.Confidence = vramOver ? 3 : report.VramRatio >= 0.95 ? 2 : 1;
            s.Verdict = L.Cat(
                L.T(vramOver ? "verdict.vramOver" : "verdict.vram", report.VramUsedMB, report.VramTotalMB, Pct(report.VramRatio)),
                badRead ? L.T("verdict.vramBadRead", report.Exception) : "",
                L.T(Wine.Active ? "verdict.vramNoErrorWine" : "verdict.vramNoError"),   // under Proton the driver events are not readable (Wine.cs)
                settingsChanged ? L.T("verdict.vramSettingsChanged") : "",
                partialNote);
            var levers = HeavySettings(d);
            s.Suspects.Add(new Suspect
            {
                Mod = L.T("suspect.vramCeiling.name"),
                Level = "high",
                Why = L.Cat(levers.Count > 0 ? L.T("suspect.vramCeiling.levers", L.List(levers)) : "", L.T("suspect.vramCeiling.why")),
                Actions = { new UiAction("settings", L.T("act.seeSettings")) }
            });
            var heavy = HeaviestTextureMods(d);
            if (heavy.Count > 0) s.Suspects.Add(new Suspect { Mod = L.T("suspect.texWeight.name"), Level = "low", Why = L.T("suspect.texWeight.why", Mb(d.Mods.ArchiveBytes), L.List(heavy), Math.Round(report.VramTotalMB / 1024.0)), Actions = { new UiAction("mods", L.T("act.seeModList")) } });
            AddScriptSuspects(d, s, scriptErrs, xlErrs, crashAt, el);
            return;
        }
        if (scriptErrs.Count > 0)
        {
            var last = scriptErrs.Last(); var secs = (int)Math.Round((crashAt - last.At).TotalSeconds);
            s.EndKind = EndKind.Script; s.Confidence = secs <= 15 ? 2 : 1;
            var name = last.Mod ?? last.Source.Replace("CET · ", "");
            s.Verdict = L.Cat(L.T("verdict.scriptError", name, secs, Short(last.Text)), partialNote);
            AddScriptSuspects(d, s, scriptErrs, xlErrs, crashAt, el);
            return;
        }
        if (xlErrs.Count > 0 && activity != null && activity.Tag == "world")
        {
            var last = xlErrs.Last(); var secs = (int)Math.Round((crashAt - last.At).TotalSeconds);
            s.EndKind = EndKind.Script; s.Confidence = failingHere.Count > 0 ? 2 : 1;
            var shared = s.AreaMods.Count;
            var failingMods = failingHere.Select(a => a.Mod).Distinct().ToList();
            s.Verdict = L.Cat(
                L.T("verdict.streaming", secs, last.Mod ?? L.T("word.aMod")),
                shared > 1 ? (failingMods.Count > 0 ? L.P("verdict.streamingFailing", failingMods.Count, shared, L.List(failingMods)) : L.T("verdict.streamingShared", shared)) : L.T("verdict.streamingOne"),
                partialNote);
            AddAreaSuspects(d, s, el);
            AddScriptSuspects(d, s, scriptErrs, xlErrs, crashAt, el);
            return;
        }
        // nothing specific
        s.Confidence = activity != null ? 1 : 0;
        if (s.Partial) { s.Verdict = L.T("verdict.partialOnly"); s.Confidence = 0; }
        else if (activity != null && activity.Tag == "npc") { s.EndKind = EndKind.Script; s.Verdict = L.T("verdict.npcLoading"); }
        else if (activity != null && activity.Tag == "world") { s.EndKind = EndKind.Script; s.Verdict = L.T("verdict.sectorPatch"); }
        else if (power != null) { s.Verdict = L.T("verdict.pcDown"); s.Confidence = 2; }
        else if (s.CrashTime == null) { s.Verdict = L.T("verdict.noRecord"); }
        else { s.Verdict = L.T(Wine.Active ? "verdict.nothingLoggedWine" : "verdict.nothingLogged"); s.NothingNamed = xlErrs.Count == 0; }
        var cluster = all.Count(x => x != s && x.District != null && x.District == s.District && x.EndKind != EndKind.Clean);
        if (s.District != null && cluster >= 2) s.Verdict = L.Cat(s.Verdict, L.T("verdict.districtCluster", cluster + 1, s.District));
        AddScriptSuspects(d, s, scriptErrs, xlErrs, crashAt, el);
        AddAreaSuspects(d, s, el);
        if (s.AreaMods.Count == 0 && activity != null && activity.Tag == "world") foreach (var m in WorldPatchMods(d).Take(3)) if (!s.Suspects.Any(x => x.Mod == m)) s.Suspects.Add(SuspectFor(d, m, "medium", L.T("suspect.worldPatch")));
        AddLocationSuspects(d, s);
    }

    // What Advanced Crash Reporter adds to the evidence list: where it faulted, by name; whose code was running; and its
    // own reading, quoted as its reading.
    static void AddAcrEvidence(Session s, AcrReport acr, List<string> running, DateTime crashAt)
    {
        var t = Math.Max(0, (int)Math.Round((crashAt - acr.At).TotalSeconds));
        const string src = "Advanced Crash Reporter";
        if (acr.Where != null) s.Evidence.Add(new Evidence { TMinus = t, At = acr.At, Source = src, Text = L.T("ev.acrWhere", acr.Title, acr.Where), Hit = false });
        else s.Evidence.Add(new Evidence { TMinus = t, At = acr.At, Source = src, Text = acr.Title, Hit = false });
        if (acr.StuckState != null) s.Evidence.Add(new Evidence { TMinus = t, At = acr.At, Source = src, Text = L.T("ev.acrStuck", acr.StuckState), Hit = false });
        s.Evidence.Add(new Evidence { TMinus = t, At = acr.At, Source = src, Text = running.Count > 0 ? L.T("ev.acrRunning", L.List(running)) : L.T("ev.acrNoMod"), Hit = running.Count > 0 });
        var reading = acr.Verdict ?? acr.Summary;
        if (!string.IsNullOrWhiteSpace(reading)) s.Evidence.Add(new Evidence { TMinus = t, At = acr.At, Source = src, Text = L.T("ev.acrReading", reading.Length > 240 ? reading[..240] + "…" : reading), Hit = false });
    }

    // Which mods were rewriting the map sectors that streamed in around the player in the last minute of the session.
    // ArchiveXL names both the sector and every .xl applied to it, so this is read off the log rather than guessed.
    static List<AreaMod> AreaMods(CollectedData d, Session s, DateTime crashAt)
    {
        var here = d.SectorPatches.Where(p => p.At <= crashAt.AddSeconds(2) && p.At >= crashAt.AddSeconds(-60)).ToList();
        if (here.Count == 0) return new();
        // sector -> the set of .xl files that patched it
        var bySector = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in here)
        {
            if (!bySector.TryGetValue(p.Sector, out var set)) bySector[p.Sector] = set = new(StringComparer.OrdinalIgnoreCase);
            foreach (var x in p.Xls) set.Add(x);
        }
        var failing = d.Events.Where(e => e.Kind is "xl-error" or "xl-warning" && e.At >= s.Start && e.At <= crashAt.AddSeconds(2) && e.Text.Contains("WorldStreaming"))
                              .Select(e => XlNameIn(e.Text)).Where(x => x != null).Select(x => x!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rows = new List<AreaMod>();
        foreach (var xl in bySector.Values.SelectMany(v => v).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var mine = bySector.Where(kv => kv.Value.Contains(xl)).Select(kv => kv.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var others = bySector.Where(kv => mine.Contains(kv.Key)).SelectMany(kv => kv.Value).Where(o => !o.Equals(xl, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            rows.Add(new AreaMod { Mod = d.Mods.OwnerOfXl(xl) ?? Path.GetFileNameWithoutExtension(xl), File = xl, Sectors = mine.Count, SharedWith = others, Failing = failing.Contains(xl) });
        }
        foreach (var r in rows)
            r.Note = r.Failing ? L.T("area.failing")
                   : r.SharedWith >= 3 ? L.T("area.shared")
                   : null;
        return rows.OrderByDescending(r => r.Failing).ThenByDescending(r => r.Sectors).Take(12).ToList();
    }
    static string? XlNameIn(string text) { var m = Regex.Match(text, @"([\w\-. ]+\.xl):"); return m.Success ? m.Groups[1].Value.Trim() : null; }

    // Mods whose ArchiveXL patches name the place or quest where the crash happened. A crash with no error logged, in a
    // place several mods rewrite, is usually one of them.
    static void AddLocationSuspects(CollectedData d, Session s)
    {
        var tokens = new List<string>();
        if (s.Quest != null) { var q = Regex.Match(s.Quest, @"^([a-z]+\d+)"); if (q.Success) tokens.Add(q.Groups[1].Value); }
        if (s.District != null) { var slug = Regex.Replace(s.District.Split('·')[0].Trim(), "(?<=[a-z])(?=[A-Z])", "_").Replace(" ", "_").ToLower(); tokens.Add(slug); tokens.Add(slug.Replace("_", "")); }
        tokens = tokens.Where(t => t.Length >= 4).Distinct().ToList();
        if (tokens.Count == 0) return;
        var hits = new List<(string mod, int n)>();
        foreach (var m in d.Mods.Mods.Where(m => m.Status != "removed"))
        {
            int n = 0;
            foreach (var rel in m.Files.Where(f => f.EndsWith(".xl", StringComparison.OrdinalIgnoreCase)))
            {
                var path = d.Paths.Find(rel); if (path == null) continue;
                string txt; try { txt = Files.ReadAllTextShared(path); } catch { continue; }
                foreach (var t in tokens) n += Regex.Matches(txt, Regex.Escape(t), RegexOptions.IgnoreCase).Count;
            }
            if (n > 0) hits.Add((m.Name, n));
        }
        var where = s.Quest != null && s.District != null ? L.T("loc.districtQuest", s.District, s.Quest) : s.District ?? s.Quest ?? L.T("loc.here");
        foreach (var (mod, n) in hits.OrderByDescending(h => h.n).Take(4))
        {
            if (s.Suspects.Any(x => x.Mod == mod)) continue;
            var row = d.Mods.Find(mod); var wip = row != null && (Regex.IsMatch(row.Version, @"^0\.[01](\.|$)") || Regex.IsMatch(mod, @"\b(WIP|alpha|beta|test)\b", RegexOptions.IgnoreCase));
            s.Suspects.Add(SuspectFor(d, mod, wip ? "high" : n >= 20 ? "medium" : "low", L.T(wip ? "suspect.locationWip" : "suspect.location", where, n)));
        }
    }

    // Mods whose native plugin RED4ext refused to load on this game patch. Their Lua half then errors on every tick.
    static HashSet<string> BrokenPluginMods(CollectedData d)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var latest = d.Red4ext.OrderByDescending(x => x.Start).FirstOrDefault();
        if (latest == null) return set;
        foreach (var inc in latest.Incompatible)
        {
            var name = Regex.Match(inc, @"^(.+?) \(version").Groups[1].Value;
            if (name.Length == 0) continue;
            set.Add(name);
            var owner = d.Mods.OwnerOfPlugin(name.Replace(" ", "")) ?? d.Mods.OwnerOfPlugin(name);
            if (owner != null) set.Add(owner);
        }
        return set;
    }

    internal static string Pct(double r) => L.Pct(r);
    static string Mb(long bytes) => bytes >= 1073741824L ? $"{bytes / 1073741824.0:0.#} GB".Replace(',', '.') : $"{bytes / 1048576L} MB";
    /// <summary>A value from the game's settings file, in the reader's words when the language file has them ("High", "Ultra", "On").</summary>
    internal static string Gfx(string? v) => string.IsNullOrEmpty(v) ? "" : L.TF("gfxv." + v.Replace("UI-Settings-Video-QualitySetting-", ""), v.Replace("UI-Settings-Video-QualitySetting-", ""));

    // The graphics settings that cost the most video memory, named only when they are actually turned up.
    static List<string> HeavySettings(CollectedData d)
    {
        var l = new List<string>();
        if (d.Settings.TryGetValue("TextureQuality", out var t) && t is "High" or "Ultra") l.Add(L.T("heavy.textures", Gfx(t)));
        if (d.Settings.TryGetValue("CrowdDensity", out var c) && c is "High" or "Ultra") l.Add(L.T("heavy.crowd", Gfx(c)));
        if (d.Settings.TryGetValue("RayTracedLighting", out var rl) && rl is "High" or "Ultra" or "Psycho") l.Add(L.T("heavy.rtLighting", Gfx(rl)));
        if (SettingOn(d, "RayTracedReflections")) l.Add(L.T("heavy.rtReflections"));
        if (d.Settings.TryGetValue("ScreenSpaceReflectionsQuality", out var ssr) && ssr is "Ultra" or "Psycho") l.Add(L.T("heavy.ssr", Gfx(ssr)));
        if (SettingOn(d, "RayTracedPathTracing")) l.Add(L.T("heavy.pathTracing"));
        return l;
    }

    static List<string> HeaviestTextureMods(CollectedData d) => d.Mods.HeaviestArchives(3);

    static string Key(LogEvent e) => e.Source + "|" + Regex.Replace(e.Text, @"\d+", "#");

    // Suspects drawn from what was actually being rewritten underfoot. A mod whose patch ArchiveXL had to skip is the
    // strongest of these: it proves the sector on disk is not the sector the mod was built against.
    static void AddAreaSuspects(CollectedData d, Session s, Elimination el)
    {
        foreach (var a in s.AreaMods.Where(x => x.Failing || x.SharedWith >= 3).Take(4))
        {
            if (s.Suspects.Any(x => x.Mod == a.Mod)) continue;
            var cleared = el.WhyRuledOut(a.Mod);
            if (cleared != null) { if (!s.RuledOut.Any(x => x.Mod == a.Mod)) s.RuledOut.Add(new RuledOut { Mod = a.Mod, Why = cleared }); continue; }
            var why = a.Failing
                ? L.P("suspect.areaFailing", a.SharedWith, a.Sectors)
                : L.P("suspect.areaShared", a.SharedWith, a.Sectors);
            s.Suspects.Add(SuspectFor(d, a.Mod, a.Failing ? "high" : "low", why));
        }
    }

    static void AddScriptSuspects(CollectedData d, Session s, List<LogEvent> scriptErrs, List<LogEvent> xlErrs, DateTime crashAt, Elimination el)
    {
        var brokenPlugin = BrokenPluginMods(d);

        // Returns true and records the elimination if this mod cannot be the cause. Two independent reasons:
        // it also misbehaves in sessions that end cleanly, or its native half never loads on this game patch at all
        // (in which case its script errors are a permanent condition, not an event that happened at the crash).
        bool Eliminated(string name)
        {
            if (s.RuledOut.Any(x => x.Mod == name)) return true;
            var why = el.WhyRuledOut(name);
            if (why == null && brokenPlugin.Contains(name))
                why = L.T("ruled.brokenPlugin");
            if (why == null) return false;
            s.RuledOut.Add(new RuledOut { Mod = name, Why = why });
            return true;
        }

        foreach (var grp in scriptErrs.GroupBy(e => e.Mod ?? e.Source.Replace("CET · ", "")).OrderBy(g => (crashAt - g.Max(e => e.At)).TotalSeconds))
        {
            var name = grp.Key;
            if (s.Suspects.Any(x => x.Mod == name) || Eliminated(name)) continue;
            var secs = (int)Math.Round((crashAt - grp.Max(e => e.At)).TotalSeconds);
            // Without a clean baseline nothing has been checked against anything, so no suspect may be called high.
            var level = !el.HasBaseline ? "medium" : secs <= 15 ? "high" : "medium";
            var why = L.Cat(L.T("suspect.scriptErr", secs, Short(grp.Last().Text)),
                            el.HasBaseline ? L.P("suspect.notInClean", el.CleanSessions) : NoBaselineNote(el));
            s.Suspects.Add(SuspectFor(d, name, level, why));
        }
        foreach (var grp in xlErrs.Where(e => e.Mod != null).GroupBy(e => e.Mod!))
        {
            var name = grp.Key;
            if (s.Suspects.Any(x => x.Mod == name) || Eliminated(name)) continue;
            var secs = (int)Math.Round((crashAt - grp.Max(e => e.At)).TotalSeconds);
            s.Suspects.Add(SuspectFor(d, name, "medium", L.Cat(L.T("suspect.xlErr", secs, Short(grp.Last().Text)), el.HasBaseline ? "" : NoBaselineNote(el))));
        }
    }

    // Said out loud rather than hidden: with nothing to compare against, a lead is a guess.
    static string NoBaselineNote(Elimination el) =>
        el.CleanSessions == 0 ? L.T("suspect.noBaseline0") : L.P("suspect.noBaselineFew", el.CleanSessions);

    static Suspect SuspectFor(CollectedData d, string modName, string level, string why)
    {
        var s = new Suspect { Mod = modName, Level = level, Why = why };
        var row = d.Mods.Find(modName);
        if (row?.NexusId != null) s.Actions.Add(new UiAction("nexus:" + row.NexusId, L.T("act.openNexus")));
        var fix = Fixes.FindFor(modName); if (fix != null) { var st = fix.State(d.Paths); if (st == "applied") s.Actions.Add(new UiAction("fix:" + fix.Id, L.T("act.fixRevert"))); else if (st == "applicable") s.Actions.Add(new UiAction("fix:" + fix.Id, L.T("act.applyFix", fix.Title))); }
        return s;
    }

    internal static string? OwnerOfDll(CollectedData d, string dll)
    {
        if (string.IsNullOrEmpty(dll)) return null;
        var kv = d.Mods.FileOwner.FirstOrDefault(k => k.Key.EndsWith("\\" + dll, StringComparison.OrdinalIgnoreCase));
        return kv.Value;
    }

    static IEnumerable<string> WorldPatchMods(CollectedData d) => d.Mods.Mods.Where(m => m.Type.Contains("ArchiveXL") && m.Files.Any(f => f.EndsWith(".xl", StringComparison.OrdinalIgnoreCase) && XlEditsWorld(d, f))).Select(m => m.Name);
    static readonly Dictionary<string, bool> XlCache = new(StringComparer.OrdinalIgnoreCase);
    static bool XlEditsWorld(CollectedData d, string rel)
    {
        if (XlCache.TryGetValue(rel, out var b)) return b;
        try { var path = d.Paths.Find(rel); var t = path == null ? "" : Files.ReadAllTextShared(path); b = t.Contains("streaming") || t.Contains("nodeRef") || t.Contains("sectors"); } catch { b = false; }
        XlCache[rel] = b; return b;
    }

    static Evidence Ev(LogEvent e, DateTime crashAt, bool hit) => new() { TMinus = Math.Max(0, (int)Math.Round((crashAt - e.At).TotalSeconds)), Source = e.Source, Text = e.Text, Hit = hit, At = e.At, Mod = e.Mod };
    internal static bool SettingOn(CollectedData d, string key) => d.Settings.TryGetValue(key, out var v) && (v == "true" || v == "True");
    /// <summary>Cuts a raw log line for a sentence. Tokens are never cut: they are not text yet.</summary>
    internal static string Short(string t) => L.IsToken(t) ? t : t.Length > 110 ? t[..110] + "…" : t;
    static string? Pretty(string? district) => district == null ? null : Regex.Replace(district.Replace("_", " · "), "(?<=[a-z])(?=[A-Z])", " ");

    // ---------- health ----------
    static List<HealthItem> Health(CollectedData d, List<Session> sessions, Elimination el, Report r)
    {
        var h = new List<HealthItem>();
        // A game update comes first: the night after a patch it explains more crashes than everything below together.
        if (d.GameChange is { } change && GameUpdate.Health(change, d.FrameworkChecks) is { } upd) h.Add(upd);
        // How much of a clean baseline exists decides how much anything else here can be trusted. Say it first -
        // but only when there is actually a crash to reason about. On an install that has never crashed, warning
        // that suspects cannot be confirmed is both meaningless and mildly alarming.
        var anyCrash = sessions.Any(s => s.EndKind is not (EndKind.Clean or EndKind.Running));
        if (!anyCrash) { /* nothing to eliminate against, and nothing to eliminate */ }
        else if (!el.HasBaseline)
            h.Add(new HealthItem { Severity = "medium", Title = L.T(el.CleanSessions == 0 ? "health.noClean.title" : "health.oneClean.title"),
                Detail = L.T(el.CleanSessions == 0 ? "health.noClean.detail" : "health.oneClean.detail") });
        else
            h.Add(new HealthItem { Severity = "info", Title = L.P("health.baseline.title", el.CleanSessions),
                Detail = L.T("health.baseline.detail", el.CleanSessions + el.CrashedSessions, el.CleanSessions, el.CrashedSessions) });
        var week = sessions.Where(s => s.Start > DateTime.Now.AddDays(-7)).ToList();
        var full = week.Where(s => !s.Partial && s.EndKind != EndKind.Running).ToList();
        var partial = week.Count(s => s.Partial);
        if (full.Count > 0 || partial > 0)
        {
            var wc = full.Count(s => s.EndKind != EndKind.Clean);
            var crashesFull = full.Where(s => s.EndKind != EndKind.Clean).ToList();
            var med = crashesFull.Count > 0 ? crashesFull.Select(s => s.Minutes).OrderBy(x => x).ElementAt(crashesFull.Count / 2) : 0;
            // crashes that look settled (Settle.cs) are still counted - they happened - but no longer raise the alarm
            var settled = week.Count(s => s.Settled != null);
            var live = wc + partial - settled;
            var sev = live <= 0 ? "info" : full.Count > 0 && wc - crashesFull.Count(s => s.Settled != null) >= 3 && wc >= full.Count / 2.0 ? "high" : "medium";
            var detail = full.Count > 0
                ? L.Cat(L.P("health.week.crashed", full.Count, wc),
                        wc > 0 ? L.T("health.week.typical", L.Dur(med)) : "",
                        L.T("health.week.kinds", crashesFull.Count(s => s.EndKind == EndKind.Gpu), crashesFull.Count(s => s.EndKind == EndKind.Vram), crashesFull.Count(s => s.EndKind == EndKind.Script), crashesFull.Count(s => s.EndKind == EndKind.Hang), crashesFull.Count(s => s.EndKind is EndKind.Unknown or EndKind.Engine)))
                : "";
            if (partial > 0) detail = L.Cat(detail, L.P("health.week.partial", partial));
            if (settled > 0) detail = L.Cat(detail, L.T("health.week.settled", settled));
            h.Add(new HealthItem { Severity = sev, Title = L.P("health.week.title", wc + partial), Detail = detail });
        }

        // The distinct-problems count, read straight off the minidumps. This reframes everything below it.
        var groups = GroupBySignature(d, sessions);
        if (groups.Count > 0)
        {
            var repeat = groups.Where(g => g.Count >= 2).ToList();
            var live = groups.Where(g => g.Current).ToList();
            var total = groups.Sum(g => g.Count);
            var detail = L.Cat(
                L.P("health.groups.detail", groups.Count, L.P("health.groups.crashes", total)),
                repeat.Count > 0 ? L.P("health.groups.repeat", repeat.Count, L.List(repeat.Take(3).Select(g => L.T("health.groups.item", g.Fault, g.Count, L.Date(g.FirstSeen), L.Date(g.LastSeen))).ToList())) : "",
                live.Count == 0 ? L.T("health.groups.noneLive") : L.P("health.groups.live", live.Count));
            // "3 separate problems, not 3 random ones" was the wording when nothing repeated, which says nothing at
            // all. Nothing repeating is its own finding, and the opposite of the usual one.
            var title = groups.Count == 1 ? L.T("health.groups.titleOne")
                      : groups.Count == total ? L.P("health.groups.titleAllDifferent", total)
                      : L.T("health.groups.title", groups.Count, total);
            h.Add(new HealthItem { Severity = live.Count > 0 ? "medium" : "info", Title = title, Detail = detail });

            // An injected trainer or cheat tool is worth stating, with the count, and without a conclusion attached.
            var inj = groups.Where(g => g.InjectorSessions > 0).ToList();
            if (inj.Count > 0)
            {
                var withInj = inj.Sum(g => g.InjectorSessions);
                h.Add(new HealthItem { Severity = "low", Title = L.T("health.injector.title", inj[0].Injector, withInj),
                    Detail = L.T("health.injector.detail", withInj, total) });
            }
        }

        // Everything that used to sit here - the video-memory run, the settings that do not fit the card, the
        // driver age, the plugins RED4ext refused, ArchiveXL's startup complaints, redscript, CET error spam and
        // duplicated scripts - is now in Rules.cs, where each one can be listed, reasoned about and tested on its
        // own. What is left in this method is the part that is not a rule: what the clean sessions allow us to
        // conclude, how much crashed this week, and how many distinct faults that really is.
        var latestRed = d.Red4ext.OrderByDescending(x => x.Start).FirstOrDefault();
        if (latestRed != null && latestRed.Incompatible.Count == 0 && d.RedscriptErrors.Count == 0) h.Add(new HealthItem { Severity = "info", Title = L.T("health.frameworksClean.title"), Detail = L.P("health.frameworksClean.detail", latestRed.PluginsLoaded.Count, latestRed.Red4extVersion) });
        if (d.Warnings.Count > 0) h.Add(new HealthItem { Severity = "info", Title = L.T("health.unread.title"), Detail = L.Cat(d.Warnings.ToArray()) });
        // The rule catalogue: recognisable causes that need no crash signature at all. See Rules.cs.
        foreach (var hit in Rules.Run(d, r)) h.Add(new HealthItem { Severity = hit.Severity, Title = hit.Title, Detail = hit.Detail, Mod = hit.Mod, Flag = hit.Flag, Action = hit.Action });
        return h;
    }

    // Many mods ship a Config.reds / Utils.reds inside their own folder; that is a naming coincidence, not a conflict.
    internal static bool GenericScriptName(string name) => Regex.IsMatch(name, @"^(config|utils|util|helpers|helper|classes|main|module|callback|callbacks|events|settings|init|types|globals|data|core)\.reds$", RegexOptions.IgnoreCase);

    internal static UiAction? NexusAction(CollectedData d, string? modName) { var row = modName == null ? null : d.Mods.Find(modName); return row?.NexusId != null ? new UiAction("nexus:" + row.NexusId, L.T("act.openNexus")) : null; }
    internal static string? GuessOwnerFromText(CollectedData d, string text)
    {
        var m = Regex.Match(text, @"r6\\scripts\\([^\\]+)\\"); if (m.Success) { var f = d.Mods.FileOwner.FirstOrDefault(kv => kv.Key.StartsWith(@"r6\scripts\" + m.Groups[1].Value + @"\", StringComparison.OrdinalIgnoreCase)); if (f.Value != null) return f.Value; return m.Groups[1].Value; }
        var q = Regex.Match(text, "\"([^\"\\\\]+)\\\\"); // first path segment inside quotes, e.g. "pinkydude\..."
        if (q.Success) { var seg = q.Groups[1].Value; if (seg.Length >= 5 && seg != "base") { var mod = d.Mods.Mods.FirstOrDefault(x => x.Files.Any(f => f.Contains(seg, StringComparison.OrdinalIgnoreCase)) || x.Name.Contains(seg, StringComparison.OrdinalIgnoreCase)); if (mod != null) return mod.Name; } }
        return null;
    }

    static List<SettingsNote> SettingsNotes(CollectedData d, List<Session> sessions)
    {
        var n = new List<SettingsNote>();
        var fg = d.Settings.TryGetValue("FrameGeneration", out var fgv) && fgv != "Off"; var rt = SettingOn(d, "RayTracing");
        var longestClean = sessions.Where(s => s.EndKind == EndKind.Clean && d.SettingsWritten != null && s.Start >= d.SettingsWritten).OrderByDescending(s => s.Minutes).FirstOrDefault();
        if (fg && rt && d.System.VramGB > 0 && d.System.VramGB <= 8) n.Add(new SettingsNote { Level = "high", Title = L.T("settings.fgRt.title"), Detail = L.T("settings.fgRt.detail", d.System.VramGB) });
        else if (longestClean != null && longestClean.Minutes >= 60) n.Add(new SettingsNote { Level = "low", Title = L.T("settings.heldUp.title"), Detail = L.T("settings.heldUp.detail", L.Dur(longestClean.Minutes)) });
        if (d.SettingsWritten != null) n.Add(new SettingsNote { Level = "low", Title = L.T("settings.written.title"), Detail = L.T("settings.written.detail", L.Date(d.SettingsWritten.Value, "full")) });
        return n;
    }
}
