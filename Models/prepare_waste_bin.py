"""Run with: blender --background --factory-startup --python Models/prepare_waste_bin.py [-- preview_dir]

2026-11-18 使用者要求：Phase6 的毒性廢棄物垃圾桶（場景 trashCan，原本是附輪子的大型垃圾車）改成腳踏式醫療桶的樣子
（參考圖：80 L 黃色醫療桶，長 47.5 × 寬 41.5 × 高 68.5 cm），顏色改紅色。
用程式建模（不用外部模型檔）→ Optimized/CytotoxicWasteBin.glb（Tools/Ace/Install Cytotoxic Waste Bin 使用）

  - Body：上寬下窄的圓角方桶（底 39.7×34.7、頂 44×38.5 cm，壁厚 7 mm，有內壁與內底，開蓋時看得到桶內），
          頂緣外翻的桶唇、後方鉸鏈軸、前方下緣踏板、正面白色標籤底板（文字在 Unity 用 TextMeshPro 加）
  - Lid：桶蓋，原點在鉸鏈軸上，Unity 只要繞左右軸轉就能開蓋
  - 材質：BinRed（桶身、桶蓋）、BinPedal（踏板）、BinHinge（鉸鏈）、BinLabel（標籤），安裝時換成 URP Lit
  - 座標：Blender -Y 是正面（踏板、標籤那面），匯入 Unity 後是模型 +Z；原點在桶底中心
"""
import math
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "Chemotherapy_MR/Assets/Ace/Models/Optimized/CytotoxicWasteBin.glb"
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
PREVIEW_DIR = Path(ARGS[0]) if ARGS else None

SEG = 8                      # 每個圓角的分段
WALL = 0.007                 # 壁厚
BOTTOM_Z, TAPER_TOP_Z = 0.010, 0.598
BOTTOM_WD, TOP_WD = (0.397, 0.347), (0.440, 0.385)
HINGE = Vector((0.0, 0.207, 0.645))   # 鉸鏈軸心（桶蓋轉軸）

LABEL_CENTER_Z, LABEL_SIZE = 0.430, (0.200, 0.140)

COLORS = {  # sRGB；Unity 安裝時另建 URP Lit 材質，這裡只給預覽與匯入預設
    "BinRed": (0.78, 0.09, 0.09),
    "BinPedal": (0.60, 0.07, 0.07),
    "BinHinge": (0.42, 0.06, 0.06),
    "BinLabel": (0.94, 0.94, 0.92),
}


def srgb_to_linear(c):
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)


def material(name):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*srgb_to_linear(COLORS[name]), 1.0)
    bsdf.inputs["Roughness"].default_value = 0.6 if name == "BinLabel" else 0.4
    return mat


def rrect(w, d, r, z, seg=SEG):
    """圓角矩形一圈（逆時針，從 +X+Y 角開始），每圈點數相同，才能逐圈連起來。"""
    hw, hd = w / 2, d / 2
    r = min(r, hw, hd)
    pts = []
    for cx, cy, a0 in ((hw - r, hd - r, 0), (-hw + r, hd - r, 90), (-hw + r, -hd + r, 180), (hw - r, -hd + r, 270)):
        for i in range(seg + 1):
            a = math.radians(a0 + 90 * i / seg)
            pts.append(Vector((cx + r * math.cos(a), cy + r * math.sin(a), z)))
    return pts


def loft(bm, loops, mat_index=0, cap_first=True, cap_last=True):
    """逐圈相連成封閉殼；頭尾兩圈補面。法線最後統一重算。"""
    rings = [[bm.verts.new(p) for p in loop] for loop in loops]
    n = len(rings[0])
    for a, b in zip(rings, rings[1:]):
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((a[i], a[j], b[j], b[i])).material_index = mat_index
    if cap_first:
        bm.faces.new(rings[0]).material_index = mat_index
    if cap_last:
        bm.faces.new(rings[-1]).material_index = mat_index


