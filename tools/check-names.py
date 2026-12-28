"""Fails when a shipped file holds a private word, such as this PC's login name.

    python tools/check-names.py <word list> <built folder or zip> [...]

build.ps1 runs it on the finished folder and the zip. The words themselves do not belong in a public repository, so they
come from private-words.txt at the repo root (git-ignored, one word per line); the login name of whoever builds is always
added.

Every byte of every file is searched, the exe included (a single-file build keeps its assemblies, their strings and
resources uncompressed inside it; the check stops if that ever changes), and the file names. The debug information
embedded in our own assembly holds the source paths of the PC that built it and is compressed: it is unpacked first. Whole words only, as
Word, word or WORD, in UTF-8 and UTF-16: letters or digits on either side mean another word ("Hungary").
Exit code 1 on any match, 2 when it cannot check.
"""
import io, os, re, struct, sys, zipfile, zlib


def patterns(word):
    forms = {word, word.lower(), word.upper(), word.capitalize()}
    L = rb'[A-Za-z0-9]'
    u8 = b'|'.join(re.escape(f.encode('utf-8')) for f in forms)
    u16 = b'|'.join(re.escape(f.encode('utf-16-le')) for f in forms)
    return [('UTF-8', re.compile(rb'(?<!' + L + rb')(?:' + u8 + rb')(?!' + L + rb')'), 1),
            ('UTF-16', re.compile(rb'(?<!' + L + rb'\x00)(?:' + u16 + rb')(?!' + L + rb'\x00)', re.S), 2)]


def pdbs(data):
    """The portable pdbs embedded in the assemblies of a file: "MPDB", unpacked size, deflate data."""
    out, i = [], data.find(b'MPDB')
    while i >= 0:
        try:
            raw = zlib.decompressobj(-15).decompress(data[i + 8:])
            if len(raw) == struct.unpack('<I', data[i + 4:i + 8])[0] and raw[:4] == b'BSJB':
                out.append(raw)
        except zlib.error:
            pass
        i = data.find(b'MPDB', i + 4)
    return out


def files(target):
    if os.path.isdir(target):
        for d, _, names in os.walk(target):
            for n in names:
                p = os.path.join(d, n)
                yield os.path.relpath(p, target), open(p, 'rb').read()
    else:
        with zipfile.ZipFile(target) as z:
            for n in z.namelist():
                yield n, z.read(n)


def main():
    if len(sys.argv) < 3 or not os.path.isfile(sys.argv[1]):
        print('check-names: no word list (%s). Create it, one private word per line; it is git-ignored.' % (sys.argv[1] if len(sys.argv) > 1 else '?'))
        return 2
    words = {w.strip() for w in io.open(sys.argv[1], encoding='utf-8-sig') if w.strip() and not w.startswith('#')}
    if not words:
        print('check-names: the word list is empty'); return 2
    if os.environ.get('USERNAME'):
        words.add(os.environ['USERNAME'])
    pats = [p for w in sorted(words) for p in patterns(w)]
    found = count = unpacked = 0
    for target in sys.argv[2:]:
        n = 0
        for name, data in files(target):
            n += 1
            if name.lower().endswith('crashdoctor.exe') and b'System.Private.CoreLib' not in data:
                print('check-names: %s looks compressed, its contents cannot be read' % name); return 2
            debug = pdbs(data) if name.lower().endswith(('.exe', '.dll')) else []
            if name.lower().endswith('crashdoctor.exe') and not debug:
                print('check-names: no embedded debug information found in %s, so its source paths were not checked' % name); return 2
            unpacked += len(debug)
            for what, blob in [('name', name.encode('utf-8')), ('contents', data)] + [('debug information', d) for d in debug]:
                for enc, rx, step in pats:
                    for m in rx.finditer(blob):
                        found += 1
                        around = blob[max(0, m.start() - 40 * step):m.end() + 40 * step]
                        around = around.decode('utf-16-le' if step == 2 else 'utf-8', 'replace')
                        print('PRIVATE WORD in %s, %s of %s at %d (%s): %s' % (target, what, name, m.start(), enc, ascii(around)))
        if not n:
            print('check-names: nothing in %s' % target); return 2
        count += n
    print('check-names: %d file(s) and %d embedded pdb(s), %d private word(s)' % (count, unpacked, found))
    return 1 if found else 0


if __name__ == '__main__':
    sys.exit(main())
