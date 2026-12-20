"""
Procedural low-poly monster builder for Rogue Swarm (SRD 5.1 creatures).

Run headless:
  blender --background --factory-startup --python Tools/Blender/build_monsters.py -- [names...] [--preview DIR]

Every monster is one skinned mesh (rigid weights) on a small armature, sharing a
single palette texture (MonsterPalette.png) so the whole horde can use one material.
Animations (NLA strips -> FBX takes): Idle, Walk, Attack, Death. In place, 30 fps.
Characters face Blender -Y, which lands on Unity +Z with the export settings below.
"""
import bpy, bmesh, math, os, sys
from mathutils import Matrix, Vector, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT_DIR = os.path.join(REPO, "Assets", "Models", "Monsters")
PALETTE_NAME = "MonsterPalette"

# ---------------------------------------------------------------- palette
# Fixed order: indices map to texture cells, so only ever APPEND new colours.
PALETTE = [
    ("black", (0.05, 0.05, 0.06)), ("white", (0.95, 0.93, 0.88)),
    ("eye_yellow", (1.0, 0.85, 0.1)), ("eye_red", (0.95, 0.12, 0.08)),
    ("steel", (0.62, 0.64, 0.68)), ("steel_dark", (0.36, 0.37, 0.41)),
    ("rust", (0.55, 0.33, 0.2)), ("wood", (0.48, 0.32, 0.18)),
    ("wood_dark", (0.3, 0.2, 0.12)), ("leather", (0.45, 0.3, 0.16)),
    ("leather_dark", (0.27, 0.18, 0.11)), ("cloth_brown", (0.38, 0.28, 0.2)),
    ("goblin_skin", (0.45, 0.65, 0.22)), ("kobold_skin", (0.72, 0.32, 0.16)),
    ("kobold_belly", (0.86, 0.6, 0.35)), ("rat_fur", (0.42, 0.36, 0.32)),
    ("rat_pink", (0.9, 0.6, 0.62)), ("wolf_fur", (0.5, 0.5, 0.53)),
    ("wolf_light", (0.78, 0.76, 0.72)), ("wolf_dark", (0.28, 0.28, 0.31)),
    ("bone", (0.88, 0.85, 0.74)), ("zombie_skin", (0.55, 0.64, 0.47)),
    ("zombie_shirt", (0.36, 0.42, 0.52)), ("wound", (0.5, 0.08, 0.08)),
    ("orc_skin", (0.42, 0.52, 0.32)), ("hob_skin", (0.82, 0.42, 0.2)),
    ("hob_red", (0.55, 0.12, 0.1)), ("gnoll_fur", (0.74, 0.6, 0.38)),
    ("gnoll_spot", (0.35, 0.25, 0.16)), ("bug_fur", (0.47, 0.31, 0.18)),
    ("bug_face", (0.66, 0.5, 0.34)), ("ogre_skin", (0.7, 0.6, 0.4)),
    ("hide", (0.55, 0.42, 0.28)), ("rope", (0.7, 0.6, 0.4)),
    ("mouth", (0.3, 0.06, 0.08)), ("tusk", (0.93, 0.9, 0.78)),
]
PAL_INDEX = {n: i for i, (n, _) in enumerate(PALETTE)}
CELLS, CELL_PX = 16, 8


def palette_uv(name):
    i = PAL_INDEX[name]
    cx, cy = i % CELLS, i // CELLS
    return ((cx + 0.5) / CELLS, 1.0 - (cy + 0.5) / CELLS)


def ensure_palette_image():
    img = bpy.data.images.get(PALETTE_NAME)
    if img:
        return img
    size = CELLS * CELL_PX
    img = bpy.data.images.new(PALETTE_NAME, size, size, alpha=False)
    px = [0.0] * (size * size * 4)
    for i, (_, rgb) in enumerate(PALETTE):
        cx, cy = i % CELLS, i // CELLS
        for y in range(CELL_PX):
            for x in range(CELL_PX):
                row = size - 1 - (cy * CELL_PX + y)
                o = (row * size + cx * CELL_PX + x) * 4
                px[o:o + 4] = [rgb[0], rgb[1], rgb[2], 1.0]
    img.pixels = px
    os.makedirs(OUT_DIR, exist_ok=True)
    img.filepath_raw = os.path.join(OUT_DIR, PALETTE_NAME + ".png")
    img.file_format = "PNG"
    img.save()
    return img


def palette_material():
    mat = bpy.data.materials.get(PALETTE_NAME)
    if mat:
        return mat
    mat = bpy.data.materials.new(PALETTE_NAME)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Roughness"].default_value = 0.85
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = ensure_palette_image()
    tex.interpolation = "Closest"
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    return mat


# ---------------------------------------------------------------- builder
def mat_of(loc, rot=(0, 0, 0), scale=(1, 1, 1)):
    r = Euler([math.radians(a) for a in rot], "XYZ").to_matrix().to_4x4()
    s = Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    return Matrix.Translation(loc) @ r @ s


def mirror_bone(b):
    return b[:-2] + ".R" if b.endswith(".L") else b


class Creature:
    def __init__(self, name, kind, height):
        self.name, self.kind, self.height = name, kind, height
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.verify()
        self.dl = self.bm.verts.layers.deform.verify()
        self.bones = []          # (name, head, tail, parent)
        self.groups = {}
        self.anim = {}           # animation tuning
        self.J = {}

    def bone(self, name, head, tail, parent=None):
        self.groups[name] = len(self.bones)
        self.bones.append((name, Vector(head), Vector(tail), parent))

    def _finish(self, verts, color, bone, taper=None):
        if taper:
            for v in verts:
                if v.co.z > 0:
                    v.co.x *= taper[0]
                    v.co.y *= taper[1]
        faces = set()
        for v in verts:
            faces.update(v.link_faces)
        return verts, list(faces)

    def _place(self, verts, faces, M, color, bone):
        bmesh.ops.transform(self.bm, matrix=M, verts=verts)
        bmesh.ops.recalc_face_normals(self.bm, faces=faces)
        u = palette_uv(color)
        gi = self.groups[bone]
        for f in faces:
            f.smooth = False
            for l in f.loops:
                l[self.uv].uv = u
        for v in verts:
            v[self.dl][gi] = 1.0

    def box(self, size, loc, color, bone, rot=(0, 0, 0), taper=None):
        r = bmesh.ops.create_cube(self.bm, size=1.0)
        verts, faces = self._finish(r["verts"], color, bone, taper)
        self._place(verts, faces, mat_of(loc, rot, size), color, bone)

    def cone(self, r1, r2, depth, loc, color, bone, rot=(0, 0, 0), segs=6, scale=(1, 1, 1)):
        r = bmesh.ops.create_cone(self.bm, cap_ends=True, cap_tris=False, segments=segs,
                                  radius1=r1, radius2=max(r2, 0.0), depth=depth)
        verts, faces = self._finish(r["verts"], color, bone)
        self._place(verts, faces, mat_of(loc, rot, scale), color, bone)

    def ico(self, radius, loc, color, bone, scale=(1, 1, 1), rot=(0, 0, 0), subdiv=1):
        r = bmesh.ops.create_icosphere(self.bm, subdivisions=subdiv, radius=radius)
        verts, faces = self._finish(r["verts"], color, bone)
        self._place(verts, faces, mat_of(loc, rot, scale), color, bone)

    def sym(self, fn, *args, loc, bone, rot=(0, 0, 0), **kw):
        fn(*args, loc=loc, bone=bone, rot=rot, **kw)
        fn(*args, loc=(-loc[0], loc[1], loc[2]), bone=mirror_bone(bone),
           rot=(rot[0], -rot[1], -rot[2]), **kw)