def outer_wd(z):
    t = (z - BOTTOM_Z) / (TAPER_TOP_Z - BOTTOM_Z)
    return tuple(b + (t_ - b) * t for b, t_ in zip(BOTTOM_WD, TOP_WD))


def body_loops():
    loops = [rrect(0.383, 0.333, 0.026, 0.0)]
    for z in (BOTTOM_Z, 0.30, TAPER_TOP_Z):
        w, d = outer_wd(z)
        loops.append(rrect(w, d, 0.032 + 0.006 * (z - BOTTOM_Z) / (TAPER_TOP_Z - BOTTOM_Z), z))
    # 桶唇：外翻、圓頂，再折進內壁
    loops += [rrect(0.452, 0.397, 0.042, 0.606), rrect(0.454, 0.399, 0.042, 0.630),
              rrect(0.446, 0.391, 0.040, 0.636), rrect(0.428, 0.373, 0.034, 0.636),
              rrect(0.424, 0.369, 0.033, 0.628)]
    for z in (TAPER_TOP_Z, 0.30, 0.020):
        w, d = outer_wd(z)
        loops.append(rrect(w - 2 * WALL, d - 2 * WALL, 0.031 - 0.005 * (TAPER_TOP_Z - z) / TAPER_TOP_Z, z))
    loops.append(rrect(0.370, 0.320, 0.022, 0.013))
    return loops


def lid_loops():
    outer = [rrect(0.470, 0.400, 0.046, 0.620), rrect(0.474, 0.404, 0.048, 0.660),
             rrect(0.470, 0.400, 0.046, 0.668), rrect(0.452, 0.382, 0.040, 0.676),
             rrect(0.410, 0.340, 0.035, 0.682), rrect(0.330, 0.260, 0.030, 0.685)]
    inner = [rrect(0.462, 0.392, 0.042, 0.620), rrect(0.460, 0.390, 0.041, 0.640),
             rrect(0.440, 0.370, 0.036, 0.642)]
    return outer[::-1] + inner


def box(bm, center, size, mat_index, bevel=0.0):
    geom = bmesh.ops.create_cube(bm, size=1.0)
    verts = geom["verts"]
    bmesh.ops.scale(bm, vec=Vector(size), verts=verts)
    bmesh.ops.translate(bm, vec=Vector(center), verts=verts)
    faces = list({f for v in verts for f in v.link_faces})
    for f in faces:
        f.material_index = mat_index
    if bevel > 0:
        edges = list({e for v in verts for e in v.link_edges})
        result = bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=2, affect="EDGES", profile=0.5)
        for f in result["faces"]:
            f.material_index = mat_index


def finish(name, bm, mats, origin=Vector()):
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.translate(bm, vec=-origin, verts=bm.verts)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for m in mats:
        mesh.materials.append(m)
    mesh.shade_smooth()
    mesh.set_sharp_from_angle(angle=math.radians(40))
    obj = bpy.data.objects.new(name, mesh)
    obj.location = origin
    bpy.context.scene.collection.objects.link(obj)
    return obj


bpy.ops.wm.read_factory_settings(use_empty=True)
mats = {name: material(name) for name in COLORS}
RED, PEDAL, HINGE_M, LABEL = 0, 1, 2, 3

# ── 桶身 ──
bm = bmesh.new()
loft(bm, body_loops(), RED)

# 鉸鏈軸（桶蓋後方左右走向的圓柱）
geom = bmesh.ops.create_cone(bm, cap_ends=True, segments=16, radius1=0.009, radius2=0.009, depth=0.30)
bmesh.ops.rotate(bm, cent=Vector(), matrix=Matrix.Rotation(math.pi / 2, 3, "Y"), verts=geom["verts"])
bmesh.ops.translate(bm, vec=HINGE, verts=geom["verts"])
for f in {f for v in geom["verts"] for f in v.link_faces}:
    f.material_index = HINGE_M
# 鉸鏈座：兩塊從桶背伸出托住軸
for x in (-0.12, 0.12):
    box(bm, (x, 0.200, 0.630), (0.035, 0.020, 0.030), HINGE_M, bevel=0.003)

