using System.Text.Json;
using System.Text.RegularExpressions;

namespace CrashDoctor.Engine;

// A saved report is the same interface with the data baked in, so it opens anywhere without the app.
//
// It is also the thing people paste into forum threads, which makes it the one output that leaves the machine.
// Two things therefore never travel in it:
//
//   - Absolute paths under the user's profile. They carry the Windows account name, which is often a real name,
//     and they are useless to a reader anyway: the files they point at are not in the report.
//   - Optionally the mod list, because naming every mod someone has installed is a more personal disclosure than
//     it looks, and the person sharing it should be the one deciding.
//
// The live window is unaffected - this only shapes the saved copy.
public static class HtmlExporter
{
    public static string UiDir => Path.Combine(AppContext.BaseDirectory, "ui");

    public static void Save(Report r, string path, bool includeModList = true)
    {
        var safe = Sanitise(r, includeModList);
        // The report travels in the language the window shows, with its words for the page around it, and - when that
        // is not English - in English as well, so whoever it is posted to can switch it to English with one click.
        string Rendered(Lang l) => ScrubPaths(L.Json(safe, l, Scanner.Json)).Replace("</script", "<" + @"\" + "/script");
        string Dict(Lang l) => l.Raw.ToJsonString().Replace("</script", "<" + @"\" + "/script");
        var lang = L.Current;
        var inject = "<script>window.EXPORTED=" + Rendered(lang) + ";window.EXPORTED_LANG=" + Dict(lang) + ";window.EXPORTED_CODE=\"" + lang.Code + "\";"
            + (lang.Code != "en" ? "window.EXPORTED_EN=" + Rendered(L.En) + ";window.EXPORTED_LANG_EN=" + Dict(L.En) + ";" : "")
            + "</script>\n</body>";
        var html = File.ReadAllText(Path.Combine(UiDir, "index.html")).Replace("</body>", inject);
        File.WriteAllText(path, html);
    }

    /// <summary>Round-trip through JSON to get a copy, so shaping the saved report cannot disturb the live one.</summary>
    static Report Sanitise(Report r, bool includeModList)
    {
        var clone = JsonSerializer.Deserialize<Report>(Scanner.ToJson(r), Scanner.Json) ?? r;
        var removed = new List<string>();
        // the words behind "what were you doing" are for the live window only (the saved page hides that box)
        foreach (var m in clone.ModsList) m.Words = null;

        var shots = clone.Sessions.Count(s => s.Screenshot != null);
        foreach (var s in clone.Sessions) s.Screenshot = null;
        if (shots > 0) removed.Add(L.P("privacy.screenshots", shots));

        if (!includeModList)
        {
            // The table is the obvious place, but most of the names actually escape through the requirements page,
            // which lists every mod needing each framework, and through the area panel. Withholding the list has to
            // mean withholding the names, or the option is a false promise.
            var n = clone.ModsList.Count;
            clone.ModsList = new List<ModRow>();
            foreach (var q in clone.Requirements) q.NeededBy = new List<string>();
            foreach (var s2 in clone.Sessions) s2.AreaMods = new List<AreaMod>();
            clone.FindIt = null;   // Find it's groups and pins name mods too (0.8.2)
            if (n > 0) removed.Add(L.P("privacy.mods", n));
        }

        clone.Privacy = removed.Count > 0
            ? L.Cat(L.T("privacy.removed", string.Join("; ", removed)), includeModList ? "" : L.T("privacy.namedStill"))
            : L.T("privacy.plain");
        return clone;
    }

    // A catch-all rather than a list of known fields: anything that ends up in the report later is covered without
    // anyone having to remember this file exists.
    // The command line's --json goes through it too: that file is made for pasting into a thread.
    internal static string ScrubPaths(string json)
    {
        // Linux and Steam Deck paths first (Z:\home\<name>, /home/<name>, SD cards ...): under Proton the game, its
        // logs and its Steam library all sit there (Privacy in Wine.cs). Windows paths never look like that.
        json = Privacy.ScrubLinux(json);
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (profile.Length > 3)
        {
            var back = profile;                                   // C:\Users\name
            var fwd = profile.Replace('\\', '/');                 // C:/Users/name
            var escaped = back.Replace(@"\", @"\\");              // as it appears inside JSON
            var ascii = JsonSerializer.Serialize(back).Trim('"'); // the same with letters outside ASCII as \uXXXX, as the saved report writes them
            foreach (var form in new[] { ascii, escaped, fwd, back })
                json = json.Replace(form, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        }
        // any other account's profile path too, in case the game or a mod lives under one
        // (\uXXXX: the report's JSON escapes letters outside ASCII, so an accented letter in the name is six plain
        // characters there; without this alternative the name was cut at the first such letter and the rest of it stayed
        // in the report - 0.8.4. Repeated separators: a log that quotes a path already escaped.)
        json = Regex.Replace(json, @"[A-Za-z]:(?:\\\\|/)+Users(?:\\\\|/)+(?:\\u[0-9A-Fa-f]{4}|[^\\/""])+", "%USERPROFILE%", RegexOptions.IgnoreCase);
        return json;
    }
}