# ---------------------------------------------------------------- templates
def biped(c, P):
    hip, hw, lt = P["hip_h"], P["hip_w"], P["leg_th"]
    th, tw, td = P["torso_h"], P["torso_w"], P["torso_d"]
    sw, al, at, hh = P["shoulder_w"], P["arm_len"], P["arm_th"], P["head_h"]
    neck = P.get("neck", 0.03)
    chest, sh = hip + th * 0.45, hip + th
    h0 = sh + neck
    c.bone("root", (0, 0, 0), (0, 0, 0.15 * hip))
    c.bone("hips", (0, 0, hip), (0, 0, chest), "root")
    c.bone("spine", (0, 0, chest), (0, 0, sh), "hips")
    c.bone("head", (0, 0, h0), (0, 0, h0 + hh), "spine")
    for s, x in (("L", sw), ("R", -sw)):
        c.bone("upperarm." + s, (x, 0, sh - 0.02), (x, 0, sh - al * 0.5), "spine")
        c.bone("lowerarm." + s, (x, 0, sh - al * 0.5), (x, 0, sh - al), "upperarm." + s)
    for s, x in (("L", hw), ("R", -hw)):
        c.bone("thigh." + s, (x, 0, hip), (x, 0, hip * 0.5), "hips")
        c.bone("shin." + s, (x, 0, hip * 0.5), (x, 0, 0.04), "thigh." + s)
    hand_z = sh - al * 0.95 - at * 0.55
    c.J = dict(hip=hip, chest=chest, sh=sh, head0=h0, head1=h0 + hh, sw=sw, hw=hw,
               hand_z=hand_z, td=td, tw=tw, th=th, at=at, lt=lt)
    col = P["col"]
    if not P.get("no_torso"):
        c.box((tw * 0.95, td * 0.95, th * 0.36), (0, 0, hip + th * 0.06), col["belt"], "hips")
        c.box((tw, td, th * 0.72), (0, 0, hip + th * 0.6), col["shirt"], "spine",
              taper=(P.get("taper", 1.0), 1.0))
    if not P.get("no_arms"):
        c.sym(c.box, (at, at, al * 0.52), loc=(sw, 0, sh - al * 0.25), bone="upperarm.L",
              color=col.get("arms", col["skin"]))
        c.sym(c.box, (at * 0.9, at * 0.9, al * 0.47), loc=(sw, 0, sh - al * 0.72), bone="lowerarm.L",
              color=col.get("forearms", col["skin"]))
        c.sym(c.box, (at * 1.15, at * 1.2, at * 1.1), loc=(sw, 0, hand_z), bone="lowerarm.L",
              color=col.get("hands", col["skin"]))
    if not P.get("no_legs"):
        fh = max(0.05, hip * 0.08)
        c.sym(c.box, (lt * 1.05, lt * 1.05, hip * 0.52), loc=(hw, 0, hip * 0.75), bone="thigh.L",
              color=col["pants"])
        c.sym(c.box, (lt * 0.9, lt * 0.9, hip * 0.46), loc=(hw, 0, hip * 0.3), bone="shin.L",
              color=col.get("shins", col["pants"]))
        c.sym(c.box, (lt * 1.15, lt * 1.9, fh), loc=(hw, -lt * 0.4, fh / 2), bone="shin.L",
              color=col.get("feet", col["pants"]))
    c.anim.update(hunch=P.get("hunch", 0.0), arm_fwd=P.get("arm_fwd", 0.0))


def quadruped(c, P):
    L, hz, bw, bd = P["body_len"], P["hip_h"], P["body_w"], P["body_d"]
    lx, lt = P["leg_x"], P["leg_th"]
    hu, hl, tl = P.get("head_up", 0.05), P["head_len"], P.get("tail_len", 0.3)
    c.bone("root", (0, 0, 0), (0, 0, 0.15 * hz))
    c.bone("body", (0, L * 0.5, hz), (0, -L * 0.5, hz), "root")
    c.bone("head", (0, -L * 0.5, hz + hu), (0, -L * 0.5 - hl, hz + hu), "body")
    c.bone("tail", (0, L * 0.5, hz), (0, L * 0.5 + tl, hz), "body")
    fy, by = -L * 0.5 + lt, L * 0.5 - lt
    for s, x in (("L", lx), ("R", -lx)):
        c.bone("frontleg." + s, (x, fy, hz), (x, fy, hz * 0.5), "body")
        c.bone("frontshin." + s, (x, fy, hz * 0.5), (x, fy, 0.02), "frontleg." + s)
        c.bone("backleg." + s, (x, by, hz), (x, by, hz * 0.5), "body")
        c.bone("backshin." + s, (x, by, hz * 0.5), (x, by, 0.02), "backleg." + s)
    col = P["col"]
    c.box((bw, L, bd), (0, 0, hz + bd * 0.15), col["body"], "body", taper=(0.9, 0.95))
    for leg, y in (("front", fy), ("back", by)):
        c.sym(c.box, (lt, lt, hz * 0.55), loc=(lx, y, hz * 0.72), bone=leg + "leg.L", color=col["legs"])
        c.sym(c.box, (lt * 0.8, lt * 0.8, hz * 0.5), loc=(lx, y, hz * 0.27), bone=leg + "shin.L",
              color=col["legs"])
        c.sym(c.box, (lt * 1.05, lt * 1.4, 0.04), loc=(lx, y - lt * 0.2, 0.02), bone=leg + "shin.L",
              color=col.get("paws", col["legs"]))
    c.J = dict(L=L, hz=hz, fy=fy, by=by, hu=hu, hl=hl)


