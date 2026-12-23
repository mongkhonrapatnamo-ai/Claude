"""Draws the frames of one cat with fur, as EXR files that also say which colour group every pixel belongs to.
usage: python3 render.py <cat> <folder> [part/parts] [anim ...]     part/parts: this process's share of the frames, e.g. 0/3
Without names: the 18 poses the engine knows. climb = all six climbing poses.
Frames that are already there are kept, so a stopped run goes on where it was."""
import os, sys, time
import bpy
import anim, cats, model, poses, studio

def main():
    name, out = sys.argv[1:3]; share = next((a for a in sys.argv[3:] if '/' in a), '0/1'); k, n = map(int, share.split('/')); names = [a for a in sys.argv[3:] if '/' not in a] or list(poses.ANIMS)
    if 'climb' in names: names = [a for a in names if a != 'climb'] + list(poses.CLIMBS)
    poses.ANIMS.update(poses.CLIMBS)
    os.makedirs(out, exist_ok=True); todo = [(a, i) for a in names for i in range(poses.ANIMS[a]['frames'])][k::n]; todo = [(a, i) for a, i in todo if not os.path.exists(f'{out}/{a}-{i:02d}.exr')]
    if not todo: return
    s = getattr(cats, name)(); cat = model.build(s, tex=2048); rig = anim.rig_of(cat); studio.setup(288, 240, int(os.environ.get('SPP', 64)), style=s.style); studio.game_camera(); sc = bpy.context.scene
    if n > 1: sc.render.threads_mode = 'FIXED'; sc.render.threads = max(1, (os.cpu_count() + n - 1) // n)
    im = sc.render.image_settings; im.media_type = 'MULTI_LAYER_IMAGE'; im.file_format = 'OPEN_EXR_MULTILAYER'; im.color_depth = '16'; im.exr_codec = 'ZIP'
    for a, i in todo:
        t = time.time(); anim.apply(cat, rig, poses.pose(s, a, i)); sc.render.filepath = f'{out}/.{a}-{i:02d}.part.exr'; bpy.ops.render.render(write_still=True); os.replace(sc.render.filepath, f'{out}/{a}-{i:02d}.exr'); print(f'{a} {i} {time.time() - t:.1f}s', flush=True)

if __name__ == '__main__': main()
