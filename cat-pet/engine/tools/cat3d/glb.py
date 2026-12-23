"""The cat as a real 3D model with its skeleton and all 18 poses as animations: <out>.glb, for any 3D viewer or engine.
Real hair does not fit this format, so a furry cat's texture carries painted fur instead; the attribute _FURLEN tells a viewer how long
the hair is at every point (viewer.html draws fur from it). A smooth cat's patches have
soft borders here; in the pack they are crisp, because every pixel belongs to one colour group.
usage: python3 glb.py <cat> <out.glb>"""
import os, sys
import bpy, numpy as np
import anim, cats, model, poses, coat

FPS = 60


def main():
    name, out = sys.argv[1:3]; s = getattr(cats, name)(); fur = s.style == 'fur'; cat = model.build(s, fur=False, tex=1024, h=(.12, .085) if fur else (.11, .055), painted_fur=True if fur else None); rig = anim.rig_of(cat); arm = cat['arm']; sc = bpy.context.scene; sc.render.fps = FPS
    for o in (cat['body'], cat['head']): o.data.materials.pop(index=1)
    # the extra pictures that only the sprite renders need stay out of the file
    for m in bpy.data.materials:
        nt = m.node_tree
        for n in [n for n in nt.nodes if n.type == 'OUTPUT_AOV' or (n.type == 'TEX_IMAGE' and '-g' in n.image.name)]: nt.nodes.remove(n)
    # hair length of every point, for a viewer that can draw fur (attribute _FURLEN)
    for o, part, P in ((cat['body'], 'body', cat['bv']), (cat['head'], 'head', cat['hv'])): o.data.attributes.new('_FURLEN', 'FLOAT', 'POINT').data.foreach_set('value', (model.fur_length(P, part, s) if fur else np.zeros(len(P))).astype(np.float32))
    # one mesh, so a viewer draws it in a handful of calls
    bpy.ops.object.select_all(action='DESELECT'); [o.select_set(True) for o in (cat['body'], cat['head'], *cat['parts'])]; bpy.context.view_layer.objects.active = cat['body']; bpy.ops.object.join(); body = cat['body']; body.name = s.id
    arm.animation_data_create()
    for a, d in poses.ANIMS.items():
        act = bpy.data.actions.new(a); act.use_fake_user = True; arm.animation_data.action = act; ms = d.get('ms') or [1000 / d['fps']] * d['frames']; t = 0.
        for i, m in enumerate(ms): anim.apply(cat, rig, poses.pose(s, a, i), frame=round(t * FPS / 1000)); t += m
        if d.get('loop', True): anim.apply(cat, rig, poses.pose(s, a, 0), frame=round(t * FPS / 1000))
        smooth(act)
    arm.animation_data.action = None; anim.apply(cat, rig, poses.stand(s))
    bpy.ops.object.select_all(action='DESELECT'); arm.select_set(True); body.select_set(True)
    bpy.ops.export_scene.gltf(filepath=out, export_format='GLB', use_selection=True, export_animations=True, export_animation_mode='ACTIONS', export_force_sampling=False, export_optimize_animation_size=True, export_image_format='JPEG', export_jpeg_quality=88, export_influence_nb=4, export_yup=True, export_attributes=True, export_morph=False, export_apply=False)
    print(out, f'{os.path.getsize(out) / 1e6:.2f} MB', len(body.data.polygons), 'triangles')

def smooth(act):
    for l in act.layers:
        for st in l.strips:
            for cb in st.channelbags:
                for fc in cb.fcurves:
                    for k in fc.keyframe_points: k.interpolation = 'CONSTANT' if any(f'"{n}.' in fc.data_path for n in ('eye', 'lid', 'glad')) else 'LINEAR'          # a blink is shut or open, not halfway

if __name__ == '__main__': main()
