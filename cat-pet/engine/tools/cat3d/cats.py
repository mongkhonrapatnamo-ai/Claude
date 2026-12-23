"""The three designs. Same skeleton and builder, very different cats."""
from shape import Spec, V
import coat

def bualoy():
    """Bualoy: a round, short-legged blue tabby with big cheeks and copper eyes."""
    s = Spec(id='bualoy-3d', name='Bualoy (3D, furry)', name_th='บัวลอย (3D ขนนุ่ม)', style='fur', dish=.18, lid_w=.84)
    s.hip_c, s.hip_r = V(-.78, 0, 1.50), V(.92, .98, .90)
    s.mid_c, s.mid_r = V(-.05, 0, 1.45), V(1.25, .98, .86)
    s.chest_c, s.chest_r = V(.62, 0, 1.54), V(.86, .88, .88)
    s.neck0, s.neck1, s.neck_r = V(.70, 0, 1.75), V(1.18, 0, 2.55), (.80, .72)
    s.shoulder, s.elbow, s.wrist, s.fpaw = V(.74, .46, 1.25), V(.70, .52, .78), V(.80, .52, .34), V(.92, .52, .20)
    s.fr, s.fpaw_r = (.36, .31, .27), V(.37, .30, .21)
    s.thigh_c, s.thigh_r = V(-.80, .54, 1.02), V(.58, .45, .64)
    s.hipj, s.knee, s.hock, s.hpaw = V(-.78, .50, 1.35), V(-.56, .62, .80), V(-.93, .60, .40), V(-.70, .60, .19)
    s.hr, s.hpaw_r = (.36, .25), V(.42, .30, .20)
    s.leg_k = .20
    s.tail = [V(-1.45, 0, 1.75) + V(-.30, 0, .21) * i for i in range(8)]
    s.tail_r = [.34, .31, .30, .30, .31, .32, .31, .27]
    s.hips, s.spine, s.chest = V(-.85, 0, 1.65), V(-.1, 0, 1.65), V(.55, 0, 1.70)
    s.head_at = V(1.46, 0, 3.06); s.head_pivot = V(1.12, 0, 2.45)
    s.head_r = V(1.12, 1.36, 1.12)
    s.cheek_c, s.cheek_r = V(.22, .60, -.40), V(.80, .80, .72)
    s.bridge_c, s.bridge_r = V(.72, 0, -.12), V(.42, .42, .42)
    s.pad_c, s.pad_r = V(1.02, .19, -.40), V(.26, .27, .22)
    s.chin_c, s.chin_r = V(.88, 0, -.62), V(.26, .25, .18)
    s.eye_c, s.eye_r = V(.98, .60, -.05), V(.16, .395, .425)
    s.ear_c, s.ear_up, s.ear_open = V(-.04, .78, .66), V(-.10, .44, 1), V(1, .36, 0)
    s.ear_h, s.ear_w, s.ear_t, s.ear_tip = .92, .66, .22, .17
    s.fur = dict(body=.13, chest=.20, belly=.10, leg=.07, paw=.045, tail=.21, head=.085, cheek=.17, face=.045, ear=.045, tuft=.16)
    s.lifted = .20; s.whisker = .85; s.hat, s.ear_slant = (.12, 1.10), -6.
    s.coat = dict(base='#aebbd0', second='#5f6b84', white='#fffaf0', earin='#ffe3dd', nose='#e4848a', eye='#f2a32e', eye2='#ffd45e', collar='#e2503f')
    s.pattern = coat.pattern_tabby
    s.pupil, s.eye_tilt, s.nose_z, s.nose_size, s.mouth_w = (.50, .54), -.06, -.27, 1., .27
    s.collar_at, s.collar_out = .44, .115
    s.body_box, s.head_box = ((-4.4, -1.6, -.12), (2.2, 1.6, 3.9)), ((-1.6, -1.9, -1.5), (1.7, 1.9, 2.3))
    s.weight_size, s.weight_sharp, s.weight_smooth = {}, 3.2, 6
    s.hairs, s.children, s.hair_r, s.comb, s.clump = (5200, 1500, 5200), 34, (.0125, .003), 1., .25
    s.tail_up = (18, 40, 66, 84, 96)
    s.climb = dict(off=1.32, mid=.70, tall=1., head=(.10, 0, -.10), headb=(-.02, 0, .02), fz=1.72, fzb=2.36, fyb=1.46, hz=-.42, reach=.36)       # climbing: distance of the hips from the wall, half the body, paw heights
    s.walk = dict(reach=.50, lift=.27, shift=.03, narrow=.10); s.run = dict(front=(.55, -.47, .36), hind=(.54, -.48, .38), stride=3.4)          # stride = travel on the floor / share of the loop on the floor
    s.low = dict(x=-.05, hips=1.36, tip=-9, neck=-22, head=(.16, 0, -.38), fx=.26, hx=.10)
    s.hang = dict(x=.10, z=1.18, head=(.12, 0, -.06), fx=1.08, fz=1.83, hx=.50, hz=.05)
    s.groom = dict(hx=.06, hz=-.16, nod=-20, paw=(1.62, -.30, 1.72)); s.bow = dict(x=-.10, up=.06, tip=27, head=(.02, 0, .08), fx=.66)
    s.knead = dict(x=0, hips=1.36, tip=2, hx=.05, hz=-.05); s.jump = dict(); s.bat = dict(path=((1.25, -.50, .55), (1.75, -.62, 1.75), (2.35, -.50, 1.05), (1.20, -.52, .25)))
    s.eat = dict(back=.62, tip=13, neck=-50, head=(.14, 0, -.66), nod=-30)
    s.sit = dict(hips=30, spine=33, chest=27, neck=8, x=-.12, z=.98, head=(.10, 0, .02), fx=.70, fw=.86, hx=.02, hw=.80, hyaw=16, tail_el=(-36, -8, 0, 3, 8), tail_az=(-34, -92, -138, -160, -172))
    s.loaf = dict(hips=0, spine=0, chest=3, neck=0, x=0, z=1.07, head=(.02, 0, -.04), nod=0, fat=1.04, fx=.95, fy=.34, fsize=.5, hx=-.55, hy=.45, hsize=.5, tail_el=(-42, -14, 0, 2, 6), tail_az=(-34, -92, -138, -162, -178))
    s.curl = dict(chest=-4, neck=-52, head=(.18, 0, -.62), nod=-6, tilt=8, fx=1.75, fy=.42, tail_el=(-42, -14, 0, 2, 4), tail_az=(-34, -92, -138, -164, -188))
    return s