# ---------------------------------------------------------------- monsters
def make_goblin():
    c = Creature("Goblin", "biped", 1.05)
    biped(c, dict(hip_h=0.42, hip_w=0.08, leg_th=0.08, torso_h=0.32, torso_w=0.3, torso_d=0.2,
                  shoulder_w=0.19, arm_len=0.4, arm_th=0.065, head_h=0.27, neck=0.02, hunch=0.12,
                  col=dict(skin="goblin_skin", shirt="leather", belt="leather_dark",
                           pants="cloth_brown", shins="goblin_skin", feet="goblin_skin")))
    J = c.J
    hz = J["head0"] + 0.12
    c.box((0.27, 0.24, 0.22), (0, 0, hz), "goblin_skin", "head", taper=(0.85, 0.85))
    c.sym(c.cone, 0.05, 0.0, 0.22, loc=(0.18, 0.02, hz + 0.03), bone="head", rot=(0, 72, 0),
          color="goblin_skin", segs=4, scale=(1, 0.5, 1))
    c.cone(0.035, 0.0, 0.12, (0, -0.15, hz - 0.02), "goblin_skin", "head", rot=(100, 0, 0), segs=4)
    c.sym(c.box, (0.055, 0.02, 0.035), loc=(0.065, -0.118, hz + 0.03), bone="head", color="eye_yellow")
    c.box((0.11, 0.02, 0.02), (0, -0.118, hz - 0.07), "mouth", "head")
    # scimitar, right hand, pointing forward
    hx, hzz = -J["sw"], J["hand_z"]
    c.box((0.09, 0.03, 0.03), (hx, -0.06, hzz), "steel_dark", "lowerarm.R")
    c.box((0.02, 0.4, 0.06), (hx, -0.27, hzz + 0.03), "steel", "lowerarm.R", rot=(8, 0, 0), taper=None)
    # round shield, left forearm
    c.cone(0.14, 0.14, 0.03, (J["sw"] + 0.06, 0, hzz + 0.12), "wood", "lowerarm.L", rot=(0, 90, 0), segs=8)
    c.cone(0.04, 0.0, 0.04, (J["sw"] + 0.09, 0, hzz + 0.12), "steel", "lowerarm.L", rot=(0, 90, 0), segs=6)
    return c


def make_kobold():
    c = Creature("Kobold", "biped", 0.85)
    biped(c, dict(hip_h=0.34, hip_w=0.07, leg_th=0.07, torso_h=0.26, torso_w=0.24, torso_d=0.18,
                  shoulder_w=0.15, arm_len=0.32, arm_th=0.055, head_h=0.2, neck=0.02, hunch=0.18,
                  col=dict(skin="kobold_skin", shirt="kobold_belly", belt="leather_dark",
                           pants="kobold_skin")))
    J = c.J
    hz = J["head0"] + 0.09
    c.box((0.17, 0.19, 0.16), (0, 0.01, hz), "kobold_skin", "head", taper=(0.9, 0.9))
    c.box((0.12, 0.16, 0.08), (0, -0.14, hz - 0.03), "kobold_skin", "head", taper=(0.8, 1.0))
    c.box((0.1, 0.12, 0.03), (0, -0.14, hz - 0.075), "kobold_belly", "head")
    c.sym(c.cone, 0.025, 0.0, 0.13, loc=(0.055, 0.06, hz + 0.09), bone="head", rot=(-45, 0, 0),
          color="bone", segs=4)
    c.sym(c.box, (0.04, 0.02, 0.03), loc=(0.05, -0.088, hz + 0.03), bone="head", color="eye_yellow")
    # harness strap
    c.box((0.05, J["td"] * 1.02, J["th"] * 0.74), (0.04, 0, J["hip"] + J["th"] * 0.6), "leather_dark", "spine",
          rot=(0, 25, 0))
    # tail
    c.box((0.08, 0.22, 0.07), (0, 0.18, J["hip"] - 0.02), "kobold_skin", "hips", rot=(15, 0, 0),
          taper=(0.8, 1.0))
    c.cone(0.04, 0.0, 0.22, (0, 0.38, J["hip"] - 0.07), "kobold_skin", "hips", rot=(-75, 0, 0), segs=4)
    # spear
    hx, hzz = -J["sw"], J["hand_z"]
    c.box((0.022, 0.85, 0.022), (hx, -0.18, hzz), "wood", "lowerarm.R")
    c.cone(0.03, 0.0, 0.12, (hx, -0.66, hzz), "steel", "lowerarm.R", rot=(90, 0, 0), segs=4)
    return c


def make_giant_rat():
    c = Creature("GiantRat", "quad", 0.35)
    quadruped(c, dict(body_len=0.42, hip_h=0.14, body_w=0.2, body_d=0.17, leg_x=0.07, leg_th=0.05,
                      head_up=0.04, head_len=0.18, tail_len=0.45,
                      col=dict(body="rat_fur", legs="rat_fur", paws="rat_pink")))
    J = c.J
    hy, hz = -J["L"] * 0.5, J["hz"] + J["hu"]
    c.ico(0.12, (0, 0.12, J["hz"] + 0.05), "rat_fur", "body", scale=(0.9, 1.1, 0.8))
    c.cone(0.085, 0.015, 0.21, (0, hy - 0.08, hz), "rat_fur", "head", rot=(92, 0, 0), segs=6)
    c.sym(c.cone, 0.04, 0.04, 0.012, loc=(0.06, hy - 0.02, hz + 0.08), bone="head", rot=(80, 0, 20),
          color="rat_pink", segs=6)
    c.sym(c.box, (0.02, 0.02, 0.02), loc=(0.045, hy - 0.08, hz + 0.035), bone="head", color="eye_red")
    c.box((0.025, 0.02, 0.02), (0, hy - 0.185, hz - 0.005), "rat_pink", "head")
    c.box((0.02, 0.01, 0.03), (0, hy - 0.17, hz - 0.035), "white", "head")
    c.cone(0.03, 0.008, 0.45, (0, J["L"] * 0.5 + 0.22, J["hz"] - 0.01), "rat_pink", "tail", rot=(-92, 0, 0),
           segs=4)
    return c


