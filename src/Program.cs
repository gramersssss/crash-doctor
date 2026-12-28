using System.Linq;
using CrashDoctor.Engine;

namespace CrashDoctor;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        // The command line speaks English unless asked otherwise (--lang de), so scripts and the fixture checks read the
        // same words on every PC. The window starts in the saved choice, else the Windows display language (MainForm).
        var langArg = Array.IndexOf(args, "--lang") is var li and >= 0 && li + 1 < args.Length ? args[li + 1] : null;
        L.Use(L.Normalise(langArg) ?? "en");
        // Headless mode for testing and scripting:
        //   CrashDoctor.exe --json report.json [--html report.html] [--game "C:\path"] [--no-mods]   (any order)
        // --no-mods leaves the mod list out of the saved HTML, the same choice the window offers when saving.
        // This used to require --json or --html to be the FIRST argument; putting --game first silently opened the
        // window instead, which looks exactly like the scan hanging and writing nothing.
        // Graphics profiles from the command line, so a launcher can switch quality before starting the game:
        //   CrashDoctor.exe --profiles | --profile-save "Name" | --profile-apply "Name" | --profile-undo
        // Applying and undoing refuse while the game is running, back up first, and read the result back.
        // Start the game with a profile, for a desktop shortcut or a Vortex dashboard button per profile:
        //   CrashDoctor.exe --play "Streaming"             applies the profile and starts the game; the profile stays
        //   CrashDoctor.exe --play "Streaming" --restore   also waits for the game to close and puts the old settings back
        if (Array.IndexOf(args, "--play") is var pi and >= 0 && pi + 1 < args.Length)
        {
            var g = GameLocator.Locate();
            if (g == null) { Console.Error.WriteLine("Cyberpunk 2077 not found."); return 2; }
            var (res, play) = Launcher.PlayWith(g, args[pi + 1]);
            (res.Ok ? Console.Out : Console.Error).WriteLine(L.R(res.Message)); Console.Out.Flush();
            if (!res.Ok || play == null) Environment.Exit(res.Ok ? 0 : 1);
            if (args.Contains("--restore") && play.Restore)
            {
                Console.WriteLine("Waiting for the game to close so the previous settings can be put back. Leave this window open.");
                string? done; while ((done = Launcher.Watch(play)) == null) Thread.Sleep(5000);
                Console.WriteLine(L.R(done));
            }
            else if (play.Restore) Console.WriteLine("The profile stays in the game afterwards; CrashDoctor.exe --profile-undo puts the previous settings back, or use --restore next time.");
            Console.Out.Flush();
            Environment.Exit(0);
        }

        if (args.Any(a => a.StartsWith("--profile")))
        {
            string? Arg(string flag) { for (int i = 0; i < args.Length - 1; i++) if (args[i] == flag) return args[i + 1]; return null; }
            ProfileResult? res = null;
            if (args.Contains("--profiles"))
            {
                var cur = GraphicsProfiles.Current();
                foreach (var p in GraphicsProfiles.Summaries(cur))
                    Console.WriteLine($"{p.Name}{(p.MatchesGame ? "  (active)" : "")}  -  " + string.Join(", ", p.Headline.Select(kv => $"{L.R(kv.Key)} {L.R(kv.Value)}")));
                Console.WriteLine($"{cur.Count} graphics options in the game's settings file, {cur.Count(o => o.Editable)} editable.");
                Environment.Exit(0);
            }
            if (Arg("--profile-save") is { } save) res = GraphicsProfiles.SaveCurrent(save);
            else if (Arg("--profile-apply") is { } apply) res = GraphicsProfiles.Apply(apply);
            else if (args.Contains("--profile-undo")) res = GraphicsProfiles.Undo();
            else if (Array.IndexOf(args, "--profile-set") is var si and >= 0 && si + 3 < args.Length)
            {
                // --profile-set "Name" TextureQuality High   (setting by its short name; value as the game spells it)
                var key = GraphicsProfiles.Current().FirstOrDefault(o => o.Key.EndsWith("/" + args[si + 2], StringComparison.OrdinalIgnoreCase))?.Key ?? args[si + 2];
                System.Text.Json.Nodes.JsonNode? val;
                try { val = System.Text.Json.Nodes.JsonNode.Parse(args[si + 3]); } catch { val = System.Text.Json.Nodes.JsonValue.Create(args[si + 3]); }
                res = GraphicsProfiles.Update(args[si + 1], new() { [key] = val });
            }
            if (res == null) { Console.Error.WriteLine("Use --profiles, --profile-save \"Name\", --profile-set \"Name\" Setting Value, --profile-apply \"Name\" or --profile-undo."); return 2; }
            (res.Ok ? Console.Out : Console.Error).WriteLine(L.R(res.Message));
            Console.Out.Flush();
            Environment.Exit(res.Ok ? 0 : 1);
        }

        // One reading of the graphics card's memory, the way the recorder takes it. This is what to ask someone with an
        // AMD or Intel card to run and paste: it says which adapter was picked, how big it is, and whether the counters
        // answered at all, without anyone having to play first.
        if (args.Contains("--vram-probe"))
        {
            foreach (var a in GpuAdapters.List()) Console.WriteLine($"adapter  {a.Name}  {a.DedicatedMB} MB  {a.LuidKey}");
            int? pid = null; try { pid = System.Diagnostics.Process.GetProcessesByName("Cyberpunk2077").FirstOrDefault()?.Id; } catch { }
            var s = GpuCounters.Read(pid);
            if (s == null) { Console.Error.WriteLine("counters: " + L.R(GpuCounters.LastProblem)); Console.Error.Flush(); Environment.Exit(1); }
            Console.WriteLine($"reading  {s.Adapter}: {s.CardMB} of {s.TotalMB} MB in use, {s.SharedMB} MB shared" + (pid != null ? $", the game {s.GameMB} MB (pid {pid})" : ", game not running"));
            Console.Out.Flush();
            Environment.Exit(0);
        }

        // The Mox Gorilla Arms save repair (MoxSave.cs), for the fixtures and for checking saves by hand:
        //   CrashDoctor.exe --check-saves [save folder ...]            every save in the game's save folder when none is named
        //   CrashDoctor.exe --repair-save <save folder> --out <new folder>   a repaired copy in a NEW folder; the input is never written
        //   CrashDoctor.exe --repair-save-here <save name>             what the Repair button does: next free ManualSave-N beside it
        //   CrashDoctor.exe --undo-save-repair <ManualSave-N>          what Undo does: removes that copy if it is unchanged
        if (args.Contains("--check-saves"))
        {
            var named = args.SkipWhile(a => a != "--check-saves").Skip(1).TakeWhile(a => !a.StartsWith("--")).ToList();
            var folders = named.Count > 0 ? named : MoxSave.SaveFolders(GamePaths.SavedGames);
            foreach (var f in folders)
            {
                var c = MoxSave.CheckFolder(f, full: args.Contains("--full"));
                Console.WriteLine($"{c.Name,-22} {c.State,-8} {L.R(c.Message)}");
            }
            Console.Out.Flush(); Environment.Exit(0);
        }
        if (args.Contains("--repair-save") || args.Contains("--repair-save-here") || args.Contains("--undo-save-repair"))
        {
            string? Arg(string flag) { for (int i = 0; i < args.Length - 1; i++) if (args[i] == flag) return args[i + 1]; return null; }
            MoxSave.Result res;
            if (Arg("--undo-save-repair") is { } u) res = MoxSave.Undo(u);
            else if (Arg("--repair-save-here") is { } h) res = MoxSave.RepairInSaveFolder(h);
            else
            {
                var src = Arg("--repair-save"); var outDir = Arg("--out");
                if (src == null || outDir == null) { Console.Error.WriteLine("Use --repair-save <save folder> --out <new folder>."); return 2; }
                try { res = MoxSave.Repair(src, outDir); }
                catch (MoxSave.Refuse r) { res = new MoxSave.Result { Message = L.T("save.notRepaired", r.Token) }; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
                { res = new MoxSave.Result { Message = L.T("save.notRepaired", L.T("save.refuse.unreadable", e.Message)) }; }
            }
            (res.Ok ? Console.Out : Console.Error).WriteLine(L.R(res.Message));
            if (res.Ok && res.OutDir != null)
                Console.WriteLine($"   out: {res.OutDir}\n   src_md5: {res.SrcMd5}\n   out_md5: {res.OutMd5}\n   size: {res.OldSize} -> {res.NewSize}\n   insert_at: {res.InsertAt}\n   chunks: {res.Chunks}");
            Console.Out.Flush(); Console.Error.Flush();
            Environment.Exit(res.Ok ? 0 : 1);
        }

        // Clear Crash Doctor's history / undo that, the same two actions as the Settings page (History.cs):
        //   CrashDoctor.exe --clear-history      CrashDoctor.exe --undo-clear-history
        if (args.Contains("--clear-history") || args.Contains("--undo-clear-history"))
        {
            var res = args.Contains("--clear-history") ? History.Clear() : History.Undo();
            (res.Ok ? Console.Out : Console.Error).WriteLine(L.R(res.Message)); Console.Out.Flush(); Console.Error.Flush();
            Environment.Exit(res.Ok ? 0 : 1);
        }
        // Clear old logs / put them back, the same two actions as the Settings page (LogCleaner.cs):
        //   CrashDoctor.exe --clear-logs [--game "C:\path"]      CrashDoctor.exe --restore-logs [--game "C:\path"]
        if (args.Contains("--clear-logs") || args.Contains("--restore-logs"))
        {
            string? gp = null; for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--game") gp = args[i + 1];
            if (gp != null && !GameLocator.IsGameDir(gp)) { Console.Error.WriteLine("--game " + gp + " is not a Cyberpunk 2077 folder."); return 2; }
            var g = gp != null ? new GamePaths { GameDir = gp, Store = "manual" } : GameLocator.Locate();
            if (g == null) { Console.Error.WriteLine("Cyberpunk 2077 not found. Use --game <folder>."); return 2; }
            ModOrganizer.Attach(g);   // with MO2, its overwrite folder holds the logs too
            var res = args.Contains("--clear-logs") ? LogCleaner.Clear(g) : LogCleaner.Restore(g);
            (res.Ok ? Console.Out : Console.Error).WriteLine(L.R(res.Message)); Console.Out.Flush(); Console.Error.Flush();
            Environment.Exit(res.Ok ? 0 : 1);
        }

        // The saved report's path scrub on any text file, for the privacy fixtures (tools\test-proton.py):
        //   CrashDoctor.exe --scrub-test <in.txt> <out.txt>      the text is treated as the report's JSON
        if (Array.IndexOf(args, "--scrub-test") is var sti and >= 0 && sti + 2 < args.Length)
        {
            File.WriteAllText(args[sti + 2], HtmlExporter.ScrubPaths(File.ReadAllText(args[sti + 1])));
            Environment.Exit(0);
        }

        if (args.Any(a => a == "--json" || a == "--html"))
        {
            try
            {
                // under Proton a Linux shell passes Linux paths (/home/me/report.html); Wine.ArgPath turns them into Z:\... ones
                for (int i = 0; i < args.Length - 1; i++) if (args[i] is "--game" or "--json" or "--html") args[i + 1] = Wine.ArgPath(args[i + 1]);
                string? Value(string flag) { for (int i = 0; i < args.Length - 1; i++) if (args[i] == flag) return args[i + 1]; return null; }
                var gamePath = Value("--game");
                if (gamePath != null && !GameLocator.IsGameDir(gamePath)) { Console.Error.WriteLine("--game " + gamePath + " does not contain bin" + Path.DirectorySeparatorChar + "x64" + Path.DirectorySeparatorChar + "Cyberpunk2077.exe."); return 2; }
                var g = gamePath != null ? new GamePaths { GameDir = gamePath, Store = "manual" } : GameLocator.Locate();
                if (g == null) { Console.Error.WriteLine("Cyberpunk 2077 not found. Use --game <folder>."); return 2; }
                var dbg = Environment.GetEnvironmentVariable("CRASHDOCTOR_TIMING") == "1";
                void Say(string m) { if (dbg) Console.Error.WriteLine("  [cli] " + m); }
                // Find it from the command line, for the fixtures (0.8.2): each acts first, then the scan below reports.
                //   --findit-pin "Mod" | --findit-unpin "Mod" | --findit-link "Mod" "Needs" | --findit-unlink "Mod" "Needs"
                //   --bisect-start "<signature>" [--bisect-recent s|<days>] | --bisect-continue | --bisect-stop
                //   --bisect-recent alone (no start) prints what a recent-only hunt would test, with each mod's date
                for (int i = 0; i < args.Length - 1; i++)
                {
                    if (args[i] == "--findit-pin") FindIt.Pin(args[i + 1], true);
                    if (args[i] == "--findit-unpin") FindIt.Pin(args[i + 1], false);
                    if (args[i] is "--findit-link" or "--findit-unlink" && i + 2 < args.Length) FindIt.Link(args[i + 1], args[i + 2], args[i] == "--findit-link");
                }
                if (Value("--bisect-start") is { } bsig)
                {
                    ModOrganizer.Attach(g); var r0 = Scanner.Scan(g);
                    var win = Value("--bisect-recent"); var since = win == null ? null : FindIt.Since(r0, win);
                    if (win != null && (since == null || Bisect.CandidateCount(r0, since) == 0)) Console.WriteLine("not started: nothing installed or updated in that window");
                    else Bisect.Start(null!, r0, bsig, since, win);
                }
                else if (Value("--bisect-recent") is { } rwin)
                {
                    ModOrganizer.Attach(g); var r0 = Scanner.Scan(g); var since = FindIt.Since(r0, rwin);
                    Console.WriteLine(since == null ? "no such window (no good session known?)" : $"since {since:yyyy-MM-dd HH:mm}: {Bisect.CandidateCount(r0, since)} mod(s) to test, {r0.FindIt?.Undated ?? 0} without a date");
                    if (since != null)
                        foreach (var d in (r0.FindIt?.Dated ?? new()).Where(x => x.At >= since))
                            Console.WriteLine($"  {d.At:yyyy-MM-dd HH:mm}  {d.How,-7}  {(d.Kept ? "kept on " : "        ")}{d.Name}");
                }
                if (args.Contains("--bisect-stop")) Bisect.Save(null);
                if (args.Contains("--bisect-continue"))
                {
                    var r0 = Scanner.Scan(g); var bp = Bisect.Load();
                    var why = bp == null ? "no Find it run" : Bisect.ContinueAsIs(bp, r0);
                    Console.WriteLine(why == null ? "continued with the current setup" : "not continued: " + L.R(why));
                }
                Say("scan starting");
                var r = Scanner.Scan(g);
                Say("scan returned");
                for (int i = 0; i < args.Length - 1; i++)
                {
                    if (args[i] == "--json") { Say("serialising"); var json = L.Json(r, L.Current, new System.Text.Json.JsonSerializerOptions(Scanner.Json) { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }); Say($"serialised {json.Length} chars, writing"); File.WriteAllText(args[i + 1], HtmlExporter.ScrubPaths(json)); Say("written"); }
                    if (args[i] == "--html") { Say("exporting html"); HtmlExporter.Save(r, args[i + 1], !args.Contains("--no-mods")); Say("html written"); }
                }
                if (Wine.Active)
                {
                    // the Linux guide's command: say plainly where the report went and what this run could not see
                    foreach (var f in args.Select((a, i) => (a, i)).Where(x => x.a is "--html" or "--json" && x.i + 1 < args.Length)) Console.WriteLine("Report written to " + args[f.i + 1]);
                    Console.WriteLine($"Running under {Wine.Describe()}. Read from {(GamePaths.PrefixUser != null ? "the game's Proton prefix" : "this Wine prefix")}: {r.Sessions.Count} sessions.");
                }
                Console.WriteLine($"Scanned {g.GameDir}: {r.Sessions.Count} sessions, latest verdict: {(r.Latest != null ? L.R(r.Latest.Verdict) : "(no crash)")}");
                Console.Out.Flush();
                // A command-line run has finished the moment its output is written. Returning normally waits on
                // whatever non-background threads the WMI and event-log readers left behind, which can idle for
                // minutes; nothing useful happens in that time, so leave immediately.
                Say("done, exiting");
                Environment.Exit(0);
                return 0;
            }
            catch (Exception ex)
            {
                try { Directory.CreateDirectory(GamePaths.AppData); File.WriteAllText(Path.Combine(GamePaths.AppData, "last-cli-error.log"), Privacy.ScrubLinux(ex.ToString())); } catch { }
                Console.Error.WriteLine(ex); return 1;
            }
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }
}
