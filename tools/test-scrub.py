"""Checks that a Windows account name never leaves in anything Crash Doctor writes for sharing (0.8.4).

    python tools/test-scrub.py <CrashDoctor.exe> <fixtures folder> <scratch folder>

<fixtures folder> needs `healthy` (make-fixtures.py). For every made-up account name below, a copy of it gets a redscript
log whose errors quote files under that OTHER account's profile (C:\\Users\\<name>\\..., with / and with doubled \\, and a
lower-case users), which Health then quotes. Names: accented letters as one character and as letter + combining accent,
an accent first, spaces, an apostrophe, other alphabets, an emoji.
  1. --json, --html and --html in German (which carries a second, English copy): no part of the name in any form, plain,
     \\uXXXX-escaped, composed or decomposed, and the quoted line did reach the output
  2. "Copy summary" and "Copy for an AI": the page's own functions, run in headless Edge on a report whose verdicts,
     evidence, suspects, changes, health, settings and game folder all quote such paths
Every exe launch has CRASHDOCTOR_TEST_ROOT on the copy; Edge gets a profile folder in the scratch folder.
Exit code 1 on any failure.
"""
import base64, io, json, os, re, shutil, subprocess, sys, unicodedata

EXE, SRC, WORK = (os.path.abspath(a) for a in sys.argv[1:4])
EDGE = next((p for p in (os.path.join(os.environ.get(v, ''), 'Microsoft', 'Edge', 'Application', 'msedge.exe')
                         for v in ('ProgramFiles(x86)', 'ProgramFiles')) if os.path.isfile(p)), None)
nfc, nfd = (lambda s: unicodedata.normalize('NFC', s)), (lambda s: unicodedata.normalize('NFD', s))
# name -> pieces that exist nowhere else in the page or the report
NAMES = {
    'plain': ('Qwibble', ['Qwibble']),
    'accent-composed': (nfc('J\u00fcrgzen'), ['rgzen']),
    'accent-decomposed': (nfd('J\u00fcrgzen'), ['rgzen']),
    'accent-first': (nfc('\u00c9loqise'), ['loqise']),
    'accent-first-decomposed': (nfd('\u00c9loqise'), ['loqise']),
    'space-and-accents': (nfc('Zo\u00eb M\u00fclzqer'), ['Zo\u00eb', 'lzqer']),
    'apostrophe': ("O'Qwarr\u00e1", ["O'Qw", 'Qwarr']),
    'cyrillic': ('\u0424\u044b\u0432\u0430\u0449', ['\u0424\u044b', '\u0432\u0430\u0449']),
    'japanese': ('\u8b5c\u8b6b\u592a\u6717', ['\u8b5c\u8b6b', '\u592a\u6717']),
    'emoji': ('Vx\U0001f98aqzap', ['qzap', '\U0001f98a']),
}
fails = 0


def check(ok, what, extra=''):
    global fails
    fails += not ok
    print('  %s %s%s' % ('ok  ' if ok else 'FAIL', what, '' if ok else '   ' + ascii(str(extra))[:300]))


def leaks(text, pieces):
    """The pieces found in the text as it is and with its \\uXXXX escapes decoded, both normal forms."""
    plain = re.sub(r'(?:\\u[0-9A-Fa-f]{4})+', lambda m: json.loads('"%s"' % m.group(0)), text)
    forms = [f(t) for t in (text, plain) for f in (nfc, nfd)]
    return [p for p in pieces if any(f(p) in t for t in forms for f in (nfc, nfd))]


def paths(name):
    b = '\\'
    return [b.join(['C:', 'Users', name, 'Games', 'scrubmark%d.reds']) % 1, '/'.join(['D:', 'Users', name, 'Games', 'scrubmark2.reds']),
            (b * 2).join(['C:', 'Users', name, 'Games', 'scrubmark3.reds']), b.join(['c:', 'users', name, 'Games', 'scrubmark4.reds'])]