def make_wolf():
    c = Creature("Wolf", "quad", 0.85)
    quadruped(c, dict(body_len=0.75, hip_h=0.48, body_w=0.28, body_d=0.3, leg_x=0.1, leg_th=0.08,
                      head_up=0.22, head_len=0.25, tail_len=0.4,
                      col=dict(body="wolf_fur", legs="wolf_fur", paws="wolf_dark")))
    J = c.J
    hy, hz = -J["L"] * 0.5, J["hz"] + J["hu"]
    c.box((0.32, 0.3, 0.34), (0, hy + 0.12, J["hz"] + 0.07), "wolf_fur", "body")      # chest
    c.box((0.24, 0.32, 0.12), (0, hy + 0.13, J["hz"] - 0.1), "wolf_light", "body")    # throat/belly
    c.box((0.12, 0.6, 0.05), (0, 0.02, J["hz"] + 0.21), "wolf_dark", "body")          # back stripe
    c.box((0.22, 0.24, 0.21), (0, hy - 0.08, hz), "wolf_fur", "head", taper=(0.9, 0.85))
    c.box((0.12, 0.2, 0.1), (0, hy - 0.27, hz - 0.04), "wolf_fur", "head", taper=(0.85, 1.0))
    c.box((0.11, 0.18, 0.04), (0, hy - 0.26, hz - 0.09), "wolf_light", "head")
    c.box((0.05, 0.03, 0.04), (0, hy - 0.375, hz - 0.01), "black", "head")
    c.sym(c.cone, 0.05, 0.0, 0.13, loc=(0.07, hy - 0.05, hz + 0.15), bone="head", rot=(-8, 12, 0),
          color="wolf_dark", segs=4)
    c.sym(c.box, (0.035, 0.02, 0.025), loc=(0.055, hy - 0.2, hz + 0.04), bone="head", color="eye_yellow")
    ty = J["L"] * 0.5
    c.box((0.1, 0.4, 0.1), (0, ty + 0.2, J["hz"] + 0.02), "wolf_fur", "tail", rot=(-12, 0, 0),
          taper=(0.6, 0.6))
    c.box((0.07, 0.1, 0.07), (0, ty + 0.42, J["hz"] - 0.02), "wolf_light", "tail", rot=(-12, 0, 0))
    return c


def make_skeleton():
    c = Creature("Skeleton", "biped", 1.75)
    biped(c, dict(hip_h=0.85, hip_w=0.1, leg_th=0.045, torso_h=0.55, torso_w=0.3, torso_d=0.18,
                  shoulder_w=0.2, arm_len=0.66, arm_th=0.04, head_h=0.26, neck=0.05, no_torso=True,
                  hunch=0.05, col=dict(skin="bone", pants="bone")))
    J = c.J
    c.box((0.26, 0.14, 0.1), (0, 0, J["hip"] + 0.02), "bone", "hips", taper=(1.2, 1.0))
    c.box((0.05, 0.05, 0.5), (0, 0.06, J["hip"] + 0.3), "bone", "spine")
    for i in range(4):
        w = 0.32 - i * 0.03
        c.box((w, 0.19 - i * 0.01, 0.035), (0, 0, J["sh"] - 0.08 - i * 0.075), "bone", "spine")
    c.box((0.42, 0.06, 0.04), (0, 0.02, J["sh"] - 0.01), "bone", "spine")            # collarbones
    c.sym(c.ico, 0.04, loc=(J["sw"], 0, J["sh"] - 0.02), bone="upperarm.L", color="bone")
    c.sym(c.ico, 0.035, loc=(J["hw"], 0, J["hip"] * 0.5), bone="shin.L", color="bone")
    hz = J["head0"] + 0.13
    c.box((0.2, 0.22, 0.19), (0, 0, hz), "bone", "head", taper=(0.92, 0.92))
    c.box((0.15, 0.14, 0.06), (0, -0.04, hz - 0.12), "bone", "head")
    c.sym(c.box, (0.06, 0.02, 0.055), loc=(0.05, -0.105, hz), bone="head", color="black")
    c.sym(c.box, (0.02, 0.022, 0.02), loc=(0.05, -0.11, hz), bone="head", color="eye_red")
    c.box((0.03, 0.02, 0.04), (0, -0.107, hz - 0.06), "black", "head")
    hx, hzz = -J["sw"], J["hand_z"]
    c.box((0.1, 0.03, 0.03), (hx, -0.05, hzz), "rust", "lowerarm.R")
    c.box((0.02, 0.55, 0.05), (hx, -0.33, hzz + 0.04), "rust", "lowerarm.R", rot=(8, 0, 0))
    return c


def make_zombie():
    c = Creature("Zombie", "biped", 1.75)
    biped(c, dict(hip_h=0.85, hip_w=0.11, leg_th=0.1, torso_h=0.55, torso_w=0.38, torso_d=0.22,
                  shoulder_w=0.24, arm_len=0.64, arm_th=0.08, head_h=0.25, neck=0.04, hunch=0.22,
                  arm_fwd=1.45,
                  col=dict(skin="zombie_skin", shirt="zombie_shirt", belt="leather_dark",
                           pants="cloth_brown", feet="zombie_skin", arms="zombie_shirt")))
    J = c.J
    c.box((0.16, 0.03, 0.12), (0.06, -J["td"] / 2 - 0.005, J["hip"] + 0.22), "zombie_skin", "spine")
    c.box((0.07, 0.03, 0.05), (0.08, -J["td"] / 2 - 0.012, J["hip"] + 0.23), "wound", "spine")
    hz = J["head0"] + 0.12
    c.box((0.22, 0.24, 0.24), (0, 0, hz), "zombie_skin", "head", taper=(0.9, 0.9), rot=(0, 8, 0))
    c.sym(c.box, (0.05, 0.02, 0.035), loc=(0.055, -0.12, hz + 0.03), bone="head", color="white")
    c.box((0.1, 0.02, 0.06), (0, -0.12, hz - 0.07), "mouth", "head")
    c.box((0.08, 0.1, 0.03), (-0.05, 0.02, hz + 0.12), "black", "head")             # hair patch
    return c


