"""Run with: blender --background --factory-startup --python Models/prepare_bleach_bottle.py [-- preview_dir]

2026-11-18 使用者提供的漂白錠罐模型轉成 Quest 用的執行期模型（Tools/Ace/Install Bleach Tablet Bottle 使用）：

C:/Users/User/Downloads/漂白錠(瓶子)/漂白錠(瓶子).glb → Optimized/BleachTabletBottle.glb
  - 原檔：瓶身 348 面＋標籤 128 面＋瓶蓋 3,836 面（有防滑紋），單位不是公尺（直徑 1.0、高 2.05）。檔案 44 MB 幾乎都是兩張貼圖：
    8K 法線貼圖整張是平的 (128,128,255)、4K 金屬度／粗糙度貼圖整張同一個值，沒有細節 → 拿掉，改成材質數值（白色亮面塑膠）
  - 標籤貼圖（院內實際標籤：漂白錠 7 顆 2.5 g 泡 500 ml 清水、勿食骷髏標誌）保留，縮到寬 1024；原材質金屬度 1（Unity 會變暗）改 0
  - 標籤半徑只比瓶身大 0.2%（實物約 0.16 mm），Quest 上會和瓶身深度互搶（水瓶曾因此破圖）→ 標籤徑向放大 1.2%（約 0.6 mm）
  - 瓶身＋瓶蓋（同材質）與標籤合成一個網格兩個材質；面數不減（合計約 4,300 面，瓶蓋防滑紋減面會糊掉）
  - 縮成實物大小：高 14.5 cm（直徑約 7.1 cm，和原本的藥罐一樣），原點在底部中心
  - 「漂白錠 勿食」骷髏框原本在 Blender +Y 側偏一邊：由標籤 UV 找出它在瓶身上的方位，轉到 -Y 正中（匯入 Unity 後在模型 +Z 側，安裝時轉向學員）
"""
import math
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix

ROOT = Path(__file__).resolve().parents[1]
SRC = Path("C:/Users/User/Downloads/漂白錠(瓶子)/漂白錠(瓶子).glb")
OUT = ROOT / "Chemotherapy_MR/Assets/Ace/Models/Optimized/BleachTabletBottle.glb"
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
PREVIEW_DIR = Path(ARGS[0]) if ARGS else None

HEIGHT = 0.145
LABEL_OUTSET = 1.012
LABEL_WIDTH = 1024
PLASTIC_SRGB = (0.90, 0.90, 0.89)
PLASTIC_ROUGHNESS = 0.3


def srgb_to_linear(c):
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)


def principled(mat):
    return next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")


def unlink(mat, socket_name):
    bsdf = principled(mat)
    for link in list(bsdf.inputs[socket_name].links):
        mat.node_tree.links.remove(link)


bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(SRC))
meshes = [o for o in bpy.data.objects if o.type == "MESH"]
for o in meshes:
    world = o.matrix_world.copy()
    o.parent = None
    o.data = o.data.copy()
    o.data.transform(world)
    o.matrix_world = Matrix.Identity(4)
for o in list(bpy.data.objects):
    if o.type != "MESH":
        bpy.data.objects.remove(o, do_unlink=True)

label = next(o for o in meshes if any(m and m.name == "材质" for m in o.data.materials))
label.data.transform(Matrix.Diagonal((LABEL_OUTSET, LABEL_OUTSET, 1.0, 1.0)))

# 白色亮面塑膠：拿掉整張同值的粗糙度／金屬度與平的法線貼圖
plastic = bpy.data.materials["Plastic Glossy 001 White"]
plastic.name = "BleachBottlePlastic"
for socket in ("Normal", "Roughness", "Metallic"):
    unlink(plastic, socket)
bsdf = principled(plastic)
bsdf.inputs["Base Color"].default_value = (*srgb_to_linear(PLASTIC_SRGB), 1.0)
bsdf.inputs["Roughness"].default_value = PLASTIC_ROUGHNESS
bsdf.inputs["Metallic"].default_value = 0.0

