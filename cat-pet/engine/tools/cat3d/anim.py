"""Puts a pose on the Blender cat."""
import bpy, numpy as np
from mathutils import Matrix
from rig import Rig

def rig_of(cat):
    return Rig(cat['bones'], {b.name: np.array(b.matrix_local) for b in cat['arm'].data.bones}, cat['spec'])

def apply(cat, rig, pose, frame=None):
    M = rig.solve(pose)
    for n, m in rig.basis(M).items():
        b = cat['arm'].pose.bones[n]; b.rotation_mode = 'QUATERNION'; b.matrix_basis = Matrix(m.tolist())
        if frame is not None:
            for k in ('location', 'rotation_quaternion', 'scale'): b.keyframe_insert(k, frame=frame)
    return M
