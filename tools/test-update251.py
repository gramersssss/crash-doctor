"""Checks what the release table says about each install make-update251-fixture.py built.

    python tools/test-update251.py <CrashDoctor.exe> <fixtures folder> <scratch folder>

Every scenario is copied to the scratch folder and scanned twice with CRASHDOCTOR_TEST_ROOT on the copy: the second scan
must say the same. Exit code 1 on any failure.
"""
import json, os, shutil, subprocess, sys

EXE, SRC, WORK = (os.path.abspath(a) for a in sys.argv[1:4])
CHECKED = 'checked up to'
QUOTE = 'Fixed TweakDBID string registration'
ALL = {'red4ext', 'cet', 'archivexl', 'tweakxl', 'codeware'}
# name: (outdated in Requirements, texts the update item must have, texts it must not have, severity)
WANT = {
    'updated251-old': ({'archivexl', 'cet'}, ['ArchiveXL 1.28.13 is older than 1.29.0, the first ArchiveXL release for game 2.51 (14 Dec 2026)',
                       'Cyber Engine Tweaks 1.38.1 is older than 1.39.0', 'already have a release for 2.51', CHECKED, '28 Dec 2026'], ['RED4ext 1.32.3 is older'], 'high'),
    'updated251-current': (set(), ['2.51'], [CHECKED, 'is older than'], 'info'),
    'updated251-first': (set(), ['2.51'], [CHECKED, 'is older than', QUOTE], 'info'),
    'game25-current': (set(), ['2.5'], [CHECKED, 'is older than', '2.51'], 'info'),
    'game231-current': (set(), ['2.31'], [CHECKED, 'is older than'], 'info'),
    'game252-old': (ALL, ['RED4ext 1.31.1 is older than 1.32.0, the first RED4ext release for game 2.51', 'RedFileSystem 0.16.1 is older than 0.17.0',
                    'already have a release for 2.51', CHECKED], ['release for 2.52', 'release for game 2.52'], 'high'),
    'game252-current': (set(), ['2.52'], [CHECKED, 'is older than'], 'info'),
    'gamebuild-unknown': (set(), [], [CHECKED, 'is older than'], None),
}
fails = 0


def check(ok, what, extra=''):
    global fails
    fails += not ok
    print('  %s %s%s' % ('ok  ' if ok else 'FAIL', what, '' if ok else '   ' + str(extra)[:600]))


for name, (outdated, must, mustnot, severity) in WANT.items():
    if not os.path.isdir(os.path.join(SRC, name)):
        check(False, name + ' was not built'); continue
    fx = os.path.join(WORK, name)
    shutil.rmtree(fx, ignore_errors=True)
    shutil.copytree(os.path.join(SRC, name), fx)
    print(name)
    for n in (1, 2):
        out = os.path.join(fx, 'out%d.json' % n)
        p = subprocess.run([EXE, '--json', out, '--game', os.path.join(fx, 'game')], env=dict(os.environ, CRASHDOCTOR_TEST_ROOT=fx), capture_output=True, timeout=600)
        r = json.load(open(out, encoding='utf-8'))
        got = {q['id'] for q in r['requirements'] if q['status'] == 'outdated'}
        items = [h for h in r['health'] if h['title'].startswith('Your game ')]
        text = ' '.join(h['title'] + ' ' + h.get('detail', '') for h in items)
        check(p.returncode == 0 and got == outdated, 'scan %d: outdated = %s' % (n, sorted(outdated)), sorted(got))
        check(all(m in text for m in must), 'scan %d: the update item says what it should' % n, [m for m in must if m not in text] + [text])
        check(not any(m in text for m in mustnot), 'scan %d: and nothing it should not' % n, [m for m in mustnot if m in text] + [text])
        if severity:
            check([h['severity'] for h in items] == [severity], 'scan %d: one update item, %s' % (n, severity), [h['severity'] for h in items])
        tx = next(q for q in r['requirements'] if q['id'] == 'tweakxl')
        check((QUOTE in tx['detail']) == (name == 'updated251-first'), 'scan %d: TweakXL %s %s the 1.13.1 changelog' % (n, tx.get('version'), 'quotes' if name == 'updated251-first' else 'does not mention'), tx)
        check(QUOTE not in json.dumps([r['health'], r['sessions']]), 'scan %d: the changelog is not in Health or a verdict' % n)
print('%d failure(s)' % fails)
sys.exit(1 if fails else 0)
