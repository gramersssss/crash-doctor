"""Writes knowledge/quests/quests.json: the game's quest paths and their English names, for "all 5 crashes happened
at the same quest step: Send in the Clowns - Meet Ozob" (src/Engine/Clues.cs).

    python tools/make-quest-names.py <job tracker's data\\jobs-2.5.json>

The names come from the Job Tracker's table, which was generated from the game's own journal (2.5, base game and
Phantom Liberty). Only the path and the name are kept. KEYWORDS adds words a mod about that quest would carry that
are in neither the path nor the name (Ozob's gang are clowns); keep it short and checkable.
"""
import io, json, os, sys

KEYWORDS = {
    'quests/minor_quest/mq035_ozob': ['clown', 'bozo'],
}

src = sys.argv[1]
jobs = json.load(io.open(src, encoding='utf-8'))
rows = []
for j in jobs['jobs']:
    path, name = j.get('id'), j.get('name')
    if not path or not name:
        continue
    row = {'path': path, 'name': name}
    if path in KEYWORDS:
        row['keywords'] = KEYWORDS[path]
    rows.append(row)
rows.sort(key=lambda r: r['path'])
out = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), 'knowledge', 'quests', 'quests.json')
os.makedirs(os.path.dirname(out), exist_ok=True)
doc = {
    'about': 'Quest paths (as the save writes them in trackedQuestEntry) and their English names, game %s, from the '
             "game's journal. Used only to say a quest step in words; an unknown path is shown tidied." % jobs.get('gameVersion', '?'),
    'quests': rows,
}
io.open(out, 'w', encoding='utf-8', newline='\n').write(json.dumps(doc, ensure_ascii=False, indent=1) + '\n')
print('%d quests -> %s' % (len(rows), out))