page = None
for case, (name, pieces) in NAMES.items():
    print(case)
    fx = os.path.join(WORK, case)
    shutil.rmtree(fx, ignore_errors=True)
    shutil.copytree(os.path.join(SRC, 'healthy'), fx)
    log = os.path.join(fx, 'game', 'r6', 'logs', 'redscript_rCURRENT.log')
    os.makedirs(os.path.dirname(log), exist_ok=True)
    io.open(log, 'w', encoding='utf-8').write(''.join('[ERROR - Mon, 28 Dec 2026 12:00:0%d -0700] At %s:3:1:\ncannot open "%s"\n' % (i, p, p) for i, p in enumerate(paths(name))))
    out = {k: os.path.join(fx, k) for k in ('out.json', 'out.html', 'de.html')}
    base = [EXE, '--game', os.path.join(fx, 'game')]
    env = dict(os.environ, CRASHDOCTOR_TEST_ROOT=fx)
    for args in (['--json', out['out.json'], '--html', out['out.html']], ['--html', out['de.html'], '--lang', 'de']):
        p = subprocess.run(base + args, env=env, capture_output=True, timeout=600)
        if p.returncode:
            check(False, 'scan', p.stderr)
    for k, f in out.items():
        text = io.open(f, encoding='utf-8').read()
        marks = {m for m in re.findall(r'scrubmark(\d)', text)}
        check(marks == set('1234') and '%USERPROFILE%' in text, '%s quotes all four paths' % k, marks)
        got = leaks(text, pieces)
        check(not got, '%s has no part of the name' % k, [text[max(0, text.find(g) - 60):text.find(g) + 30] for g in got] + got)
    json.load(io.open(out['out.json'], encoding='utf-8'))   # still valid JSON
    page = page or out['out.html']

print('copied summary and AI prompt')
if not EDGE:
    check(False, 'Microsoft Edge not found: the copied texts were not checked')
else:
    data = {case: paths(name) for case, (name, _) in NAMES.items()}
    js = '''<script>window.addEventListener('load',function(){ var D=%s, out={};
      Object.keys(D).forEach(function(k){ var r=JSON.parse(JSON.stringify(REPORT)), q=D[k].map(function(p){return 'At '+p+' and "'+p+'"';}).join('\\n');
        var s=JSON.parse(JSON.stringify(r.sessions[0])); s.verdict='verdict '+q; s.endKind='script'; s.changesNote='note '+q; s.changes=[{at:s.start,text:q}];
        s.evidence=[{tMinus:1,source:'x',text:q,hit:true}]; s.suspects=[{mod:'m '+q,why:q,level:'high'}]; r.latest=s; r.sessions=[s];
        r.health=[{severity:'high',title:q,detail:q,mod:'m'}]; r.settings={a:q}; r.game.path=D[k][0]; r.privacy=q;
        out[k]=[summaryText(r),buildAiPrompt(r)]; });
      var e=document.createElement('pre'); e.id='scrubout'; e.textContent=btoa(unescape(encodeURIComponent(JSON.stringify(out)))); document.body.appendChild(e); });</script></body>'''
    html = io.open(page, encoding='utf-8').read()
    i = html.rindex('</body>')
    test = os.path.join(WORK, 'copy.html')
    io.open(test, 'w', encoding='utf-8').write(html[:i] + js % json.dumps(data) + html[i + 7:])
    p = subprocess.run([EDGE, '--headless=new', '--disable-gpu', '--no-first-run', '--user-data-dir=' + os.path.join(WORK, 'edge'),
                        '--virtual-time-budget=8000', '--dump-dom', 'file:///' + test.replace('\\', '/')], capture_output=True, timeout=180)
    m = re.search(rb'<pre id="scrubout">([A-Za-z0-9+/=]+)</pre>', p.stdout)
    if not m:
        check(False, 'the page did not run', p.stderr[-300:])
    else:
        for case, texts in json.loads(base64.b64decode(m.group(1))).items():
            for what, text in zip(('Copy summary', 'Copy for an AI'), texts):
                check(set(re.findall(r'scrubmark(\d)', text)) == set('1234'), '%s, %s: quotes the paths' % (case, what), text)
                got = leaks(text, NAMES[case][1])
                check(not got, '%s, %s: no part of the name' % (case, what), [text[max(0, text.find(g) - 60):text.find(g) + 30] for g in got] + got)
print('%d failure(s)' % fails)
sys.exit(1 if fails else 0)
