"""Where the hat and the scarf go in every frame, worked out from the skeleton: writes points.json and info.json next to the frames.
usage: python3 points.py <cat> <folder>"""
import json, math, os, sys
import numpy as np
import anim, cats, model, poses, studio
from shape import V

def main():
    name, out = sys.argv[1:3]; os.makedirs(out, exist_ok=True); s = getattr(cats, name)(); cat = model.build(s, fur=False, tex=64); rig = anim.rig_of(cat); P = {}
    for a, d in {**poses.ANIMS, **poses.CLIMBS}.items():
        L = []
        for i in range(d['frames']):
            M = rig.solve(poses.pose(s, a, i)); at = lambda b, x: np.array(studio.project(rig.point(M, b, x)))
            top = at('head', s.head_at + V(s.hat[0], 0, s.hat[1])); l, r = (at('head', s.head_at + V(s.ear_c[0], y * s.ear_c[1], s.ear_c[2] + .5)) for y in (1, -1))       # the far ear is on the right of the picture
            # seen from behind, the ears change sides and are level
            back = l[0] < r[0]; l, r = (r, l) if back else (l, r); ang = math.degrees(math.atan2(l[1] - r[1], l[0] - r[0])) + (s.ear_slant if back else 0); up = at('head', s.head_at + V(0, 0, 1)) - at('head', s.head_at); tilt = math.degrees(math.atan2(up[0], -up[1])); n = at('neck', s.ring[0] * .72 + s.ring.mean(0) * .28)
            L.append(dict(head=[round(float(top[0]), 1), round(float(top[1]), 1), round(tilt * .7 + (ang - s.ear_slant) * .3, 1)], neck=[round(float(n[0]), 1), round(float(n[1]), 1)]))
        P[a] = L
    json.dump(P, open(f'{out}/points.json', 'w')); json.dump(dict(id=s.id, name=s.name, name_th=s.name_th, stride=dict(walk=round(2 * s.walk['reach'] / poses.DUTY * studio.UNIT, 1), run=round(s.run['stride'] * studio.UNIT, 1), **{a: round(2 * s.climb['reach'] / poses.DUTY * studio.UNIT, 1) for a in ('climb', 'climbback')})), open(f'{out}/info.json', 'w'), ensure_ascii=False)

if __name__ == '__main__': main()
