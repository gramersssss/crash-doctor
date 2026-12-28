"""Builds installs around patch 2.51 (8 Dec 2026, build 3.0.88.65183) for the release table (KnownReleases.cs, 0.8.4).

    python tools/make-update251-fixture.py <outdir>
    python tools/test-update251.py <CrashDoctor.exe> <outdir> <scratch folder>      checks all of them

Each one is a small install with three sessions on the old game, the exe rewritten a day ago, and one normal session
since; every framework's log says it ran. Only the versions differ, so whatever is flagged comes from the table:

- updated251-old       2.51 with ArchiveXL 1.28.13 and CET 1.38.1 left at their 2.5 releases, the rest current:
                       those two are behind (1.29.0, 1.39.0), nothing else is
- updated251-current   2.51 with everything current (28 Dec 2026): nothing flagged, no "checked up to" sentence
- updated251-first     2.51 with the first releases for it (CET 1.39.0, TweakXL 1.13.0 ...): nothing flagged, and
                       TweakXL's line in Requirements quotes the 1.13.1 changelog while staying "ok"
- game25-current       2.5 with the last 2.5 frameworks: a 2.51 minimum must not reach back
- game231-current      2.31 with the 2.31 frameworks: no minimum may reach back
- game252-old          a made-up 2.52 with 2.5-era frameworks: the 2.51 minimums carry forward, and the advice names 2.51
- game252-current      the same with the newest releases: nothing flagged, although the table has no line for 2.52
- gamebuild-unknown    the exe says only a four-number build no table knows (a copy of a Windows exe stands in), with
                       2.31-era frameworks: no game version, so nothing may be flagged (read as "3.0" or "10.0" it would be)
"""
import datetime, io, os, shutil, sys

ROOT = sys.argv[1]
NOW = datetime.datetime.now().replace(microsecond=0)
CUR = dict(red='1.32.3', cet='1.40.0', ArchiveXL='1.29.5', TweakXL='1.13.2', Codeware='1.23.1', RedFileSystem='0.17.0')
FIRST = dict(red='1.32.0', cet='1.39.0', ArchiveXL='1.29.0', TweakXL='1.13.0', Codeware='1.22.0', RedFileSystem='0.17.0')
E25 = dict(red='1.31.1', cet='1.38.1', ArchiveXL='1.28.13', TweakXL='1.12.2', Codeware='1.21.6', RedFileSystem='0.16.1')
E231 = dict(red='1.30.0', cet='1.37.1', ArchiveXL='1.27.5', TweakXL='1.11.5', Codeware='1.20.6', RedFileSystem='0.15.1')
G = {'2.31': ('2.31', '3.0.80.51928'), '2.5': ('2.50', '3.0.88.46235'), '2.51': ('2.51', '3.0.88.65183'),
     '2.52': ('2.52', '3.0.90.10000'), '2.3': ('2.30', '3.0.80.33925')}
PLUGINS = ('ArchiveXL', 'TweakXL', 'Codeware', 'RedFileSystem')


def W(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    io.open(path, 'w', encoding='utf-8').write(text)


def build(name, before, after, fw, exe_from=None):
    fx = os.path.join(ROOT, name)
    if os.path.isdir(fx):
        shutil.rmtree(fx)
    game = os.path.join(fx, 'game')
    plug = os.path.join(game, 'bin', 'x64', 'plugins')
    exe = os.path.join(game, 'bin', 'x64', 'Cyberpunk2077.exe')
    W(exe, 'not a real executable\n')
    if exe_from:
        shutil.copyfile(exe_from, exe)
    files = [os.path.join(game, 'red4ext', 'RED4ext.dll'), os.path.join(plug, 'cyber_engine_tweaks.asi')] + \
            [os.path.join(game, 'red4ext', 'plugins', p, p + '.dll') for p in PLUGINS]
    for f in files:
        W(f, 'dll')
    os.makedirs(os.path.join(fx, 'AppData', 'CrashDoctor'))
    os.makedirs(os.path.join(fx, 'LocalAppData', 'REDEngine', 'ReportQueue'))
    cet = []

    def session(start, minutes, gamev, v):
        product, build_ = G[gamev]
        end = start + datetime.timedelta(minutes=minutes)
        line = lambda t, s: '[%s.100] [info    ] [ 40968] [RED4ext] %s' % (t.strftime('%Y-%m-%d %H:%M:%S'), s)
        at = lambda s: start + datetime.timedelta(seconds=s)
        L = [line(start, 'RED4ext (v%s) is initializing...' % v['red'])]
        L += [] if exe_from else [line(start, 'Product version: ' + product)]
        L += [line(start, 'File version: ' + build_), line(at(2), 'Loading plugins...')]
        L += [line(at(3), '%s (version: %s, author(s): someone) has been loaded' % (p, v[p])) for p in PLUGINS]
        L += [line(at(9), 'RED4ext has been started'), line(end, 'RED4ext has been shut down')]
        p = os.path.join(game, 'red4ext', 'logs', 'red4ext-%s.log' % start.strftime('%Y-%m-%d-%H-%M-%S'))
        W(p, '\n'.join(L) + '\n')
        os.utime(p, (end.timestamp(), end.timestamp()))
        cet.extend('[%s UTC-07:00] [info] [Options] [9548] %s' % (start.strftime('%Y-%m-%d %H:%M:%S'), s) for s in
                   ('Cyber Engine Tweaks is starting...', 'CET version v%s [HEAD]' % v['cet'], 'Game version ' + build_))

    for days in (5, 4, 3):
        session(NOW - datetime.timedelta(days=days, hours=3), 70, before, fw)
    session(NOW - datetime.timedelta(hours=5), 90, after, fw)
    W(os.path.join(plug, 'cyber_engine_tweaks', 'cyber_engine_tweaks.log'), '\n'.join(cet) + '\n')
    upd = (NOW - datetime.timedelta(days=1)).timestamp()
    os.utime(exe, (upd, upd))
    old = (NOW - datetime.timedelta(days=10)).timestamp()
    for f in files:
        os.utime(f, (old, old))
    print('built %-20s -> %s' % (name, fx))


build('updated251-old', '2.5', '2.51', dict(CUR, ArchiveXL='1.28.13', cet='1.38.1'))
build('updated251-current', '2.5', '2.51', CUR)
build('updated251-first', '2.5', '2.51', FIRST)
build('game25-current', '2.31', '2.5', E25)
build('game231-current', '2.3', '2.31', E231)
build('game252-old', '2.51', '2.52', E25)
build('game252-current', '2.51', '2.52', CUR)
if os.name == 'nt':
    build('gamebuild-unknown', '2.3', '2.3', E231, exe_from=os.path.join(os.environ['WINDIR'], 'System32', 'where.exe'))
