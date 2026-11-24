"""Builds the `quest` fixture: five crashes at one quest step, the case from BarnieSandlers69's report (Nexus bug
1176386, 18 Nov 2026) - the game's own code faulting five times with nothing logged, every time at Send in the Clowns
(mq035, meeting Ozob) with V in a car, honking for him.

    python tools/make-quest-fixture.py <outdir> [<folder holding a crash report's Cyberpunk2077.dmp>]

What it makes (scan it the usual way, CRASHDOCTOR_TEST_ROOT=<outdir>\\quest):
  - five sessions yesterday that stop without a shutdown, each with a crash report in ReportQueue
  - every report carries the small sample in tools\\fixtures\\quest: the stack text, the telemetry lines Crash Doctor
    reads (Streaming/MountState = Mounted) and a cut-down metadata.9.json whose trackedQuestEntry is the quest step
  - a Vortex install of 18 mods, among them React To Horn, Night City Living Streets (DeadDriverHorn.reds) and
    Evil Clown, plus the usual frameworks

With the dump folder given (Barnie's report lives in _scratch\\barnie-crash\\x\\crash-report, outside the repo, and no
dump is ever committed), every report gets that dump, so the five crashes share one fault: the verdict should say
"All 5 crashes happened at the same quest step: Send in the Clowns - Meet Ozob", list Evil Clown to check first and
push Find it. Without it the crashes have no fault to group by and the verdict says "5 of your crashes happened at the
same quest step" instead.
"""
import datetime, io, json, os, shutil, sys

ROOT = sys.argv[1]
DUMP = os.path.join(sys.argv[2], 'Cyberpunk2077.dmp') if len(sys.argv) > 2 else None
HERE = os.path.dirname(os.path.abspath(__file__))
SAMPLE = os.path.join(HERE, 'fixtures', 'quest')
NOW = datetime.datetime.now().replace(microsecond=0)


def W(path, text='', mode='w'):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    io.open(path, mode, encoding=None if 'b' in mode else 'utf-8').write(text)


fx = os.path.join(ROOT, 'quest')
if os.path.isdir(fx):
    shutil.rmtree(fx)
game = os.path.join(fx, 'game')
W(os.path.join(game, 'bin', 'x64', 'Cyberpunk2077.exe'), 'stub\n')
os.makedirs(os.path.join(fx, 'AppData', 'CrashDoctor'), exist_ok=True)
os.makedirs(os.path.join(fx, 'LocalAppData', 'CD Projekt Red', 'Cyberpunk 2077'), exist_ok=True)
queue = os.path.join(fx, 'LocalAppData', 'REDEngine', 'ReportQueue')
os.makedirs(queue, exist_ok=True)

# ---------------------------------------------------------------- mods (Vortex)
CET = r'bin\x64\plugins\cyber_engine_tweaks\mods'
MODS = {
    'React To Horn-20391-1-2-0-1760000001': [CET + r'\react_to_horn\init.lua', CET + r'\react_to_horn\modules\horn.lua'],
    'Night City Living Streets-21544-2-1-0-1760000002': [r'r6\scripts\NightCityLivingStreets\DeadDriverHorn.reds', r'r6\scripts\NightCityLivingStreets\Pedestrians.reds'],
    'Evil Clown-19210-1-0-3-1760000003': [r'r6\scripts\EvilClown\EvilClown.reds', r'archive\pc\mod\EvilClown.archive'],
    'NPV Maker-23001-0-4-20-1760000004': [r'red4ext\plugins\NPVMaker\NPVMaker.dll', r'r6\scripts\NPVMaker\WardrobeRefit.reds'],
    'Night City Allies-18822-3-0-1-1760000005': [r'archive\pc\mod\NightCityAllies.archive', r'r6\scripts\NightCityAllies\AllyWardrobe.reds', r'r6\scripts\NightCityAllies\AllyGuard.reds'],
    'Adaptive Traffic Headlights-17045-1-1-0-1760000006': [CET + r'\AdaptiveTrafficHeadlights\init.lua'],
    'Third Person Vehicle Camera Tool-16610-1-5-0-1760000007': [CET + r'\ThirdPersonVehicleCameraTool\init.lua'],
    'Vehicle Garage Util-15520-1-0-0-1760000008': [CET + r'\VehicleGarageUtil\init.lua'],
    'Apartment Birds-14420-1-0-0-1760000009': [CET + r'\ApartmentBirds\init.lua'],
    'Better Netrunning-13300-2-0-0-1760000010': [r'r6\scripts\BetterNetrunning\BetterNetrunning.reds'],
    'Rain Camera-12210-1-0-0-1760000011': [CET + r'\RainCamera\init.lua'],
    'Visual Holster-11100-1-3-0-1760000012': [CET + r'\VisualHolster\init.lua'],
    'NC Lives-10050-1-0-0-1760000013': [CET + r'\NCLives\init.lua'],
    'Gore Runners-10010-1-0-0-1760000014': [r'archive\pc\mod\GoreRunners.archive'],
    'ArchiveXL-4198-1-28-0-1760000015': [r'red4ext\plugins\ArchiveXL\ArchiveXL.dll'],
    'TweakXL-4197-1-12-0-1760000016': [r'red4ext\plugins\TweakXL\TweakXL.dll'],
    'Codeware-7780-1-21-0-1760000017': [r'red4ext\plugins\Codeware\Codeware.dll'],
    'Cyber Engine Tweaks-107-1-38-1-1760000018': [r'bin\x64\plugins\cyber_engine_tweaks.asi'],
}
files = []
for src, rels in MODS.items():
    for rel in rels:
        W(os.path.join(game, rel), '-- %s\n' % src.split('-')[0])
        files.append({'relPath': rel, 'source': src})
