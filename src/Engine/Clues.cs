using System.Text.Json;
using System.Text.RegularExpressions;

namespace CrashDoctor.Engine;

// Where the player was in the story when the game died, and which installed mods mention it (0.8.3).
//
// BarnieSandlers69 (Nexus bug 1176386, 18 Nov 2026) crashed five times at one instruction inside the game's own code,
// with nothing logged in the two minutes before any of them. The logs could not name anything, but the save the game
// writes into every crash report could: all five were at the same quest step (Send in the Clowns, meeting Ozob) with
// V in a car, honking for him. A crash that comes back at one place in the story is a lead the logs never show, and
// "a mod that reacts to the horn" or "a mod about clowns" is then the shortest list to try first.
//
// What this may say, by the copy rules: the quest step is a fact read from the crash's own save (trackedQuestEntry in
// attch\metadata.9.json) and is said plainly, with the count. A mod whose name or files mention that quest is a lead
// from a name and is always labelled as one - never a cause.
public static class Clues
{
    // ------------------------------------------------------------------ quest names (knowledge\quests\quests.json)

    sealed class QuestFile { public List<QuestRow> Quests { get; set; } = new(); }
    sealed class QuestRow
    {
        public string Path { get; set; } = "";
        public string Name { get; set; } = "";
        public List<string> Keywords { get; set; } = new();
    }

    static List<QuestRow>? _quests;
    static readonly JsonSerializerOptions Opts = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    static List<QuestRow> Quests
    {
        get
        {
            if (_quests != null) return _quests;
            try
            {
                var f = Path.Combine(Knowledge.Dir, "quests", "quests.json");
                _quests = File.Exists(f) ? JsonSerializer.Deserialize<QuestFile>(Files.ReadAllTextShared(f), Opts)?.Quests : null;
            }
            catch { _quests = null; }
            // longest path first, so "a/b/c" wins over "a/b" when both are known
            return _quests = (_quests ?? new()).Where(q => q.Path.Length > 0).OrderByDescending(q => q.Path.Length).ToList();
        }
    }

    static QuestRow? Known(string entry)
    {
        var e = Norm(entry);
        return Quests.FirstOrDefault(q => e.Equals(Norm(q.Path), StringComparison.OrdinalIgnoreCase) || e.StartsWith(Norm(q.Path) + "/", StringComparison.OrdinalIgnoreCase));
    }

    static string Norm(string p) => p.Replace('\\', '/').Trim().Trim('/');

