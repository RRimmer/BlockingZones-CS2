"""Run with python -B tools/test_arenas.py [Source2Viewer-CLI.exe game/csgo_addons/NAME]."""
from collections import Counter, deque
from itertools import combinations
from pathlib import Path
import json
import re
import subprocess
import sys

from gen_arena import ARENAS, SOURCE, MODELS, court, catalog_source


def verify_model(viewer, a, boxes):
    model = Path(sys.argv[2]) / MODELS / f"bz_{a.slug}.vmdl_c"
    data = subprocess.check_output([viewer, "-i", str(model), "-b", "PHYS"]).decode("utf8", "replace")
    matches = re.findall(r"m_nCollisionAttributeIndex = (\d+).*?m_vMinBounds = \[ (.*?) \].*?"
                         r"m_vMaxBounds = \[ (.*?) \]", data, re.S)
    actual = Counter((int(i), *map(float, lo.split(", ")), *map(float, hi.split(", ")))
                     for i, lo, hi in matches)
    expected = Counter((i, x-w/2, y-d/2, z, x+w/2, y+d/2, z+h)
                       for i in [0, 1] for x, y, z, w, d, h, _ in boxes)
    assert "playerclip" in data and expected == actual, (a.slug, expected - actual, actual - expected)
    return len(matches)


def verify_layout(a):
    solids, _ = court(a)
    blocks = [box for name, box in solids.items() if not name.endswith(("_end", "_rail", "deck"))]
    assert len(blocks) == 2*len(a.blocks)
    # Geometric symmetry, independent of the two accent colours.
    assert Counter(b[:6] for b in blocks) == Counter((-x, -y, z, w, d, h) for x,y,z,w,d,h,_ in blocks)
    end, rail = a.width//2 - 24, a.depth//2 - 24
    for x, y, z, w, d, h, _ in blocks:
        assert abs(x)+w/2 <= end and abs(y)+d/2 <= rail and min(w,d) > 32
        assert all(abs(x-pad) >= w/2+76 or abs(y) >= d/2+76 for pad in (-a.pad, a.pad))
    # No overlapping obstacles or solid walls in the four wall probe start positions.
    for p, q in combinations(blocks, 2):
        assert any(abs(p[i]-q[i])*2 >= p[i+3]+q[i+3] for i in (0,1)), (a.slug, p, q)
    probes = [(0, 0), (end-72, 0), (0, rail-72)]
    assert all(abs(x-u)>w/2+16 or abs(y-v)>d/2+16 for x,y,z,w,d,h,_ in blocks for u,v in probes)
    # Block the sightline across both 24-unit crosses, from floor to above standing height.
    assert any(abs(x)<a.pad-12 and abs(y)+12<=d/2 and z==0 and h>=88 for x,y,z,w,d,h,_ in blocks)
    # Flood fill with 16 units of player clearance plus a margin, ignoring climbable surfaces.
    free = {(x,y) for x in range(-end+24, end-23, 8) for y in range(-rail+24, rail-23, 8)}
    for x, y, _, w, d, *_ in blocks:
        free.difference_update((u,v) for u in range(x-w//2-24, x+w//2+25)
                               if u%8 == 0 for v in range(y-d//2-24, y+d//2+25) if v%8 == 0)
    assert (0,0) in free
    distance = {(0,0): 0}
    queue = deque(distance)
    while queue:
        x, y = queue.popleft()
        for p in ((x+8,y),(x-8,y),(x,y+8),(x,y-8)):
            if p in free and p not in distance:
                queue.append(p)
                distance[p] = distance[x,y]+8
    pad = round(a.pad/8)*8
    assert distance[-pad,0] == distance[pad,0]
    assert len(free)==len(distance), (a.slug, len(free)-len(distance), "unreachable floor cells")
    return list(solids.values()), distance[pad,0]


if __name__ == "__main__":
    if len(sys.argv) not in (1, 3):
        sys.exit(__doc__)
    assert [a.key for a in ARENAS] == list(range(1, 7))
    assert len({a.slug for a in ARENAS}) == len(ARENAS)
    assert (SOURCE / "BlockingZones/ArenaCatalog.cs").read_text(encoding="utf-8") == catalog_source()
    for path in (SOURCE / "BlockingZones/lang").glob("*.json"):
        lang = json.loads(path.read_text(encoding="utf-8-sig"))
        assert all(lang[f"hud.maps.{a.slug}"] for a in ARENAS)
    for arena in ARENAS:
        boxes, distance = verify_layout(arena)
        report = f"{arena.slug}: floor connected, equal routes to center (~{distance}), spawns screened"
        if len(sys.argv)>1:
            report += f", {verify_model(sys.argv[1], arena, boxes)} compiled hulls OK"
        print(report)