W(os.path.join(game, 'red4ext', 'RED4ext.dll'), 'dll')
W(os.path.join(game, 'vortex.deployment.json'), json.dumps({'instance': 'fixture', 'version': 1, 'deploymentMethod': 'hardlink',
                                                             'stagingPath': os.path.join(fx, 'staging'), 'targetPath': game, 'files': files}, indent=1))

# ---------------------------------------------------------------- five sessions that end in a crash
PLUGINS = [('ArchiveXL', '1.28.0'), ('TweakXL', '1.12.0'), ('Codeware', '1.21.0'), ('NPVMaker', '0.4.20')]
day = (NOW - datetime.timedelta(days=1)).replace(hour=19, minute=0, second=5)
for i in range(5):
    start = day + datetime.timedelta(minutes=14 * i)
    crash = start + datetime.timedelta(seconds=250 + 7 * i)
    t = lambda d, ms=0: (start + datetime.timedelta(seconds=d)).strftime('%Y-%m-%d %H:%M:%S') + '.%03d' % ms
    L = ['[%s] [info    ] [ 22044] [RED4ext] RED4ext (v1.31.0) is initializing...' % t(0, 101),
         '[%s] [info    ] [ 22044] [RED4ext] Product version: 2.50' % t(0, 102),
         '[%s] [info    ] [ 22044] [RED4ext] File version: 3.0.88.46235' % t(0, 103),
         '[%s] [info    ] [ 22044] [RED4ext] Loading plugins...' % t(1, 400)]
    for k, (name, ver) in enumerate(PLUGINS):
        L.append('[%s] [info    ] [ 22044] [RED4ext] %s (version: %s, author(s): someone) has been loaded' % (t(2 + k, 0), name, ver))
    L += ['[%s] [info    ] [ 22044] [RED4ext] %d plugin(s) loaded' % (t(6, 0), len(PLUGINS)),
          '[%s] [info    ] [ 22044] [RED4ext] RED4ext has been started' % t(6, 200)]
    W(os.path.join(game, 'red4ext', 'logs', 'red4ext-%s.log' % start.strftime('%Y-%m-%d-%H-%M-%S')), '\n'.join(L) + '\n')

    rep = os.path.join(queue, 'Cyberpunk2077-%s-%d-%d' % (crash.strftime('%Y%m%d-%H%M%S'), 22044 + i, 15036 + i))
    os.makedirs(os.path.join(rep, 'attch'))
    shutil.copy(os.path.join(SAMPLE, 'stacktrace.txt'), os.path.join(rep, 'stacktrace.txt'))
    shutil.copy(os.path.join(SAMPLE, 'telemetry.txt'), os.path.join(rep, 'attch', 'Cyberpunk2077.exe-%s-%d-%d.txt' % (crash.strftime('%Y%m%d-%H%M%S'), 22044 + i, 15036 + i)))
    shutil.copy(os.path.join(SAMPLE, 'metadata.9.json'), os.path.join(rep, 'attch', 'metadata.9.json'))
    if DUMP and os.path.exists(DUMP):
        shutil.copy(DUMP, os.path.join(rep, 'Cyberpunk2077.dmp'))

W(os.path.join(game, 'bin', 'x64', 'plugins', 'cyber_engine_tweaks', 'cyber_engine_tweaks.log'),
  '[%s] [info] CET version v1.38.1 [HEAD]\n[%s] [info] Game version 2.5\n' % (day.strftime('%Y-%m-%d %H:%M:%S'), day.strftime('%Y-%m-%d %H:%M:%S')))
W(os.path.join(game, 'r6', 'logs', 'redscript_rCURRENT.log'), '[INFO] Compiling 6 modules\n[INFO] Output successfully saved\n')
print('built quest ->', fx, '(with dumps)' if DUMP and os.path.exists(DUMP) else '(no dumps: crashes are not grouped by fault)')