    /// <summary>
    /// "quests/minor_quest/mq035_ozob/mq035_ozob/02_meet_ozob" -> "Send in the Clowns - Meet Ozob". The quest's own
    /// name when the table knows it, the tidied folder name otherwise; the step is always the tidied last folder.
    /// </summary>
    public static string? QuestStepName(string? entry)
    {
        if (string.IsNullOrWhiteSpace(entry)) return null;
        var e = Norm(entry);
        var parts = e.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;
        var q = Known(e);
        string name; string[] rest;
        if (q != null)
        {
            name = q.Name;
            rest = e.Length > Norm(q.Path).Length ? e[(Norm(q.Path).Length + 1)..].Split('/', StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();
        }
        else
        {
            // quests/<kind>/<quest folder>/... (and ep1/quests/<kind>/<quest folder>/...)
            var at = Array.FindIndex(parts, p => p.Equals("quests", StringComparison.OrdinalIgnoreCase));
            var qi = at >= 0 && at + 2 < parts.Length ? at + 2 : 0;
            name = Tidy(parts[qi], keepId: true);
            rest = parts.Skip(qi + 1).ToArray();
        }
        var questFolder = q != null ? Norm(q.Path).Split('/')[^1] : null;
        var last = rest.LastOrDefault(p => !p.Equals(questFolder, StringComparison.OrdinalIgnoreCase));
        var step = last == null ? "" : Tidy(last, keepId: false);
        return step.Length == 0 || step.Equals(name, StringComparison.OrdinalIgnoreCase) ? name : name + " - " + step;
    }

    // "02_meet_ozob" -> "Meet Ozob"; "mq035_ozob" -> "mq035 Ozob" (keepId) or "Ozob"
    static string Tidy(string folder, bool keepId)
    {
        var s = Regex.Replace(folder, @"^\d+[a-z]?_", "");
        var id = Regex.Match(s, @"^([a-z]{1,4}\d{2,4})(?:_|$)", RegexOptions.IgnoreCase);
        if (id.Success) s = s[id.Length..];
        var words = s.Split('_', StringSplitOptions.RemoveEmptyEntries).Select(w => w.Length > 0 ? char.ToUpperInvariant(w[0]) + w[1..] : w).ToList();
        if (keepId && id.Success) words.Insert(0, id.Groups[1].Value.ToLowerInvariant());
        return string.Join(" ", words);
    }

    // Words too ordinary to say anything about a mod: quest-step verbs and the parts of every quest path.
    static readonly HashSet<string> Ordinary = new(StringComparer.OrdinalIgnoreCase)
    {
        "quest", "quests", "main", "minor", "side", "street", "stories", "activities", "activity", "meta", "metaquest",
        "phase", "scene", "part", "start", "intro", "outro", "ending", "done", "final", "default", "prologue",
        "meet", "meeting", "talk", "call", "wait", "drive", "find", "enter", "leave", "follow", "return", "reach", "go",
        "with", "from", "into", "after", "before", "the", "and", "for", "back", "home", "apartment", "car", "vehicle",
    };

    /// <summary>The words a mod would carry if it were about this quest step: its id (mq035), the NPC in its folder
    /// name (ozob), the step's own words, and any keywords the table gives it (clown).</summary>
    public static List<string> QuestWords(string entry)
    {
        var e = Norm(entry);
        var words = new List<string>();
        var q = Known(e);
        foreach (var part in e.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.Equals("quests", StringComparison.OrdinalIgnoreCase) || part.Equals("ep1", StringComparison.OrdinalIgnoreCase) || part.EndsWith("_quest", StringComparison.OrdinalIgnoreCase)) continue;
            var id = Regex.Match(part, @"^([a-z]{1,4}\d{2,4})(?:_|$)", RegexOptions.IgnoreCase);
            if (id.Success) words.Add(id.Groups[1].Value.ToLowerInvariant());
            foreach (var w in Regex.Replace(part, @"^\d+[a-z]?_", "").Split('_', StringSplitOptions.RemoveEmptyEntries))
                if (w.Length >= 4 && !Regex.IsMatch(w, @"^\d") && !(id.Success && w.Equals(id.Groups[1].Value, StringComparison.OrdinalIgnoreCase))) words.Add(w.ToLowerInvariant());
        }
        if (q != null) words.AddRange(q.Keywords.Select(k => k.ToLowerInvariant()));
        return words.Where(w => w.Length >= 4 && !Ordinary.Contains(w)).Distinct().ToList();
    }

    // ------------------------------------------------------------------ words of a mod

