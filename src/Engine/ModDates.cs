using System.Globalization;
using System.Text.Json;

namespace CrashDoctor.Engine;

// When each mod was installed or last updated (0.8.3, for Find it's "recently installed or updated", promised to
// hunthippie on Nexus, 24 Nov 2026: "When something breaks right after an update, the newest mods are the obvious place
// to start").
//
// Only what is written down on the PC, and the most direct record first:
//   - Vortex: each mod's "installTime" in its state backup (AppData\Vortex\temp\state_backups_full, newest file). Vortex
//     sets it on install and again on an update. The backup is written about hourly, so a mod installed after the backup
//     was taken is dated by its staging folder instead: Vortex creates that folder when it installs or updates the mod
//     (checked 24 Nov 2026 on the reference PC: all six of the newest folders were created within a second of their
//     installTime, including ArchiveXL, updated into a folder that kept its old name).
//   - Mod Organizer 2: the time MO2 created the mod's folder (ModInventory.ReadMo2; meta.ini's own time is rewritten for
//     notes and endorsements too, so it says nothing).
//   - the game's own mod menu: when each mod's folder appeared (Modio.cs).
//   - anything else (hand installs): the newest creation or write time of the mod's own files (.archive, .xl, .reds,
//     .lua, .dll, .yaml, .tweak), never its settings or logs, which CET mods rewrite while the game runs.
// A mod with no readable date gets none, and the page says how many: being left out of a "recent" hunt for want of a
// date must be visible.
public sealed class ModDate
{
    public string Name { get; set; } = "";
    public DateTime At { get; set; }
    public string How { get; set; } = "";     // vortex | staging | mo2 | modio | files
    public bool Kept { get; set; }            // a framework, pinned, or needed by a pinned mod: Find it never switches it off
}

public static class ModDates
{
    static readonly string[] Ingredients = { ".archive", ".xl", ".reds", ".lua", ".dll", ".yaml", ".yml", ".tweak" };

    /// <summary>Every enabled mod whose install or update time can be read, newest first. Never throws.</summary>
    public static List<ModDate> Read(GamePaths g, ModInventory inv)
    {
        var res = new Dictionary<string, ModDate>(StringComparer.OrdinalIgnoreCase);
        void Put(string name, DateTime at, string how)
        {
            if (at == default || at > DateTime.Now.AddMinutes(5) || at.Year < 2015) return;   // a clock from the future, or a zeroed time
            if (!res.TryGetValue(name, out var cur) || at > cur.At) res[name] = new ModDate { Name = name, At = at, How = how };
        }
        var enabled = inv.Mods.Where(m => m.Status == "enabled").ToList();

        if (inv.Manager == "Vortex")
        {
            var (times, backupAt) = VortexInstallTimes();
            foreach (var m in enabled.Where(m => m.Source == null))
            {
                DateTime? staged = null;
                try { if (inv.StagingPath != null && m.Folder.Length > 0 && Directory.Exists(Path.Combine(inv.StagingPath, m.Folder))) staged = Directory.GetCreationTime(Path.Combine(inv.StagingPath, m.Folder)); } catch { }
                if (times.TryGetValue(m.Folder, out var at))
                {
                    // installed or updated after the backup was written: the backup cannot know yet, the folder does
                    if (staged is { } s && backupAt is { } b && s > b && s > at) Put(m.Name, s, "staging");
                    else Put(m.Name, at, "vortex");
                }
                else if (staged is { } s) Put(m.Name, s, "staging");
            }
        }
        else if (inv.Manager == ModOrganizer.ManagerName)
        {
            var on = new HashSet<string>(enabled.Select(m => m.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var (name, at, _) in inv.Mo2Installed) if (on.Contains(name)) Put(name, at, "mo2");
        }

        foreach (var (name, at, _) in inv.ModioInstalled)
            if (enabled.Any(m => m.Source == "mod.io" && m.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) Put(name, at, "modio");

        // hand installs, and anything a manager listed without a date of its own
        foreach (var m in enabled.Where(m => m.Source == null && !res.ContainsKey(m.Name)))
        {
            DateTime newest = default; int n = 0;
            foreach (var rel in m.Files)
            {
                if (!Ingredients.Contains(Path.GetExtension(rel).ToLowerInvariant())) continue;
                if (++n > 400) break;
                try
                {
                    var full = g.Find(rel); if (full == null) continue;
                    var fi = new FileInfo(full);
                    foreach (var t in new[] { fi.CreationTime, fi.LastWriteTime })
                        if (t > newest && t <= DateTime.Now.AddMinutes(5)) newest = t;
                }
                catch { }
            }
            if (newest != default) Put(m.Name, newest, "files");
        }
        return res.Values.OrderByDescending(x => x.At).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // installationPath -> installTime (local), and when the backup itself was written
    static (Dictionary<string, DateTime> times, DateTime? backupAt) VortexInstallTimes()
    {
        var times = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var dir = Path.Combine(GamePaths.VortexDir, "temp", "state_backups_full");
            if (!Directory.Exists(dir)) return (times, null);
            var file = new DirectoryInfo(dir).EnumerateFiles("*.json").OrderByDescending(f => f.LastWriteTime).FirstOrDefault();
            if (file == null || file.Length > 200_000_000) return (times, null);
            using var doc = JsonDocument.Parse(Files.ReadAllTextShared(file.FullName));
            if (!doc.RootElement.TryGetProperty("persistent", out var p) || !p.TryGetProperty("mods", out var ms) || !ms.TryGetProperty("cyberpunk2077", out var mods) || mods.ValueKind != JsonValueKind.Object)
                return (times, file.LastWriteTime);
            foreach (var m in mods.EnumerateObject())
            {
                if (m.Value.ValueKind != JsonValueKind.Object) continue;
                var path = m.Value.TryGetProperty("installationPath", out var ip) && ip.ValueKind == JsonValueKind.String ? ip.GetString() ?? m.Name : m.Name;
                if (!m.Value.TryGetProperty("attributes", out var at) || at.ValueKind != JsonValueKind.Object || !at.TryGetProperty("installTime", out var it)) continue;
                DateTime? t = it.ValueKind switch
                {
                    // an ISO time in UTC ("2026-11-24T02:27:34.355Z"); older Vortex versions may write milliseconds
                    JsonValueKind.String when DateTime.TryParse(it.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var u) => u.ToLocalTime(),
                    JsonValueKind.Number when it.TryGetInt64(out var ms2) && ms2 > 1_000_000_000_000 => DateTimeOffset.FromUnixTimeMilliseconds(ms2).LocalDateTime,
                    _ => null,
                };
                if (t is { } tt) times[path] = tt;
            }
            return (times, file.LastWriteTime);
        }
        catch { return (times, null); }
    }
}