def saimai():
    """Saimai (cotton candy): a long-haired cream cat with a big ruff, a plume of a tail and sky-blue eyes."""
    s = bualoy(); s.id, s.name, s.name_th = 'saimai-3d', 'Saimai (3D, furry)', 'สายไหม (3D ขนฟู)'
    s.hip_c, s.hip_r = V(-.72, 0, 1.52), V(.80, .80, .78)
    s.mid_c, s.mid_r = V(-.05, 0, 1.50), V(1.15, .76, .72)
    s.chest_c, s.chest_r = V(.58, 0, 1.58), V(.76, .76, .80)
    s.neck0, s.neck1, s.neck_r = V(.66, 0, 1.80), V(1.10, 0, 2.55), (.68, .64)
    s.shoulder, s.elbow, s.wrist, s.fpaw = V(.70, .42, 1.30), V(.66, .46, .82), V(.76, .46, .36), V(.87, .46, .20)
    s.fr, s.fpaw_r = (.32, .27, .24), V(.35, .29, .21)
    s.thigh_c, s.thigh_r = V(-.72, .46, 1.06), V(.54, .38, .62)
    s.hipj, s.knee, s.hock, s.hpaw = V(-.72, .42, 1.35), V(-.50, .52, .84), V(-.88, .50, .42), V(-.68, .50, .19)
    s.hr, s.hpaw_r = (.33, .23), V(.40, .29, .20)
    s.tail = [V(-1.30, 0, 1.75) + V(-.30, 0, .21) * i for i in range(8)]; s.tail_r = [.22, .21, .21, .22, .23, .23, .22, .18]
    s.hips, s.spine, s.chest = V(-.80, 0, 1.66), V(-.1, 0, 1.68), V(.52, 0, 1.72)
    s.head_at = V(1.40, 0, 3.06); s.head_pivot = V(1.05, 0, 2.45)
    s.head_r = V(1.06, 1.26, 1.08); s.cheek_c, s.cheek_r = V(.20, .52, -.38), V(.76, .74, .68)
    s.eye_c, s.eye_r = V(.94, .55, -.06), V(.16, .37, .40)
    s.ear_c, s.ear_up, s.ear_open = V(-.02, .70, .68), V(-.08, .36, 1), V(1, .34, 0); s.ear_h, s.ear_w, s.ear_t, s.ear_tip = 1.02, .60, .20, .10
    s.fur = dict(body=.36, chest=.58, belly=.42, leg=.13, paw=.075, tail=.62, head=.13, cheek=.42, face=.05, ear=.07, tuft=.30)
    s.coat = dict(base='#ffeedd', second='#fad9c0', white='#fffdf8', earin='#ffe3dd', nose='#ee8f92', eye='#3f9fe6', eye2='#9fe0ff', collar='#7a6be0')
    s.pattern = coat.pattern_cream; s.comb, s.clump = 1.9, .45; s.hairs, s.children, s.hair_r = (6500, 3200, 6000), 40, (.0125, .0025)
    s.collar_at, s.collar_out = .52, .30; s.hat = (.12, 1.05)
    s.sit = dict(s.sit, z=1.02, x=-.12, hips=38, spine=42, chest=34, fx=.62, head=(.12, 0, -.05)); s.loaf = dict(s.loaf, z=1.08, fat=1.); s.curl = dict(s.curl, head=(.26, 0, -.80), chest=-6, neck=-60)
    return s

