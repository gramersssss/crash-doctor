"""Builds the Proton fixtures (0.8.4): Cyberpunk 2077 installed through Steam on Linux / a Steam Deck, the game run by
Proton, and Crash Doctor's Windows exe scanning it headless (route A1, docs\\LINUX-ESTIMATE.md and
docs\\LINUX-PROTON-GUIDE.md).

    python tools/make-proton-fixture.py <outdir>

Two scenarios, each a stand-in Linux file system under <scenario>\\linuxroot (what Wine shows as Z:\\):

  proton       the game on an SD card library (/run/media/tester/SDCARD), listed in the libraryfolders.vdf of a
               native Steam in /home/tester/.local/share/Steam - the Steam Deck layout
  proton-home  the game in the home library itself (/home/tester/.local/share/Steam) - the usual desktop layout

In both, the game's crash reports, settings and saves are only in the game's own Proton prefix
(<library>/steamapps/compatdata/1091500/pfx/drive_c/users/steamuser/...). The scenario's LocalAppData (the prefix
Crash Doctor itself runs in) is empty, as when it was added to Steam as a non-Steam game: the scan must still read the
game's prefix. Two sessions: one quit through the menu, one that crashed (a crash report in the prefix's ReportQueue,
from the small sample in tools\\fixtures\\quest). The RED4ext and redscript logs carry the Linux paths a real Proton
run writes (Z:\\home\\tester\\..., /home/tester/...).

Scan (no --game: finding the game is part of the test):

    set CRASHDOCTOR_TEST_ROOT=<outdir>\\proton
    set CRASHDOCTOR_TEST_WINE=1
    set CRASHDOCTOR_TEST_LINUXROOT=<outdir>\\proton\\linuxroot
    CrashDoctor.exe --json out.json --html out.html

Expected: the game found in the SD card (or home) library, 2 sessions, the crash found, system "Linux (test) ·
Proton/Wine test", the driver "not readable under Proton", the event-log line instead of an error, no WebView2 or
Visual C++ rows in Requirements, no driver-age rule, and the name "tester" nowhere in the JSON or the HTML.
tools\\test-proton.py runs these checks. Under real Wine (the CI job) CRASHDOCTOR_TEST_WINE is not needed.
"""
import datetime, io, json, os, shutil, sys

ROOT = sys.argv[1] if len(sys.argv) > 1 else '.'
HERE = os.path.dirname(os.path.abspath(__file__))
SAMPLE = os.path.join(HERE, 'fixtures', 'quest')
NOW = datetime.datetime.now().replace(microsecond=0)
USER = 'tester'


def W(path, text=''):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    io.open(path, 'w', encoding='utf-8', newline='\n').write(text)


def P(base, unix):
    """A Linux path inside the stand-in root."""
    return os.path.join(base, *[x for x in unix.split('/') if x])