def make_orc():
    c = Creature("Orc", "biped", 1.95)
    biped(c, dict(hip_h=0.9, hip_w=0.13, leg_th=0.14, torso_h=0.62, torso_w=0.52, torso_d=0.32,
                  shoulder_w=0.34, arm_len=0.7, arm_th=0.12, head_h=0.3, neck=0.02, taper=1.15,
                  hunch=0.12,
                  col=dict(skin="orc_skin", shirt="leather_dark", belt="leather", pants="cloth_brown",
                           feet="leather_dark")))
    J = c.J
    c.sym(c.box, (0.2, 0.26, 0.12), loc=(J["sw"], 0, J["sh"] + 0.02), bone="upperarm.L", color="steel_dark",
          taper=(0.7, 0.8))
    hz = J["head0"] + 0.15
    c.box((0.28, 0.28, 0.27), (0, -0.02, hz), "orc_skin", "head", taper=(0.88, 0.88))
    c.box((0.3, 0.2, 0.1), (0, -0.07, hz - 0.12), "orc_skin", "head")
    c.sym(c.cone, 0.025, 0.0, 0.1, loc=(0.085, -0.17, hz - 0.08), bone="head", color="tusk", segs=4)
    c.box((0.24, 0.04, 0.04), (0, -0.165, hz + 0.06), "orc_skin", "head")             # brow
    c.sym(c.box, (0.05, 0.02, 0.03), loc=(0.06, -0.155, hz + 0.02), bone="head", color="eye_red")
    c.box((0.06, 0.2, 0.08), (0, 0.08, hz + 0.16), "black", "head")                   # topknot
    hx, hzz = -J["sw"], J["hand_z"]
    c.box((0.045, 1.0, 0.045), (hx, -0.35, hzz + 0.06), "wood", "lowerarm.R", rot=(6, 0, 0))
    c.box((0.03, 0.18, 0.36), (hx, -0.78, hzz + 0.2), "steel", "lowerarm.R", rot=(6, 0, 0), taper=(1, 1.5))
    return c


def make_hobgoblin():
    c = Creature("Hobgoblin", "biped", 1.8)
    biped(c, dict(hip_h=0.85, hip_w=0.11, leg_th=0.11, torso_h=0.56, torso_w=0.42, torso_d=0.26,
                  shoulder_w=0.28, arm_len=0.65, arm_th=0.09, head_h=0.27, neck=0.03, taper=1.08,
                  col=dict(skin="hob_skin", shirt="hob_red", belt="leather_dark", pants="leather_dark",
                           feet="black", arms="hob_red")))
    J = c.J
    c.box((J["tw"] * 0.8, 0.04, J["th"] * 0.5), (0, -J["td"] / 2 - 0.01, J["hip"] + J["th"] * 0.62),
          "steel", "spine", taper=(1.1, 1))
    c.sym(c.box, (0.16, 0.2, 0.08), loc=(J["sw"], 0, J["sh"] + 0.02), bone="upperarm.L", color="steel",
          taper=(0.7, 0.8))
    hz = J["head0"] + 0.13
    c.box((0.24, 0.25, 0.24), (0, 0, hz), "hob_skin", "head", taper=(0.9, 0.9))
    c.box((0.27, 0.28, 0.09), (0, 0.01, hz + 0.12), "steel", "head", taper=(0.8, 0.8))
    c.box((0.04, 0.24, 0.06), (0, 0.01, hz + 0.19), "hob_red", "head")
    c.sym(c.cone, 0.04, 0.0, 0.14, loc=(0.15, 0.02, hz + 0.01), bone="head", rot=(0, 75, 0),
          color="hob_skin", segs=4, scale=(1, 0.5, 1))
    c.sym(c.box, (0.05, 0.02, 0.03), loc=(0.055, -0.125, hz + 0.02), bone="head", color="eye_yellow")
    c.cone(0.025, 0.0, 0.06, (0, -0.14, hz - 0.03), "hob_skin", "head", rot=(100, 0, 0), segs=4)
    hx, hzz = -J["sw"], J["hand_z"]
    c.box((0.13, 0.03, 0.03), (hx, -0.06, hzz), "steel_dark", "lowerarm.R")
    c.box((0.025, 0.7, 0.05), (hx, -0.42, hzz + 0.05), "steel", "lowerarm.R", rot=(7, 0, 0))
    c.box((0.035, 0.34, 0.5), (J["sw"] + 0.07, -0.02, hzz + 0.16), "hob_red", "lowerarm.L", taper=(1, 1.15))
    c.box((0.04, 0.1, 0.1), (J["sw"] + 0.09, -0.02, hzz + 0.18), "steel", "lowerarm.L")
    return c


def make_gnoll():
    c = Creature("Gnoll", "biped", 2.1)
    biped(c, dict(hip_h=1.0, hip_w=0.12, leg_th=0.12, torso_h=0.66, torso_w=0.44, torso_d=0.32,
                  shoulder_w=0.3, arm_len=0.78, arm_th=0.1, head_h=0.3, neck=0.06, taper=1.1, hunch=0.32,
                  col=dict(skin="gnoll_fur", shirt="gnoll_fur", belt="leather_dark", pants="gnoll_fur",
                           feet="gnoll_spot")))
    J = c.J
    for (x, y, z) in ((0.12, -1, 0.3), (-0.1, -1, 0.45), (0.05, -1, 0.55), (-0.14, 1, 0.38), (0.1, 1, 0.52)):
        c.box((0.07, 0.03, 0.06), (x, y * (J["td"] / 2 + 0.005), J["hip"] + z), "gnoll_spot", "spine")
    c.box((0.06, J["td"] * 1.04, J["th"] * 0.74), (0.05, 0, J["hip"] + J["th"] * 0.6), "leather", "spine",
          rot=(0, -28, 0))
    c.box((J["tw"] * 0.98, J["td"] * 0.5, 0.25), (0, -0.05, J["hip"] - 0.08), "leather_dark", "hips")
    c.box((0.1, 0.24, 0.32), (0, 0.15, J["sh"] - 0.05), "gnoll_spot", "spine")         # mane
    hz = J["head0"] + 0.13
    c.box((0.24, 0.26, 0.24), (0, 0, hz), "gnoll_fur", "head", taper=(0.9, 0.85))
    c.box((0.14, 0.28, 0.13), (0, -0.24, hz - 0.04), "gnoll_fur", "head", taper=(0.8, 1.0))
    c.box((0.13, 0.25, 0.03), (0, -0.23, hz - 0.11), "gnoll_spot", "head")
    c.box((0.06, 0.03, 0.05), (0, -0.385, hz - 0.01), "black", "head")
    c.box((0.08, 0.18, 0.2), (0, 0.1, hz + 0.12), "gnoll_spot", "head")                 # head mane
    c.sym(c.cone, 0.055, 0.02, 0.12, loc=(0.09, 0.03, hz + 0.16), bone="head", color="gnoll_spot", segs=5)
    c.sym(c.box, (0.045, 0.02, 0.03), loc=(0.06, -0.135, hz + 0.04), bone="head", color="eye_yellow")
    hx, hzz = -J["sw"], J["hand_z"]
    c.box((0.03, 1.5, 0.03), (hx, -0.35, hzz), "wood", "lowerarm.R")
    c.cone(0.04, 0.0, 0.18, (hx, -1.18, hzz), "steel", "lowerarm.R", rot=(90, 0, 0), segs=4)
    return c