# 踏板：前方下緣伸出 5 cm，前緣微微上翹；後段藏進桶底下方的踏板座
front_y = -outer_wd(0.05)[1] / 2
box(bm, (0.0, front_y - 0.022, 0.050), (0.190, 0.056, 0.018), PEDAL, bevel=0.004)
box(bm, (0.0, front_y + 0.010, 0.030), (0.150, 0.030, 0.050), PEDAL, bevel=0.004)

# 標籤底板：貼在正面（斜面）上，厚 1.5 mm
lw, lh = LABEL_SIZE
z = LABEL_CENTER_Z
w, d = outer_wd(z)
slope = math.atan((TOP_WD[1] - BOTTOM_WD[1]) / 2 / (TAPER_TOP_Z - BOTTOM_Z))
# rrect 在 XY 平面、第 4 參數是 Z 偏移；繞 X 轉 90° 後高度朝 +Z、Z 偏移變成 -Y（往外），外表面離桶面 1.5 mm
plate = [rrect(lw, lh, 0.010, 0.0015), rrect(lw, lh, 0.010, -0.0005)]
to_front = (Matrix.Translation((0.0, -d / 2, z)) @ Matrix.Rotation(slope, 4, "X") @ Matrix.Rotation(math.pi / 2, 4, "X"))
plate = [[to_front @ p for p in loop] for loop in plate]
loft(bm, plate, LABEL)
body = finish("Body", bm, [mats["BinRed"], mats["BinPedal"], mats["BinHinge"], mats["BinLabel"]])

# ── 桶蓋（原點在鉸鏈軸上）──
bm = bmesh.new()
loft(bm, lid_loops(), 0)
lid = finish("Lid", bm, [mats["BinRed"]], origin=HINGE)

bpy.context.view_layer.update()
for o in (body, lid):
    o.data.calc_loop_triangles()
    print(f"[bin] {o.name}: tris={len(o.data.loop_triangles)}")
corners = [body.matrix_world @ Vector(c) for c in body.bound_box] + [lid.matrix_world @ Vector(c) for c in lid.bound_box]
mn = Vector(tuple(min(c[i] for c in corners) for i in range(3)))
mx = Vector(tuple(max(c[i] for c in corners) for i in range(3)))
print(f"[bin] size={tuple(round(v, 4) for v in mx - mn)} min={tuple(round(v, 4) for v in mn)}")
print(f"[bin] label center y={-d / 2:.4f} z={z:.3f} slope={math.degrees(slope):.2f} deg")

bpy.ops.export_scene.gltf(filepath=str(OUT), export_format="GLB", use_selection=False, export_apply=True)
print(f"[bin] exported {OUT} ({OUT.stat().st_size / 1e6:.3f} MB)")

if PREVIEW_DIR:
    PREVIEW_DIR.mkdir(parents=True, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 48
    scene.cycles.device = "CPU"
    scene.render.resolution_x, scene.render.resolution_y = 640, 640
    world = bpy.data.worlds.new("W")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.6, 0.62, 0.65, 1)
    scene.world = world
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 3
    sun.rotation_euler = (math.radians(45), 0, math.radians(-35))
    scene.collection.objects.link(sun)
    floor = bpy.data.objects.new("Floor", bpy.data.meshes.new("Floor"))
    fb = bmesh.new()
    bmesh.ops.create_grid(fb, x_segments=1, y_segments=1, size=2.0)
    fb.to_mesh(floor.data)
    fb.free()
    scene.collection.objects.link(floor)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    cam.data.lens = 50
    scene.collection.objects.link(cam)
    scene.camera = cam
    target = Vector((0, 0, 0.36))
    for name, d_, open_deg in (("front", (0.55, -1, 0.45), 0), ("open", (0.45, -1, 0.95), 95)):
        lid.rotation_euler = (math.radians(-open_deg), 0, 0)
        cam.location = target + Vector(d_).normalized() * 1.6
        cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(PREVIEW_DIR / f"bin_{name}.png")
        bpy.ops.render.render(write_still=True)
    lid.rotation_euler = (0, 0, 0)