def build(name, library_unix):
    fx = os.path.join(ROOT, name)
    if os.path.isdir(fx):
        shutil.rmtree(fx)
    lr = os.path.join(fx, 'linuxroot')
    home_steam = '/home/%s/.local/share/Steam' % USER
    os.makedirs(os.path.join(fx, 'LocalAppData'))            # Crash Doctor's own prefix: nothing of the game's
    os.makedirs(os.path.join(fx, 'AppData', 'CrashDoctor'))

    # Steam on Linux: libraryfolders.vdf lists libraries as Linux paths
    libs = [home_steam] + ([library_unix] if library_unix != home_steam else [])
    vdf = '"libraryfolders"\n{\n' + ''.join(
        '\t"%d"\n\t{\n\t\t"path"\t\t"%s"\n\t\t"label"\t\t""\n\t\t"apps"\n\t\t{\n%s\t\t}\n\t}\n'
        % (i, lib, '\t\t\t"1091500"\t\t"71000000000"\n' if lib == library_unix else '') for i, lib in enumerate(libs)) + '}\n'
    W(P(lr, home_steam + '/steamapps/libraryfolders.vdf'), vdf)
    W(P(lr, home_steam + '/steamapps/appmanifest_228980.acf'), '"AppState"\n{\n\t"appid"\t\t"228980"\n\t"installdir"\t\t"Steamworks Shared"\n}\n')

    lib = P(lr, library_unix)
    W(os.path.join(lib, 'steamapps', 'appmanifest_1091500.acf'),
      '"AppState"\n{\n\t"appid"\t\t"1091500"\n\t"name"\t\t"Cyberpunk 2077"\n\t"installdir"\t\t"Cyberpunk 2077"\n}\n')
    game = os.path.join(lib, 'steamapps', 'common', 'Cyberpunk 2077')
    game_z = 'Z:' + (library_unix + '/steamapps/common/Cyberpunk 2077').replace('/', '\\')
    W(os.path.join(game, 'bin', 'x64', 'Cyberpunk2077.exe'), 'stub\n')
    W(os.path.join(game, 'red4ext', 'RED4ext.dll'), 'dll')
    for plugin in ('ArchiveXL', 'TweakXL', 'Codeware'):
        W(os.path.join(game, 'red4ext', 'plugins', plugin, plugin + '.dll'), 'dll')
    W(os.path.join(game, 'bin', 'x64', 'plugins', 'cyber_engine_tweaks.asi'), 'asi')
    W(os.path.join(game, 'bin', 'x64', 'plugins', 'cyber_engine_tweaks', 'mods', 'SimpleFlashlight', 'init.lua'), 'return {}\n')
    W(os.path.join(game, 'r6', 'scripts', 'BetterLoot', 'BetterLoot.reds'), '// BetterLoot\n')
    W(os.path.join(game, 'archive', 'pc', 'mod', 'nicerhair.archive'), 'x' * 4096)
    W(os.path.join(game, 'engine', 'tools', 'scc.exe'), 'stub')

    # the game's Proton prefix: where its settings, crash reports and saves really are
    pfx_user = os.path.join(lib, 'steamapps', 'compatdata', '1091500', 'pfx', 'drive_c', 'users', 'steamuser')
    local = os.path.join(pfx_user, 'AppData', 'Local')
    W(os.path.join(local, 'CD Projekt Red', 'Cyberpunk 2077', 'UserSettings.json'), json.dumps({'var': [
        {'name': 'FrameGeneration', 'value': 'Off'}, {'name': 'RayTracing', 'value': 'false'},
        {'name': 'TextureQuality', 'value': 'High'}, {'name': 'Resolution', 'value': '1280x800'},
        {'name': 'ResolutionScaling', 'value': 'FSR3'}]}, indent='\t'))
    os.makedirs(os.path.join(pfx_user, 'Saved Games', 'CD Projekt Red', 'Cyberpunk 2077'))
    os.makedirs(os.path.join(pfx_user, 'AppData', 'Roaming'))
    os.makedirs(os.path.join(os.path.dirname(pfx_user), 'Public'))
    queue = os.path.join(local, 'REDEngine', 'ReportQueue')
    os.makedirs(queue)

    PLUGINS = [('ArchiveXL', '1.28.0'), ('TweakXL', '1.12.0'), ('Codeware', '1.21.0')]
    day = (NOW - datetime.timedelta(days=1)).replace(hour=20, minute=10, second=3)
    sessions = [(day, 74, False), (day + datetime.timedelta(hours=2), 4.2, True)]
    for start, minutes, crashed in sessions:
        end = start + datetime.timedelta(minutes=minutes)
        t = lambda d, ms=0: (start + datetime.timedelta(seconds=d)).strftime('%Y-%m-%d %H:%M:%S') + '.%03d' % ms
        L = ['[%s] [info    ] [   212] [RED4ext] RED4ext (v1.31.0) is initializing...' % t(0, 101),
             '[%s] [info    ] [   212] [RED4ext] Product version: 2.50' % t(0, 102),
             '[%s] [info    ] [   212] [RED4ext] File version: 3.0.88.46235' % t(0, 103),
             '[%s] [info    ] [   212] [RED4ext] Root directory: %s' % (t(0, 104), game_z),
             '[%s] [info    ] [   212] [RED4ext] Loading plugins...' % t(1, 400)]
        for k, (n, ver) in enumerate(PLUGINS):
            L.append('[%s] [info    ] [   212] [RED4ext] %s (version: %s, author(s): someone) has been loaded' % (t(2 + k, 0), n, ver))
        L += ['[%s] [info    ] [   212] [RED4ext] %d plugin(s) loaded' % (t(6, 0), len(PLUGINS)),
              '[%s] [info    ] [   212] [RED4ext] RED4ext has been started' % t(6, 200)]
        if not crashed:
            L.append('[%s] [info    ] [   212] [RED4ext] RED4ext has been shut down' % (end.strftime('%Y-%m-%d %H:%M:%S') + '.880'))
        W(os.path.join(game, 'red4ext', 'logs', 'red4ext-%s.log' % start.strftime('%Y-%m-%d-%H-%M-%S')), '\n'.join(L) + '\n')
        if crashed:
            crash = end
            rep = os.path.join(queue, 'Cyberpunk2077-%s-%d-%d' % (crash.strftime('%Y%m%d-%H%M%S'), 212, 388))
            os.makedirs(os.path.join(rep, 'attch'))
            shutil.copy(os.path.join(SAMPLE, 'stacktrace.txt'), os.path.join(rep, 'stacktrace.txt'))
            shutil.copy(os.path.join(SAMPLE, 'telemetry.txt'), os.path.join(rep, 'attch', 'Cyberpunk2077.exe-%s-212-388.txt' % crash.strftime('%Y%m%d-%H%M%S')))
            shutil.copy(os.path.join(SAMPLE, 'metadata.9.json'), os.path.join(rep, 'attch', 'metadata.9.json'))
    W(os.path.join(local, 'REDEngine', 'CrashReporter.log'),
      '%s -07:00|INFO|Redbug.Reporter.CP2077.App|Crash Reporter launched.\n' % sessions[-1][0].strftime('%m/%d/%Y %H:%M:%S'))

    last = sessions[-1][0]
    W(os.path.join(game, 'bin', 'x64', 'plugins', 'cyber_engine_tweaks', 'cyber_engine_tweaks.log'),
      '[%s] [info] CET version v1.38.1 [HEAD]\n[%s] [info] Game version 2.5\n[%s] [info] CET path: "%s\\bin\\x64\\plugins\\cyber_engine_tweaks"\n'
      % (last.strftime('%Y-%m-%d %H:%M:%S'), last.strftime('%Y-%m-%d %H:%M:%S'), last.strftime('%Y-%m-%d %H:%M:%S'), game_z))
    # a redscript error naming a file by the Linux path Wine gives it, so the path reaches the report
    W(os.path.join(game, 'r6', 'logs', 'redscript_rCURRENT.log'),
      '[INFO] Compiling 2 modules\n[ERROR] At Z:\\home\\%s\\Downloads\\BetterLoot\\r6\\scripts\\BetterLoot\\BetterLoot.reds:3:\n'
      'unresolved reference LootThing\n[ERROR] At /home/%s/.local/share/Steam/steamapps/common/x.reds:1:\nunresolved reference Y\n' % (USER, USER))
    print('built %-12s->' % name, fx, '(game in %s)' % library_unix)


build('proton', '/run/media/%s/SDCARD' % USER)
build('proton-home', '/home/%s/.local/share/Steam' % USER)