def make_bugbear():
    c = Creature("Bugbear", "biped", 2.15)
    biped(c, dict(hip_h=1.0, hip_w=0.13, leg_th=0.14, torso_h=0.66, torso_w=0.5, torso_d=0.36,
                  shoulder_w=0.33, arm_len=0.9, arm_th=0.12, head_h=0.32, neck=0.02, taper=1.05, hunch=0.18,
                  col=dict(skin="bug_fur", shirt="leather_dark", belt="leather", pants="bug_fur",
                           feet="bug_fur", hands="bug_face")))
    J = c.J
    c.box((J["tw"] * 0.5, 0.03, J["th"] * 0.6), (0, -J["td"] / 2 - 0.003, J["hip"] + J["th"] * 0.58),
          "bug_fur", "spine")
    hz = J["head0"] + 0.16
    c.box((0.32, 0.3, 0.3), (0, 0, hz), "bug_fur", "head", taper=(0.88, 0.88))
    c.box((0.17, 0.12, 0.12), (0, -0.19, hz - 0.06), "bug_face", "head")
    c.box((0.08, 0.04, 0.05), (0, -0.255, hz - 0.03), "black", "head")
    c.sym(c.ico, 0.065, loc=(0.15, 0.02, hz + 0.15), bone="head", color="bug_fur", scale=(1, 0.5, 1))
    c.sym(c.box, (0.05, 0.02, 0.03), loc=(0.07, -0.15, hz + 0.05), bone="head", color="eye_yellow")
    c.box((0.26, 0.04, 0.04), (0, -0.155, hz + 0.09), "wolf_dark", "head")
    hx, hzz = -J["sw"], J["hand_z"]
    c.box((0.045, 0.7, 0.045), (hx, -0.27, hzz + 0.03), "wood_dark", "lowerarm.R", rot=(6, 0, 0))
    ball = (hx, -0.66, hzz + 0.07)
    c.ico(0.1, ball, "steel_dark", "lowerarm.R")
    for rot in ((0, 0, 0), (180, 0, 0), (0, 90, 0), (0, -90, 0), (90, 0, 0)):
        v = Euler([math.radians(a) for a in rot]).to_matrix() @ Vector((0, 0, 0.13))
        c.cone(0.03, 0.0, 0.08, (ball[0] + v.x, ball[1] + v.y, ball[2] + v.z), "steel", "lowerarm.R",
               rot=rot, segs=4)
    return c


def make_ogre():
    c = Creature("Ogre", "biped", 3.0)
    biped(c, dict(hip_h=1.2, hip_w=0.22, leg_th=0.26, torso_h=1.05, torso_w=0.9, torso_d=0.66,
                  shoulder_w=0.56, arm_len=1.15, arm_th=0.22, head_h=0.42, neck=-0.08, taper=1.0,
                  hunch=0.15,
                  col=dict(skin="ogre_skin", shirt="ogre_skin", belt="hide", pants="ogre_skin",
                           feet="ogre_skin")))
    J = c.J
    c.ico(0.42, (0, -0.16, J["hip"] + 0.4), "ogre_skin", "spine", scale=(1.0, 0.7, 0.85), subdiv=2)      # belly
    c.box((J["tw"] * 1.02, J["td"] * 1.05, 0.12), (0, -0.04, J["hip"] + 0.1), "rope", "hips")
    c.box((0.4, 0.06, 0.45), (0, -J["td"] / 2 - 0.08, J["hip"] - 0.12), "hide", "hips", taper=(1.3, 1))
    c.sym(c.ico, 0.19, loc=(J["sw"], 0, J["sh"] - 0.04), bone="upperarm.L", color="ogre_skin", subdiv=2)
    hz = J["head0"] + 0.19
    c.box((0.4, 0.38, 0.38), (0, -0.12, hz), "ogre_skin", "head", taper=(0.85, 0.85))
    c.box((0.42, 0.24, 0.14), (0, -0.2, hz - 0.17), "ogre_skin", "head")
    c.sym(c.cone, 0.035, 0.0, 0.1, loc=(0.12, -0.31, hz - 0.1), bone="head", color="tusk", segs=4)
    c.box((0.34, 0.05, 0.06), (0, -0.305, hz + 0.08), "ogre_skin", "head")
    c.sym(c.box, (0.05, 0.02, 0.03), loc=(0.08, -0.31, hz + 0.03), bone="head", color="black")
    c.cone(0.04, 0.0, 0.1, (0, -0.33, hz - 0.01), "ogre_skin", "head", rot=(100, 0, 0), segs=4)
    hx, hzz = -J["sw"], J["hand_z"]
    c.box((0.12, 0.12, 1.4), (hx, -0.65, hzz + 0.1), "wood", "lowerarm.R", rot=(82, 0, 0), taper=(2.2, 2.2))
    return c


MONSTERS = {
    "Goblin": make_goblin, "Kobold": make_kobold, "GiantRat": make_giant_rat, "Wolf": make_wolf,
    "Skeleton": make_skeleton, "Zombie": make_zombie, "Orc": make_orc, "Hobgoblin": make_hobgoblin,
    "Gnoll": make_gnoll, "Bugbear": make_bugbear, "Ogre": make_ogre,
}


# ---------------------------------------------------------------- rig + anim
def build_objects(c):
    me = bpy.data.meshes.new(c.name + "_Mesh")
    c.bm.to_mesh(me)
    c.bm.free()
    for p in me.polygons:
        p.use_smooth = False
    me.materials.append(palette_material())
    mesh_obj = bpy.data.objects.new(c.name + "_Mesh", me)

    arm_data = bpy.data.armatures.new(c.name + "_Rig")
    arm = bpy.data.objects.new(c.name, arm_data)
    bpy.context.scene.collection.objects.link(arm)
    bpy.context.scene.collection.objects.link(mesh_obj)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="EDIT")
    eb = {}
    for name, h, t, parent in c.bones:
        b = arm_data.edit_bones.new(name)
        b.head, b.tail, b.roll = h, t, 0.0
        if parent:
            b.parent = eb[parent]
        eb[name] = b
    bpy.ops.object.mode_set(mode="OBJECT")

    for name, *_ in c.bones:
        mesh_obj.vertex_groups.new(name=name)
    mesh_obj.parent = arm
    mod = mesh_obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm
    return arm, mesh_obj


