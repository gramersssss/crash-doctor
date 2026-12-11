"""Checks route A1 (0.8.4): the Windows exe scanning a Proton install headless, as a Linux player runs it.

    python tools/test-proton.py <CrashDoctor.exe> <fixtures folder> <scratch folder> [--wine]

<fixtures folder> holds what make-proton-fixture.py built (proton, proton-home). Each scenario is copied into the
scratch folder first. On Windows the exe is told to behave as under Wine (CRASHDOCTOR_TEST_WINE); with --wine (the
Linux CI job) it is started through `wine` and really is under Wine, and every path handed to it is the Z:\\ path Wine
shows for the Linux one.

What it checks, for each scenario:
  1. the game is found without --game, in the right Steam library (vdf on the Linux side, Z:\\ paths)
  2. the game's crash reports, settings and sessions are read from the game's Proton prefix
  3. system says Proton/Wine; the driver is "not readable under Proton"; no driver-age rule; the event-log line
     replaces any "could not read the Windows event log" error; no WebView2 / Visual C++ rows in Requirements
  4. the Linux account name ("tester") is nowhere in the JSON or the HTML, and %USER% is
  5. --game and --html given as Linux paths (/run/media/..., /home/...) work
  6. run inside the game's prefix (its folders are this run's own), nothing is redirected
then fresh and healthy (make-fixtures.py), when built: the right number of sessions and no rule firing under Wine,
and once: --scrub-test on every path form (Linux, Wine Z:\\, JSON-escaped, non-ASCII Windows name).
Exit code 1 on any failure.
"""
import io, json, os, re, shutil, subprocess, sys

EXE, SRC, WORK = sys.argv[1], sys.argv[2], sys.argv[3]
WINE = '--wine' in sys.argv
USER = 'tester'
fails = []


def check(ok, what):
    print(('  ok    ' if ok else '  FAIL  ') + what)
    if not ok:
        fails.append(what)


def win(p):
    """The path the exe sees: Z:\\... under real Wine, unchanged on Windows."""
    return 'Z:' + os.path.abspath(p).replace('/', '\\') if WINE else p


def run(args, fx, extra_env=None):
    env = dict(os.environ, CRASHDOCTOR_TEST_ROOT=win(fx), CRASHDOCTOR_TEST_LINUXROOT=win(os.path.join(fx, 'linuxroot')))
    if not WINE:
        env['CRASHDOCTOR_TEST_WINE'] = '1'
    else:
        env.setdefault('WINEDEBUG', '-all')
    env.update(extra_env or {})
    cmd = (['wine'] if WINE else []) + [EXE] + args
    p = subprocess.run(cmd, env=env, capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=900)
    return p.returncode, (p.stdout or '') + (p.stderr or '')


def load(p):
    return json.load(io.open(p, encoding='utf-8')) if os.path.exists(p) else None


def scenario(name, lib_rel):
    print('== ' + name)
    fx = os.path.join(WORK, name)
    if os.path.exists(fx):
        shutil.rmtree(fx)
    shutil.copytree(os.path.join(SRC, name), fx)
    j, h = os.path.join(WORK, name + '.json'), os.path.join(WORK, name + '.html')
    for f in (j, h):
        if os.path.exists(f):
            os.remove(f)
    code, out = run(['--json', win(j), '--html', win(h)], fx)
    print('  exe: exit %d, %s' % (code, out.strip().replace('\n', ' | ')[:300]))
    r = load(j)
    check(code == 0 and r is not None, 'scan ran without --game and wrote the JSON')
    if r is None:
        return
    gp = r['game']['path']
    # the report shows it the way Wine does (Z:\...), with the account name already taken out
    check(gp.startswith('Z:\\' + lib_rel.replace(USER, '%USER%') + '\\') and gp.endswith('steamapps\\common\\Cyberpunk 2077'), 'game found in the library: ' + gp)
    check(r['game']['store'] == 'Steam', 'store Steam')
    check(len(r['sessions']) == 2, '2 sessions (got %d)' % len(r['sessions']))
    check(sum(1 for s in r['sessions'] if s['endKind'] != 'clean') == 1, 'one crash, read from the game prefix ReportQueue')
    check(r.get('settings', {}).get('Resolution') == '1280x800', 'settings read from the game prefix (Resolution 1280x800)')
    sy = r['system']
    check(sy.get('platform') == 'proton', 'system.platform proton')
    check('Proton/Wine' in sy.get('os', ''), 'system.os says Proton/Wine: ' + sy.get('os', ''))
    check(sy.get('driver') == 'not readable under Proton', 'driver: ' + sy.get('driver', ''))
    check(not any(x['title'].startswith('Graphics driver is from') for x in r['health']), 'no driver-age rule')
    warns = r.get('warnings', [])
    check(any(w.startswith('Running under Proton/Wine') for w in warns), 'event-log line present')
    check(not any('event log' in w and 'could not be read' in w for w in warns), 'no "could not read the Windows event log" error')
    ids = [q['id'] for q in r['requirements']]
    check('webview2' not in ids and 'vcredist' not in ids, 'no WebView2 / Visual C++ rows: ' + ','.join(ids))
    crash = [s for s in r['sessions'] if s['endKind'] != 'clean'][0]
    check('Proton' in crash.get('verdict', ''), 'crash verdict does not claim the driver did not fault: ' + crash.get('verdict', '')[:120])
    for path, label in ((j, 'JSON'), (h, 'HTML')):
        text = io.open(path, encoding='utf-8').read() if os.path.exists(path) else ''
        check(len(text) > 1000 and not re.search(USER, text, re.I), 'no "%s" anywhere in the %s' % (USER, label))
        check('%USER%' in text, '%USER% in the ' + label)

    # Linux paths on the command line, the way a Linux shell hands them over
    gl = '/' + lib_rel.replace('\\', '/') + '/steamapps/common/Cyberpunk 2077'
    out_unix = '/home/%s/report.html' % USER
    code, out = run(['--html', out_unix, '--game', gl], fx)
    written = os.path.join(fx, 'linuxroot', 'home', USER, 'report.html')
    check(code == 0 and os.path.exists(written), '--game %s --html %s (exit %d)' % (gl, out_unix, code))

    # inside the game's own prefix: its folders are this run's own, and nothing may be redirected
    fx2 = fx + '-inprefix'
    if os.path.exists(fx2):
        shutil.rmtree(fx2)
    shutil.copytree(fx, fx2)
    pfx_local = os.path.join(fx2, 'linuxroot', *lib_rel.split('\\'), 'steamapps', 'compatdata', '1091500', 'pfx', 'drive_c', 'users', 'steamuser', 'AppData', 'Local')
    for sub in ('REDEngine', 'CD Projekt Red'):
        shutil.move(os.path.join(pfx_local, sub), os.path.join(fx2, 'LocalAppData', sub))
    j2 = os.path.join(WORK, name + '-inprefix.json')
    code, out = run(['--json', win(j2)], fx2)
    r2 = load(j2)
    check(r2 is not None and len(r2['sessions']) == 2 and 'this Wine prefix' in out, 'inside the prefix: 2 sessions from its own folders, no redirect')