paper = bpy.data.materials["材质"]
paper.name = "BleachBottleLabel"
unlink(paper, "Metallic")
unlink(paper, "Roughness")
bsdf = principled(paper)
bsdf.inputs["Metallic"].default_value = 0.0
bsdf.inputs["Roughness"].default_value = 0.55
label_image = next(n.image for n in paper.node_tree.nodes if n.type == "TEX_IMAGE")
w, h = label_image.size
if w > LABEL_WIDTH:
    label_image.scale(LABEL_WIDTH, round(h * LABEL_WIDTH / w))
label_image.name = "BleachBottleLabel"

# 用不到的大貼圖（法線、粗糙度）連同節點一起移除，匯出時才不會被打包
for node in list(plastic.node_tree.nodes):
    if node.type in {"TEX_IMAGE", "NORMAL_MAP", "SEPARATE_COLOR", "MATH"}:
        plastic.node_tree.nodes.remove(node)
for img in list(bpy.data.images):
    if img != label_image:
        bpy.data.images.remove(img)

bpy.ops.object.select_all(action="DESELECT")
for o in meshes:
    o.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
bpy.ops.object.join()
bottle = bpy.context.view_layer.objects.active
bottle.name = "BleachBottle"
bottle.data.name = "BleachBottle"

co = np.array([tuple(v.co) for v in bottle.data.vertices])
mn, mx = co.min(0), co.max(0)
center = (mn + mx) / 2
scale = HEIGHT / (mx[2] - mn[2])
bottle.data.transform(Matrix.Diagonal((scale, scale, scale, 1.0)) @ Matrix.Translation((-center[0], -center[1], -mn[2])))

# 「漂白錠 勿食」骷髏框在標籤貼圖的 u 0.37～0.78、v 0.07～0.49：取這塊在瓶身上的平均方位，轉到 -Y 正面
label_index = next(i for i, m in enumerate(bottle.data.materials) if m.name == "BleachBottleLabel")
uv = bottle.data.uv_layers.active.data
points = [bottle.data.vertices[bottle.data.loops[li].vertex_index].co
          for poly in bottle.data.polygons if poly.material_index == label_index
          for li in poly.loop_indices if 0.37 <= uv[li].uv.x <= 0.78 and 0.07 <= uv[li].uv.y <= 0.49]
panel = np.mean([(p.x, p.y) for p in points], axis=0)
panel_angle = math.atan2(panel[1], panel[0])
bottle.data.transform(Matrix.Rotation(-math.pi / 2 - panel_angle, 4, "Z"))
print(f"[bleach] warning panel at {math.degrees(panel_angle):.1f} deg ({len(points)} loops) -> -Y")
co = np.array([tuple(v.co) for v in bottle.data.vertices])
bottle.data.calc_loop_triangles()
print(f"[bleach] tris={len(bottle.data.loop_triangles)} size={np.round(co.max(0) - co.min(0), 4)} "
      f"label={label_image.size[0]}x{label_image.size[1]}")

bpy.ops.export_scene.gltf(filepath=str(OUT), export_format="GLB", use_selection=False,
                          export_image_format="AUTO", export_apply=True)
print(f"[bleach] exported {OUT} ({OUT.stat().st_size / 1e6:.2f} MB)")

if PREVIEW_DIR:
    PREVIEW_DIR.mkdir(parents=True, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 32
    scene.cycles.device = "CPU"
    scene.render.resolution_x, scene.render.resolution_y = 640, 640
    world = bpy.data.worlds.new("W")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.5, 0.52, 0.55, 1)
    scene.world = world
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 3
    sun.rotation_euler = (math.radians(50), 0, math.radians(-30))
    scene.collection.objects.link(sun)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    cam.data.lens = 85
    scene.collection.objects.link(cam)
    scene.camera = cam
    from mathutils import Vector
    target = Vector((0, 0, HEIGHT * 0.5))
    for name, d in (("front", (0, -1, 0.15)), ("left", (-1, -0.3, 0.15))):
        cam.location = target + Vector(d).normalized() * 0.45
        cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(PREVIEW_DIR / f"bleach_{name}.png")
        bpy.ops.render.render(write_still=True)