def kalamae():
    """Kalamae (dark toffee): a slim Siamese with very big ears, long legs and blue almond eyes."""
    s = bualoy(); s.id, s.name, s.name_th = 'kalamae-3d', 'Kalamae (3D, furry)', 'กาละแม (3D ขนสั้น)'
    s.hip_c, s.hip_r = V(-.86, 0, 1.92), V(.66, .56, .60)
    s.mid_c, s.mid_r = V(-.05, 0, 1.94), V(1.15, .50, .52)
    s.chest_c, s.chest_r = V(.62, 0, 1.98), V(.64, .54, .66)
    s.neck0, s.neck1, s.neck_r = V(.80, 0, 2.20), V(1.24, 0, 2.95), (.48, .42)
    s.shoulder, s.elbow, s.wrist, s.fpaw = V(.76, .30, 1.70), V(.66, .33, 1.02), V(.78, .33, .38), V(.88, .33, .17)
    s.fr, s.fpaw_r = (.24, .185, .165), V(.29, .22, .18)
    s.thigh_c, s.thigh_r = V(-.82, .32, 1.40), V(.46, .27, .66)
    s.hipj, s.knee, s.hock, s.hpaw = V(-.84, .30, 1.80), V(-.52, .36, 1.08), V(-1.06, .34, .56), V(-.80, .34, .16)
    s.hr, s.hpaw_r = (.24, .155), V(.34, .22, .17); s.leg_k = .16
    s.tail = [V(-1.40, 0, 2.12) + V(-.36, 0, .25) * i for i in range(8)]; s.tail_r = [.17, .16, .155, .15, .145, .14, .13, .11]
    s.hips, s.spine, s.chest = V(-.86, 0, 2.05), V(-.1, 0, 2.08), V(.56, 0, 2.12)
    s.head_at = V(1.58, 0, 3.42); s.head_pivot = V(1.26, 0, 2.90)
    s.head_r = V(.98, 1.04, .90); s.cheek_c, s.cheek_r = V(.26, .40, -.34), V(.66, .58, .52); s.bridge_c, s.bridge_r = V(.72, 0, -.14), V(.46, .34, .36)
    s.pad_c, s.pad_r = V(1.00, .16, -.38), V(.24, .22, .19); s.chin_c, s.chin_r = V(.86, 0, -.55), V(.24, .21, .16)
    s.eye_c, s.eye_r, s.eye_tilt = V(.88, .47, -.02), V(.15, .33, .33), -.22
    s.ear_c, s.ear_up, s.ear_open = V(-.02, .58, .50), V(-.10, .56, 1), V(1, .40, 0); s.ear_h, s.ear_w, s.ear_t, s.ear_tip = 1.34, .74, .20, .12
    s.nose_z, s.mouth_w = -.27, .22
    s.fur = dict(body=.075, chest=.09, belly=.08, leg=.055, paw=.04, tail=.085, head=.06, cheek=.075, face=.04, ear=.035, tuft=.09)
    s.coat = dict(base='#f8ead4', second='#6a4a3e', white='#fffaf0', earin='#f8d2ca', nose='#8a5a52', eye='#2f8fe0', eye2='#8ad6ff', collar='#f0b429')
    s.pattern = coat.pattern_siamese; s.collar_at, s.collar_out = .42, .11; s.weight_size = dict(hips=.62, spine=.60, chest=.62, neck=.55, uparm=.75, forearm=.7, ffoot=.7, thigh=.72, shin=.7, hfoot=.7)
    s.body_box, s.head_box = ((-4.6, -1.2, -.12), (2.2, 1.2, 4.4)), ((-1.5, -1.7, -1.3), (1.7, 1.7, 2.3))
    s.sit = dict(hips=52, spine=60, chest=52, neck=14, x=-.05, z=.86, head=(.16, 0, -.02), fx=.60, fw=.8, hx=.10, hw=.44, hyaw=12, tail_el=(-30, -6, 0, 2, 6), tail_az=(-30, -80, -130, -165, -190))
    s.loaf = dict(s.loaf, z=.92, chest=6, fx=1.30, fy=.27, fsize=.86, hx=-.30, hy=.40, hsize=1., fat=1.06, head=(.06, 0, -.10)); s.curl = dict(s.curl, head=(.26, 0, -.62), nod=-8, chest=-4, neck=-58, fx=1.62, fy=.36)
    s.tail_up = (14, 30, 58, 84, 110); s.hat, s.ear_slant = (.10, .86), -6.
    s.walk = dict(reach=.60, lift=.32, shift=.03, narrow=.05); s.run = dict(front=(.62, -.58, .46), hind=(.62, -.58, .48), stride=4.0)
    s.low = dict(x=-.05, hips=1.50, tip=-9, neck=-22, head=(.16, 0, -.30), fx=.22, hx=.16); s.jump = dict(dz=-.45); s.hang = dict(x=.10, z=.92, head=(.12, 0, -.06), fx=1.34, fz=1.50, hx=.52, hz=-.46)
    s.groom = dict(hx=.06, hz=-.16, nod=-20, paw=(1.42, -.24, 2.42)); s.bow = dict(x=-.10, up=.02, tip=31, head=(.04, 0, .02), fx=.86); s.knead = dict(x=0, hips=1.78, tip=2, hx=.05, hz=-.05)
    s.climb = dict(off=1.30, mid=.72, tall=1.1, head=(.10, 0, -.06), headb=(0, 0, .02), fz=2.10, fzb=2.70, fyb=1.22, hz=-.70, reach=.44)
    s.bat = dict(path=((1.25, -.32, .80), (1.75, -.42, 2.30), (2.55, -.32, 1.45), (1.20, -.33, .30))); s.eat = dict(back=.55, tip=25, neck=-52, head=(.22, 0, -.72), nod=-32)
    return s