    // the folders every mod has, which say nothing about what it does
    static readonly HashSet<string> Plumbing = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "x64", "plugins", "cyber", "engine", "tweaks", "cyber_engine_tweaks", "mods", "mod", "archive", "pc", "r6",
        "scripts", "red4ext", "init", "lua", "reds", "xl", "yaml", "yml", "json", "dll", "txt", "ini", "md", "png", "jpg",
        "log", "logs", "data", "lib", "libs", "modules", "module", "config", "settings", "readme", "license", "the", "and",
        "for", "redscript", "archivexl", "tweakxl", "codeware", "cache", "sqlite3", "db", "inkatlas", "inkcharacter",
    };

    /// <summary>"EvilClown\DeadDriverHorn.reds" -> evil, clown, dead, driver, horn. CamelCase, underscores and dots all split.</summary>
    public static IEnumerable<string> Split(string s)
    {
        foreach (var chunk in Regex.Split(s, @"[^A-Za-z0-9]+"))
        {
            if (chunk.Length == 0 || Plumbing.Contains(chunk)) continue;   // "red4ext" is a folder, not "red" and "4ext"
            foreach (Match m in Regex.Matches(chunk, @"[A-Z]+(?![a-z])|[A-Z]?[a-z]+|\d+[a-z]*"))
                if (m.Value.Length >= 2) yield return m.Value.ToLowerInvariant();
            // "mq035" and "nca" stay whole too, so an id is matched as an id
            if (chunk.Length >= 3) yield return chunk.ToLowerInvariant();
        }
    }

    /// <summary>The distinct words of a mod's name and of its files' names and folders, plumbing left out.</summary>
    public static List<string> WordsOf(ModRow m)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var w in Split(m.Name)) set.Add(w);
        foreach (var f in m.Files.Take(3000)) foreach (var w in Split(f)) set.Add(w);
        return set.Where(w => w.Length >= 3 && !Plumbing.Contains(w) && !Regex.IsMatch(w, @"^\d+$")).OrderBy(w => w, StringComparer.Ordinal).Take(400).ToList();
    }

    /// <summary>A word of a mod matches a key when it is the key, or starts with it and the key is long enough to mean something.</summary>
    public static bool Matches(string word, string key) => word == key || (key.Length >= 4 && word.StartsWith(key, StringComparison.Ordinal));

    /// <summary>Enabled mods whose words contain any of the keys, with the first key each one matched.</summary>
    public static List<(string mod, string key)> ModsMentioning(ModInventory inv, IReadOnlyCollection<string> keys)
    {
        var hits = new List<(string, string)>();
        if (keys.Count == 0) return hits;
        foreach (var m in inv.Mods.Where(m => m.Status == "enabled" && !Bisect.IsFramework(m.Name)))
        {
            var words = WordsOf(m);
            var key = keys.FirstOrDefault(k => words.Any(w => Matches(w, k)));
            if (key != null && !hits.Any(h => h.Item1.Equals(m.Name, StringComparison.OrdinalIgnoreCase))) hits.Add((m.Name, key));
        }
        return hits;
    }

    // ------------------------------------------------------------------ verdict sentences

    /// <summary>
    /// Repeating crashes at one quest step say so plainly, and the mods that mention that quest are listed to check
    /// first. Per fault (the same instruction), and among crashes that have no dump to tell them apart.
    /// </summary>
    public static void SayQuestStep(CollectedData d, List<CrashGroup> groups, List<Session> sessions)
    {
        foreach (var g in groups.Where(g => g.Count >= 2))
        {
            var members = sessions.Where(s => g.SessionIds.Contains(s.Id) && s.EndKind != EndKind.Hang).ToList();
            Say(d, members, members.Count);
        }
        // no dump, so no fault to group by: crashes at the same step are still worth saying
        foreach (var byStep in sessions.Where(s => s.Signature == null && s.QuestStep != null && s.EndKind is not (EndKind.Clean or EndKind.Running or EndKind.Hang))
                                       .GroupBy(s => s.QuestStep!, StringComparer.OrdinalIgnoreCase))
            Say(d, byStep.ToList(), 0);
    }

    static void Say(CollectedData d, List<Session> members, int ofFault)
    {
        var top = members.Where(s => s.QuestStep != null).GroupBy(s => s.QuestStep!, StringComparer.OrdinalIgnoreCase).OrderByDescending(x => x.Count()).FirstOrDefault();
        if (top == null || top.Count() < 2) return;
        var same = top.ToList();
        var step = same.Select(s => s.QuestName).FirstOrDefault(n => n != null) ?? QuestStepName(top.Key) ?? top.Key;
        var sentence = ofFault == 0 ? L.P("verdict.sameStepN", same.Count, step)
                     : same.Count == ofFault ? L.P("verdict.sameStepAll", same.Count, step)
                     : L.P("verdict.sameStepSome", same.Count, ofFault, step);
        var vehicle = same.All(s => s.Mounted == true) ? L.T("verdict.sameStepVehicle") : "";
        var keys = QuestWords(top.Key);
        var mods = ModsMentioning(d.Mods, keys).Take(6).ToList();
        var lead = keys.Count == 0 ? ""
                 : mods.Count > 0 ? L.T("verdict.sameStepMods", L.List(keys), L.List(mods.Select(m => m.mod).ToList()))
                 : L.T("verdict.sameStepNoMods", L.List(keys));
        foreach (var s in same)
        {
            s.Verdict = L.Cat(s.Verdict, sentence, vehicle, lead);
            foreach (var (mod, key) in mods)
                if (!s.Suspects.Any(x => x.Mod.Equals(mod, StringComparison.OrdinalIgnoreCase)))
                    s.Suspects.Add(new Suspect { Mod = mod, Level = "low", Why = L.T("suspect.questWord", key, step), Actions = { new UiAction("mods", L.T("act.seeModList")) } });
        }
    }

    /// <summary>
    /// The same fault again and again with nothing logged: no log will ever name it, but a crash that can be brought
    /// back on demand is exactly what Find it is for. The verdict says so and the page shows the button.
    /// </summary>
    public static void SayFindIt(List<CrashGroup> groups, List<Session> sessions)
    {
        foreach (var g in groups.Where(g => g.Count >= 2))
            foreach (var s in sessions.Where(s => g.SessionIds.Contains(s.Id) && s.NothingNamed && s.EndKind != EndKind.Hang))
            {
                s.FindItPush = g.Signature;
                s.Verdict = L.Cat(s.Verdict, L.T("verdict.findItPush"));
            }
    }
}