def calibrate(arm):
    signs = {}
    pbs = arm.pose.bones
    for pb in pbs:
        pb.rotation_mode = "XYZ"
    for pb in pbs:
        b = pb.bone
        d = (b.tail_local - b.head_local).normalized()
        want_x = Vector((0, -1, 0)) if abs(d.z) > 0.7 else Vector((0, 0, 1))
        s = []
        for axis, want in ((0, want_x), (2, Vector((1, 0, 0)))):
            pb.rotation_euler = (0, 0, 0)
            pb.rotation_euler[axis] = 0.3
            bpy.context.view_layer.update()
            delta = pb.tail - b.tail_local
            dot = delta.dot(want)
            s.append(1.0 if dot >= 0 else -1.0)
        pb.rotation_euler = (0, 0, 0)
        signs[pb.name] = s
    bpy.context.view_layer.update()
    return signs


def seg(t, a, b):
    x = min(1.0, max(0.0, (t - a) / (b - a)))
    return x * x * (3 - 2 * x)


def ease_in(x):
    return x * x


def biped_pose(clip, t, A, H):
    S, C = math.sin, math.cos
    ph = 2 * math.pi * t
    hunch, af = A["hunch"], A["arm_fwd"]
    la = 0.1 if af > 0.5 else 0.3
    P = {"spine": dict(p=hunch), "head": dict(p=-hunch * 0.6),
         "upperarm.L": dict(p=af, r=0.05), "upperarm.R": dict(p=af, r=-0.05),
         "lowerarm.L": dict(p=la), "lowerarm.R": dict(p=la)}
    if clip == "Idle":
        P["spine"]["p"] += 0.03 * S(ph)
        P["head"]["p"] += 0.05 * S(ph + 1.0)
        P["head"]["y"] = 0.08 * S(ph * 0.5)
        P["upperarm.L"]["p"] += 0.05 * S(ph)
        P["upperarm.R"]["p"] -= 0.05 * S(ph)
        P["hips"] = dict(ly=0.006 * H * S(2 * ph))
    elif clip == "Walk":
        sw = 0.5
        P["thigh.L"] = dict(p=sw * S(ph))
        P["thigh.R"] = dict(p=-sw * S(ph))
        P["shin.L"] = dict(p=-0.8 * max(0.0, C(ph)))
        P["shin.R"] = dict(p=-0.8 * max(0.0, -C(ph)))
        arm = 0.08 if af > 0.5 else 0.4
        P["upperarm.L"]["p"] -= arm * S(ph)
        P["upperarm.R"]["p"] += arm * S(ph)
        P["hips"] = dict(ly=0.02 * H * C(2 * ph), y=0.1 * S(ph))
        P["spine"]["p"] += 0.08
        P["spine"]["y"] = -0.12 * S(ph)
        P["head"]["p"] -= 0.05
    elif clip == "Attack":
        w, s, r = seg(t, 0.0, 0.35), seg(t, 0.35, 0.5), seg(t, 0.62, 1.0)
        P["upperarm.R"]["p"] = af + (2.6 - af) * w + (0.25 - 2.6) * s + (af - 0.25) * r
        P["lowerarm.R"]["p"] = la + 0.4 * w - 0.6 * s + (0.2) * r
        P["upperarm.L"]["p"] = af + 0.4 * w - 0.6 * s + 0.2 * r
        P["spine"]["p"] = hunch - 0.2 * w + 0.55 * s - 0.35 * r
        P["spine"]["y"] = 0.25 * w - 0.45 * s + 0.2 * r
        P["thigh.R"] = dict(p=-0.25 * s + 0.25 * r)
        P["thigh.L"] = dict(p=0.35 * s - 0.35 * r)
    elif clip == "Death":
        f = seg(t, 0.0, 0.55)
        fall = ease_in(f)
        bounce = math.sin(math.pi * seg(t, 0.55, 0.8))
        P["root"] = dict(p=-1.5 * fall + 0.07 * bounce)
        P["shin.L"] = dict(p=-0.6 * seg(t, 0, 0.3) + 0.5 * f)
        P["shin.R"] = dict(p=-0.4 * seg(t, 0, 0.3) + 0.3 * f)
        P["thigh.L"] = dict(p=0.4 * seg(t, 0, 0.3) - 0.3 * f)
        P["upperarm.L"] = dict(p=1.4 * f, r=0.5 * f)
        P["upperarm.R"] = dict(p=1.1 * f, r=-0.6 * f)
        P["head"] = dict(p=0.4 * seg(t, 0, 0.3) - 0.6 * f, r=0.4 * f)
        P["spine"] = dict(p=hunch * (1 - f))
    return P


def quad_pose(clip, t, A, H):
    S, C = math.sin, math.cos
    ph = 2 * math.pi * t
    P = {}
    if clip == "Idle":
        P["body"] = dict(p=0.015 * S(ph))
        P["head"] = dict(p=0.06 * S(ph + 1.0), r=0.12 * S(ph * 0.5))
        P["tail"] = dict(p=-0.1, r=0.25 * S(2 * ph))
        P["root"] = dict(ly=0.008 * H * S(2 * ph))
    elif clip == "Walk":
        a = 0.45
        for leg, k in (("frontleg.L", 1), ("backleg.R", 1), ("frontleg.R", -1), ("backleg.L", -1)):
            P[leg] = dict(p=a * k * S(ph))
            shin = leg.replace("leg", "shin")
            P[shin] = dict(p=-0.7 * max(0.0, k * C(ph)))
        P["root"] = dict(ly=0.025 * H * C(2 * ph))
        P["head"] = dict(p=-0.06 * C(2 * ph))
        P["tail"] = dict(p=-0.05, r=0.3 * S(ph))
    elif clip == "Attack":
        w, s, r = seg(t, 0.0, 0.35), seg(t, 0.35, 0.5), seg(t, 0.62, 1.0)
        P["head"] = dict(p=0.35 * w - 0.75 * s + 0.4 * r)
        P["body"] = dict(p=0.15 * w - 0.3 * s + 0.15 * r)
        for side in ("L", "R"):
            P["frontleg." + side] = dict(p=0.35 * w - 0.6 * s + 0.25 * r)
            P["backleg." + side] = dict(p=-0.2 * w + 0.3 * s - 0.1 * r)
        P["tail"] = dict(p=0.3 * w - 0.3 * r)
    elif clip == "Death":
        f = ease_in(seg(t, 0.0, 0.5))
        bounce = math.sin(math.pi * seg(t, 0.5, 0.75))
        P["root"] = dict(r=1.5 * f - 0.07 * bounce)
        P["head"] = dict(p=0.25 * seg(t, 0, 0.25) - 0.5 * f)
        for side in ("L", "R"):
            P["frontleg." + side] = dict(p=0.5 * f)
            P["backleg." + side] = dict(p=-0.5 * f)
        P["tail"] = dict(p=-0.3 * f)
    return P