# ---------------------------------------------------------------- the same cats with a smooth skin, like a vinyl toy: no hair at all

def smooth(s, id, name, name_th):
    s.id, s.name, s.name_th, s.style = id, name, name_th, 'smooth'; s.dish = .25; s.collar_out = .04; s.whisker = 0; s.contrast = .80; s.eye_r = s.eye_r * V(.72, 1, 1); return s

def bualoy_smooth():
    s = smooth(bualoy(), 'bualoy-smooth', 'Bualoy (3D, smooth)', 'บัวลอย (3D ผิวเรียบ)')
    s.coat = dict(s.coat, base='#a9bcdf', second='#5f7099', white='#f3f1f6', earin='#f5c6c4'); return s

def saimai_smooth():
    """Without hair, the long coat is in the shape: pointed locks on the cheeks and chest, a curl on the forehead, a tail like a plume."""
    s = smooth(saimai(), 'saimai-smooth', 'Saimai (3D, smooth)', 'สายไหม (3D ผิวเรียบ)'); s.tail_r = [.24, .33, .43, .51, .54, .50, .38, .13]
    s.head_tufts = [(V(.10, .95, -.42), V(-.12, 1.66, -.62), .40, .07), (V(.12, .88, -.66), V(-.02, 1.42, -1.04), .34, .07), (V(-.05, .98, -.12), V(-.34, 1.52, -.18), .30, .07), (V(.34, 0, .96), V(.92, 0, 1.30), .24, .07), (V(.10, .06, 1.00), V(.40, .16, 1.42), .20, .07)]
    s.body_tufts = [(V(1.00, 0, 1.62), V(1.46, 0, 1.06), .46, .07), (V(.92, .34, 1.66), V(1.24, .50, 1.12), .36, .07), (V(.80, .56, 1.78), V(.88, .84, 1.36), .30, .06), (V(-1.00, .44, 1.20), V(-1.42, .66, .86), .30, .06)]
    s.coat = dict(s.coat, base='#ffe9d6', second='#f4b491', white='#fbf8f6', earin='#f7c3bf', collar='#a19df2'); return s

def kalamae_smooth():
    s = smooth(kalamae(), 'kalamae-smooth', 'Kalamae (3D, smooth)', 'กาละแม (3D ผิวเรียบ)'); s.paw_group = 'second'; s.ear_trim = .03; s.shades = dict(base=24, second=24, white=0, earin=4)
    s.coat = dict(s.coat, base='#f6e6cf', second='#80594a', earin='#e8b3aa', nose='#e2968f', collar='#f0b429', line='#2b1b1a'); s.lid_w = .74; return s
