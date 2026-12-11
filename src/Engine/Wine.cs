using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace CrashDoctor.Engine;

// Running on Linux or a Steam Deck, through Steam's Proton (Wine) - route A1 in docs\LINUX-ESTIMATE.md.
//
// There is no Linux build. A Linux player runs this same Windows exe in the game's own Proton prefix, headless
// (CrashDoctor.exe --html <file>, see docs\LINUX-PROTON-GUIDE.md), and opens the report in their browser. Under Wine
// a few things the Windows code takes for granted are not true, and each would quietly produce a wrong report:
//
//   - The game is not where the registry says. Inside the prefix, Steam's registry key points at Proton's stub
//     Steam, not the real libraries, which are Linux folders reached through drive Z: (Z:\ is Linux's /).
//   - The game's settings, crash reports and saves are in the GAME's prefix
//     (<library>/steamapps/compatdata/1091500/pfx/drive_c/users/steamuser/...). Run in any other prefix, the
//     Windows folders are someone else's and the scan would say "no crashes".
//   - Windows' event log does not exist, and WMI answers with Wine's own made-up driver version and date.
//   - Paths carry the Linux account name (Z:\home\<name>\..., /home/<name>/...), which the report must not.
//
// Nothing here runs on Windows: Active is false there, and every caller checks it first.
public static class Wine
{
    [DllImport("kernel32", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern IntPtr GetModuleHandleW(string name);
    [DllImport("kernel32", CharSet = CharSet.Ansi, ExactSpelling = true, BestFitMapping = false)] static extern IntPtr GetProcAddress(IntPtr module, string name);
    [DllImport("kernel32")] static extern IntPtr GetProcessHeap();
    [DllImport("kernel32")] static extern bool HeapFree(IntPtr heap, uint flags, IntPtr mem);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr VersionFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void HostFn(out IntPtr sysname, out IntPtr release);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr DosNameFn(IntPtr unixPath);

    // Test seams, honoured only together with CRASHDOCTOR_TEST_ROOT (tools\make-proton-fixture.py):
    //   CRASHDOCTOR_TEST_WINE=1                behave as under Wine on Windows
    //   CRASHDOCTOR_TEST_LINUXROOT=<folder>    a Windows folder standing in for Linux's "/" (what Z:\ is under Wine)
    static string? TestEnv(string name) => GamePaths.TestRoot != null && Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : null;
    public static string? TestLinuxRoot => TestEnv("CRASHDOCTOR_TEST_LINUXROOT");

    static readonly Lazy<(bool on, string? version, string? host)> Detected = new(Detect);
    /// <summary>True under Wine or Proton (or the test seam). Always false on Windows.</summary>
    public static bool Active => Detected.Value.on;
    /// <summary>Wine's version, e.g. "9.0"; null when not known.</summary>
    public static string? Version => Detected.Value.version;
    /// <summary>"Linux 6.8.0-49-generic" as Wine reports the system it runs on; null when not known.</summary>
    public static string? Host => Detected.Value.host;

    static (bool, string?, string?) Detect()
    {
        // The documented way to tell Wine from Windows: Wine's ntdll exports wine_get_version, Windows' does not.
        try
        {
            var ntdll = GetModuleHandleW("ntdll.dll");
            var fv = ntdll == IntPtr.Zero ? IntPtr.Zero : GetProcAddress(ntdll, "wine_get_version");
            if (fv != IntPtr.Zero)
            {
                string? ver = null, host = null;
                try { ver = Marshal.PtrToStringAnsi(Marshal.GetDelegateForFunctionPointer<VersionFn>(fv)()); } catch { }
                try
                {
                    var fh = GetProcAddress(ntdll, "wine_get_host_version");
                    if (fh != IntPtr.Zero)
                    {
                        Marshal.GetDelegateForFunctionPointer<HostFn>(fh)(out var sys, out var rel);
                        host = $"{Marshal.PtrToStringAnsi(sys)} {Marshal.PtrToStringAnsi(rel)}".Trim();
                    }
                }
                catch { }
                return (true, ver, string.IsNullOrEmpty(host) ? null : host);
            }
        }
        catch { }
        if (TestEnv("CRASHDOCTOR_TEST_WINE") == "1") return (true, "test", "Linux (test)");
        return (false, null, null);
    }

    /// <summary>One line for the report's system field: what the game really runs on, since WMI only knows Wine's Windows.</summary>
    public static string Describe() => $"{Host ?? "Linux"} (Proton/Wine {Version ?? "?"})";

    /// <summary>
    /// The Windows path Wine shows for a Linux path ("/home/me/x" -> "Z:\home\me\x"). Asks Wine itself
    /// (kernel32's wine_get_dos_file_name), because a player can map drives differently; Z:\ is the default.
    /// </summary>
    public static string ToWindows(string unixPath)
    {
        if (TestLinuxRoot is { } root)
            return Path.Combine(new[] { root }.Concat(unixPath.Split('/', StringSplitOptions.RemoveEmptyEntries)).ToArray());
        try
        {
            var k32 = GetModuleHandleW("kernel32.dll");
            var f = k32 == IntPtr.Zero ? IntPtr.Zero : GetProcAddress(k32, "wine_get_dos_file_name");
            if (f != IntPtr.Zero)
            {
                var bytes = Encoding.UTF8.GetBytes(unixPath + "\0");
                var buf = Marshal.AllocHGlobal(bytes.Length);
                try
                {
                    Marshal.Copy(bytes, 0, buf, bytes.Length);
                    var res = Marshal.GetDelegateForFunctionPointer<DosNameFn>(f)(buf);
                    if (res != IntPtr.Zero)
                    {
                        var s = Marshal.PtrToStringUni(res);
                        HeapFree(GetProcessHeap(), 0, res);
                        if (!string.IsNullOrEmpty(s)) return s.StartsWith(@"\\?\") ? s[4..] : s;
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
        }
        catch { }
        return "Z:" + unixPath.Replace('/', '\\');
    }

    /// <summary>
    /// A path given on the command line. Under Wine a Linux shell hands over Linux paths ("/home/me/report.html",
    /// or "~/report.html" when quoted), which Windows code would read as relative to the current drive.
    /// </summary>
    public static string ArgPath(string p)
    {
        if (!Active || string.IsNullOrEmpty(p)) return p;
        if (p.StartsWith("~/") && Unix("HOME") is { } home) p = home.TrimEnd('/') + p[1..];
        return p.StartsWith('/') ? ToWindows(p) : p;
    }

    // Wine passes the Linux environment through; a Linux value is recognised by its leading "/".
    static string? Unix(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 1 } v && v.StartsWith('/') ? v : null;

    /// <summary>The Linux home folder of the account running this, as a Linux path; null when not known.</summary>
    public static string? HomeUnix => TestLinuxRoot != null ? null : Unix("HOME");

    /// <summary>Linux home folders to look in, as Windows paths: $HOME, then every folder under /home and /var/home.</summary>
    static IEnumerable<string> Homes()
    {
        if (HomeUnix is { } h) yield return ToWindows(h);
        foreach (var top in new[] { "/home", "/var/home" })
        {
            var dir = ToWindows(top);
            List<string> subs; try { subs = Directory.Exists(dir) ? Directory.EnumerateDirectories(dir).ToList() : new(); } catch { subs = new(); }
            foreach (var s in subs) yield return s;
        }
    }

    /// <summary>Steam's own folders on Linux: native, the ~/.steam links, Flatpak and Snap.</summary>
    static IEnumerable<string> SteamRoots()
    {
        // set by Steam when it starts a game through Proton, so it is the surest answer when present
        if (Unix("STEAM_COMPAT_CLIENT_INSTALL_PATH") is { } client) yield return ToWindows(client);
        foreach (var home in Homes())
            foreach (var rel in new[] { @".local\share\Steam", @".steam\steam", @".steam\root", @".var\app\com.valvesoftware.Steam\.local\share\Steam",
                                         @".var\app\com.valvesoftware.Steam\data\Steam", @"snap\steam\common\.local\share\Steam" })
            {
                var p = Path.Combine(home, rel);
                bool ok; try { ok = Directory.Exists(Path.Combine(p, "steamapps")); } catch { ok = false; }
                if (ok) yield return p;
            }
    }

    /// <summary>Every Steam library on the Linux side (Windows paths), from each Steam root's libraryfolders.vdf.</summary>
    public static IEnumerable<string> SteamLibraries()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in SteamRoots())
        {
            if (seen.Add(root)) yield return root;
            var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            string text; try { text = File.Exists(vdf) ? File.ReadAllText(vdf) : ""; } catch { text = ""; }
            foreach (Match m in Regex.Matches(text, "\"path\"\\s+\"([^\"]+)\""))
            {
                var p = m.Groups[1].Value.Replace(@"\\", @"\");
                var win = p.StartsWith('/') ? ToWindows(p) : p;   // Linux Steam writes Linux paths (an SD card: /run/media/...)
                if (seen.Add(win)) yield return win;
            }
        }
        // Proton's own variable for the game folder, when Steam started this run
        if (Unix("STEAM_COMPAT_INSTALL_PATH") is { } inst)
        {
            var w = ToWindows(inst);
            var lib = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(w)));   // <lib>\steamapps\common\<game>
            if (lib != null && seen.Add(lib)) yield return lib;
        }
    }

    /// <summary>
    /// The game's Proton prefix user folder (...\steamapps\compatdata\1091500\pfx\drive_c\users\steamuser) for a game
    /// installed at ...\steamapps\common\&lt;name&gt;; null when the game is not laid out like that or there is no prefix.
    /// </summary>
    public static string? PrefixUserFor(string gameDir)
    {
        try
        {
            var common = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(gameDir));
            var steamapps = common == null ? null : Path.GetDirectoryName(common);
            if (common == null || steamapps == null || !Path.GetFileName(common).Equals("common", StringComparison.OrdinalIgnoreCase)) return null;
            var users = Path.Combine(steamapps, "compatdata", "1091500", "pfx", "drive_c", "users");
            var steamuser = Path.Combine(users, "steamuser");
            if (Directory.Exists(steamuser)) return steamuser;
            // older prefixes, and some launchers, use the Linux account name instead of steamuser
            if (Directory.Exists(users))
                foreach (var u in Directory.EnumerateDirectories(users))
                    if (!Path.GetFileName(u).Equals("Public", StringComparison.OrdinalIgnoreCase) && Directory.Exists(Path.Combine(u, "AppData", "Local"))) return u;
        }
        catch { }
        return null;
    }

    static bool HasGameData(string localAppData) =>
        Directory.Exists(Path.Combine(localAppData, "REDEngine")) || Directory.Exists(Path.Combine(localAppData, "CD Projekt Red", "Cyberpunk 2077"));

    /// <summary>
    /// Under Proton, read the game's settings, crash reports and saves from the game's own prefix when this run is
    /// somewhere else (added to Steam as a non-Steam game, run with plain wine, ...). Inside the game's prefix, the
    /// usual Windows folders already are the game's and nothing changes. Crash Doctor's own history and settings stay
    /// where this run keeps them. Only ever decides where to read.
    /// </summary>
    public static void Attach(GamePaths g)
    {
        GamePaths.PrefixUser = null;
        if (!Active) return;
        if (PrefixUserFor(g.GameDir) is not { } user) return;
        var own = GamePaths.LocalAppData;
        var theirs = Path.Combine(user, "AppData", "Local");
        if (string.Equals(Path.GetFullPath(own).TrimEnd('\\'), Path.GetFullPath(theirs).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
        if (HasGameData(own) || !HasGameData(theirs)) return;
        GamePaths.PrefixUser = user;
    }
}

/// <summary>
/// Takes account names out of text that leaves the machine (HtmlExporter has the Windows half). Linux and Steam Deck
/// paths carry the Linux account name, which is often a real name: /home/&lt;name&gt;/..., /var/home/&lt;name&gt;/...
/// (Fedora Atomic, Bazzite), /run/media/&lt;name&gt;/... and /media/&lt;name&gt;/... (SD cards and USB drives), and
/// the same seen through Wine as Z:\home\&lt;name&gt;\.... Each in plain text, as a JSON string (\\) and with
/// forward slashes. Windows paths never look like this, so on Windows nothing changes.
/// </summary>
public static class Privacy
{
    // a separator: "\\" inside JSON, "\" in plain text, or "/"
    const string S = @"(?:\\\\|\\|/)";
    // the account name: up to the next separator, quote or space; \uXXXX is a JSON-escaped non-ASCII letter of it
    const string Name = @"(?:\\u[0-9A-Fa-f]{4}|[^\\/""'\s<>|*?:])+";
    // where a path can start: a drive letter (Z:), or the start of the text, a quote, a space or a bracket
    const string Start = @"(?:(?<=\b[A-Za-z]:)|(?<![^\s""'(\[=,;]))";
    static readonly Regex LinuxHome = new(Start + "(" + S + "(?:var" + S + ")?home" + S + "|" + S + "(?:run" + S + ")?media" + S + ")" + Name,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public const string UserToken = "%USER%";

    /// <summary>Linux account names out of <paramref name="text"/> (plain text or JSON).</summary>
    public static string ScrubLinux(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        // the fixtures' stand-in for "/" is reported the way Wine shows the real one, as Z:
        if (Wine.TestLinuxRoot is { } root)
        {
            var r = Path.TrimEndingDirectorySeparator(root);
            foreach (var form in new[] { r.Replace(@"\", @"\\"), r.Replace('\\', '/'), r })
                text = text.Replace(form, "Z:", StringComparison.OrdinalIgnoreCase);
        }
        // a home folder somewhere else ($HOME=/data/me): replaced whole, in every form it can take
        if (Wine.Active && Wine.HomeUnix is { Length: > 1 } home && !LinuxHome.IsMatch(home))
        {
            var h = home.TrimEnd('/');
            var z = "Z:" + h.Replace('/', '\\');
            foreach (var form in new[] { z.Replace(@"\", @"\\"), z, h })
                text = text.Replace(form, "%HOME%", StringComparison.OrdinalIgnoreCase);
        }
        return LinuxHome.Replace(text, m => m.Groups[1].Value + UserToken);
    }
}
