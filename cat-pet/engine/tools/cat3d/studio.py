"""Lights, camera and picture settings."""
import math
import bpy, numpy as np
from mathutils import Vector

def light(name, kind, energy, rot, size=2., colour=(1, 1, 1)):
    l = bpy.data.lights.new(name, kind); l.energy = energy; l.color = colour
    if kind == 'SUN': l.angle = size
    o = bpy.data.objects.new(name, l); bpy.context.scene.collection.objects.link(o); o.rotation_euler = [math.radians(a) for a in rot]; return o

def setup(w, h, samples=64, denoise=True, style='fur'):
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'; c = sc.cycles; c.device = 'CPU'; c.samples = samples; c.use_denoising = denoise; c.use_adaptive_sampling = False; c.seed = 3
    c.max_bounces = 6; c.diffuse_bounces = 3; c.glossy_bounces = 2; c.transmission_bounces = 2; c.transparent_max_bounces = 6; c.caustics_reflective = c.caustics_refractive = False; c.pixel_filter_type = 'BLACKMAN_HARRIS'; c.filter_width = 1.3
    sc.render.resolution_x, sc.render.resolution_y, sc.render.resolution_percentage = w, h, 100; sc.render.film_transparent = True; sc.render.use_persistent_data = True
    sc.view_settings.view_transform = 'Standard'; sc.view_settings.look = 'None'; sc.render.image_settings.color_mode = 'RGBA'
    try: sc.cycles_curves.shape = 'RIBBONS'; sc.cycles_curves.subdivisions = 2
    except Exception: pass
    wd = bpy.data.worlds.new('sky'); sc.world = wd; wd.use_nodes = True; bg = wd.node_tree.nodes['Background']; bg.inputs[0].default_value = (.90, .94, 1, 1); bg.inputs[1].default_value = .85
    # key from the upper left front, a soft fill from the right, a rim from behind so the fur edge glows
    if style == 'fur': light('key', 'SUN', 4.0, (48, 0, -32), .35, (1, .965, .91)); light('fill', 'SUN', 1.0, (62, 0, 48), .8, (.93, .95, 1)); light('rim', 'SUN', 2.6, (-52, 0, 20), .3, (1, .98, .95))
    else:                                    # a big soft lamp and little sky: round shapes with a gentle shine
        bg.inputs[0].default_value = (1, 1, 1, 1); bg.inputs[1].default_value = .58; light('key', 'SUN', 3.5, (46, 0, -34), .75); light('fill', 'SUN', .62, (64, 0, 50), 1.); light('rim', 'SUN', 2.1, (-54, 0, 24), .5)
    vl = bpy.context.view_layer
    for i in range(3): a = vl.aovs.add(); a.name = f'g{i + 1}'; a.type = 'COLOR'

PITCH, UNIT, FLOOR = 6., 30, -.62      # camera tilt, picture pixels per unit at 288x240, and how near the paws are that touch the floor line

def game_camera():
    """The view of the sprites: the floor under the near paws is on row 186 of 240, the cat's middle on column 144."""
    p = math.radians(PITCH); u = 2.2 + FLOOR * math.sin(p); return camera(PITCH, 9.6, (0, u * math.sin(p), u * math.cos(p)))

def project(x):
    """A place in the world → pixel (column, row) of a 288x240 frame."""
    p = math.radians(PITCH); return 144 + UNIT * x[0], 186 - UNIT * (x[1] * math.sin(p) + x[2] * math.cos(p) - FLOOR * math.sin(p))

def camera(pitch, scale, at):
    """A camera without perspective looking along +Y, tilted down by pitch degrees, with the point 'at' in the middle."""
    sc = bpy.context.scene; o = sc.camera
    if o is None:
        c = bpy.data.cameras.new('camera'); c.type = 'ORTHO'; c.clip_end = 100; o = bpy.data.objects.new('camera', c); sc.collection.objects.link(o); sc.camera = o
    p = math.radians(pitch); d = Vector((0, math.cos(p), -math.sin(p))); o.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler(); o.location = Vector(at) - d * 30; o.data.ortho_scale = scale
    return o