scenario('proton', r'run\media\tester\SDCARD')
scenario('proton-home', r'home\tester\.local\share\Steam')

# fresh and healthy (make-fixtures.py) scanned the same way: under Wine no rule may fire on them either
for name, sessions in (('fresh', 0), ('healthy', 3)):
    if not os.path.isdir(os.path.join(SRC, name)):
        continue
    print('== %s (as under Wine)' % name)
    fx = os.path.join(WORK, name)
    if os.path.exists(fx):
        shutil.rmtree(fx)
    shutil.copytree(os.path.join(SRC, name), fx)
    j = os.path.join(WORK, name + '.json')
    code, out = run(['--json', win(j), '--game', win(os.path.join(fx, 'game'))], fx, {'CRASHDOCTOR_TEST_LINUXROOT': ''})
    r = load(j)
    check(code == 0 and r is not None and len(r['sessions']) == sessions, '%d sessions (exit %d)' % (sessions, code))
    if r:
        loud = ['[%s] %s' % (x['severity'], x['title']) for x in r['health'] if x['severity'] != 'info']
        check(not loud, 'no rule fires: ' + ('; '.join(loud) or 'none'))
        check(r['system'].get('platform') == 'proton', 'system.platform proton')

print('== --scrub-test')
cases = {
    r'"Z:\\home\\tester\\.local\\share\\Steam"': r'"Z:\\home\\%USER%\\.local\\share\\Steam"',
    r'"/home/tester/.steam/steam"': r'"/home/%USER%/.steam/steam"',
    r'"/var/home/tester/Games"': r'"/var/home/%USER%/Games"',
    r'"Z:\\run\\media\\tester\\SD1\\x"': r'"Z:\\run\\media\\%USER%\\SD1\\x"',
    r'"/media/tester/USB"': r'"/media/%USER%/USB"',
    r'"at Z:\\home\\tester\\x.log"': r'"at Z:\\home\\%USER%\\x.log"',
    r'"/home/Ren\u00E9e/x"': r'"/home/%USER%/x"',
    r'"C:\\Users\\J\u00FCrgen\\AppData"': r'"%USERPROFILE%\\AppData"',
    r'"C:\\users\\steamuser\\AppData"': r'"%USERPROFILE%\\AppData"',
    r'"https://www.nexusmods.com/home/x"': r'"https://www.nexusmods.com/home/x"',
    r'"G:\\Mods\\home\\keep"': r'"G:\\Mods\\home\\keep"',
    r'"archive\\pc\\mod\\media\\keep"': r'"archive\\pc\\mod\\media\\keep"',
}
src = os.path.join(WORK, 'scrub-in.txt'); dst = os.path.join(WORK, 'scrub-out.txt')
io.open(src, 'w', encoding='utf-8', newline='\n').write('\n'.join(cases) + '\n')
fx0 = os.path.join(WORK, 'proton')
code, out = run(['--scrub-test', win(src), win(dst)], fx0, {'CRASHDOCTOR_TEST_LINUXROOT': ''})
got = io.open(dst, encoding='utf-8').read().split('\n') if os.path.exists(dst) else []
for i, (a, want) in enumerate(cases.items()):
    check(i < len(got) and got[i] == want, '%s -> %s' % (a, got[i] if i < len(got) else '(nothing)'))

print('\n%d failure(s)' % len(fails))
sys.exit(1 if fails else 0)