CLIPS = [("Idle", 60, True), ("Walk", 24, True), ("Attack", 24, False), ("Death", 36, False)]


def apply_pose(arm, signs, P):
    for pb in arm.pose.bones:
        d = P.get(pb.name, {})
        sx, sz = signs[pb.name]
        pb.rotation_euler = (sx * d.get("p", 0.0), d.get("y", 0.0), sz * d.get("r", 0.0))
        pb.location = (0.0, d.get("ly", 0.0), 0.0)


def build_animations(c, arm, signs):
    pose_fn = biped_pose if c.kind == "biped" else quad_pose
    ad = arm.animation_data_create()
    for clip, length, loop in CLIPS:
        if c.kind == "quad" and clip == "Walk":
            length = 20
        act = bpy.data.actions.new(c.name + "_" + clip)
        ad.action = act
        frames = list(range(0, length + 1, 2))
        if frames[-1] != length:
            frames.append(length)
        for f in frames:
            apply_pose(arm, signs, pose_fn(clip, f / length, c.anim, c.height))
            for pb in arm.pose.bones:
                pb.keyframe_insert("rotation_euler", frame=f + 1)
                pb.keyframe_insert("location", frame=f + 1)
        ad.action = None
        track = ad.nla_tracks.new()
        track.name = clip
        track.strips.new(clip, 1, act)
    apply_pose(arm, signs, {})


def solo_track(arm, name):
    for tr in arm.animation_data.nla_tracks:
        tr.mute = (name is not None and tr.name != name)


# ---------------------------------------------------------------- export / preview
def export_fbx(arm, mesh_obj):
    solo_track(arm, None)  # all tracks live so every strip becomes a take
    bpy.ops.object.select_all(action="DESELECT")
    arm.select_set(True)
    mesh_obj.select_set(True)
    bpy.context.view_layer.objects.active = arm
    path = os.path.join(OUT_DIR, arm.name + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"ARMATURE", "MESH"},
        apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
        mesh_smooth_type="FACE", use_armature_deform_only=True, add_leaf_bones=False,
        bake_anim=True, bake_anim_use_nla_strips=True, bake_anim_use_all_actions=False,
        bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
        path_mode="STRIP", embed_textures=False)
    solo_track(arm, "Idle")
    return path


def setup_preview_scene():
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_WORKBENCH"
    sc.display.shading.light = "STUDIO"
    sc.display.shading.color_type = "TEXTURE"
    sc.display.shading.show_cavity = True
    sc.display.shading.show_shadows = True
    sc.render.film_transparent = False
    sc.render.resolution_x, sc.render.resolution_y = 640, 640
    sc.render.fps = 30
    w = sc.world or bpy.data.worlds.new("World")
    sc.world = w
    cam = bpy.data.objects.get("PreviewCam")
    if not cam:
        cam = bpy.data.objects.new("PreviewCam", bpy.data.cameras.new("PreviewCam"))
        sc.collection.objects.link(cam)
    sc.camera = cam
    ground = bpy.data.objects.get("Ground")
    if not ground:
        bm = bmesh.new()
        bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=50)
        me = bpy.data.meshes.new("Ground")
        bm.to_mesh(me)
        ground = bpy.data.objects.new("Ground", me)
        sc.collection.objects.link(ground)
    return cam


def frame_camera(cam, center_x, height, width=None):
    width = width or height
    span = max(height, width * 0.8)
    target = Vector((center_x, 0, height * 0.48))
    loc = target + Vector((span * 1.15, -span * 2.1, span * 0.7))
    cam.location = loc
    cam.rotation_euler = (target - loc).to_track_quat("-Z", "Y").to_euler()
    cam.data.lens = 50


def render(path, frame=1):
    sc = bpy.context.scene
    sc.frame_set(frame)
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    preview_dir = None
    if "--preview" in argv:
        i = argv.index("--preview")
        preview_dir = argv[i + 1]
        argv = argv[:i] + argv[i + 2:]
    names = argv or list(MONSTERS.keys())

    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(OUT_DIR, exist_ok=True)
    ensure_palette_image()
    cam = setup_preview_scene()
    report = {}
    built = []
    x_cursor = 0.0
    for n in names:
        c = MONSTERS[n]()
        arm, mesh_obj = build_objects(c)
        signs = calibrate(arm)
        build_animations(c, arm, signs)
        path = export_fbx(arm, mesh_obj)
        report[n] = dict(fbx=path, tris=sum(len(p.vertices) - 2 for p in mesh_obj.data.polygons),
                         bones=len(arm.data.bones))
        if preview_dir:
            for o in built:
                o[0].hide_render = o[1].hide_render = True
            frame_camera(cam, 0.0, c.height)
            render(os.path.join(preview_dir, n + "_idle.png"), 1)
            solo_track(arm, "Attack")
            render(os.path.join(preview_dir, n + "_attack.png"), 15)
            solo_track(arm, "Idle")
        width = c.height * (1.2 if c.kind == "quad" else 0.8)
        x_cursor += width * 0.5
        arm.location.x = x_cursor
        x_cursor += width * 0.5 + 0.4
        built.append((arm, mesh_obj))
    if preview_dir and len(built) > 1:
        for a, m in built:
            a.hide_render = m.hide_render = False
        tallest = max(MONSTERS_HEIGHT.get(a.name, 2) for a, _ in built)
        cam.data.type = "ORTHO"
        cam.data.ortho_scale = x_cursor + 0.4
        rot = Euler((math.radians(78), 0, math.radians(12)))
        fwd = rot.to_matrix() @ Vector((0, 0, -1))
        cam.location = Vector((x_cursor / 2, 0, tallest * 0.45)) - fwd * 30
        cam.rotation_euler = rot
        sc = bpy.context.scene
        sc.render.resolution_x, sc.render.resolution_y = 1800, int(1800 * tallest * 1.1 / (x_cursor + 0.4)) + 40
        render(os.path.join(preview_dir, "lineup.png"), 1)
    blend_dir = os.path.join(HERE, "blend")
    os.makedirs(blend_dir, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(blend_dir, "Monsters.blend"))
    print("MONSTER_REPORT", report)


MONSTERS_HEIGHT = {"Goblin": 1.05, "Kobold": 0.85, "GiantRat": 0.35, "Wolf": 0.85, "Skeleton": 1.75,
                   "Zombie": 1.75, "Orc": 1.95, "Hobgoblin": 1.8, "Gnoll": 2.1, "Bugbear": 2.15, "Ogre": 3.0}

if __name__ == "__main__":
    main()
