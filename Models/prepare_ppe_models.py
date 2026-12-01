"""Run with: blender --background --factory-startup --python Models/prepare_ppe_models.py [-- preview_dir]

2026-11-17 使用者提供的護目鏡、鞋套模型轉成 Quest 用的執行期模型（PPE 穿戴，Tools/Ace/Install PPE Donning Items 使用）：

護目鏡 C:/Users/User/Downloads/safety_glasses/safety_glasses.fbx → Optimized/Goggles.glb
  - 原檔 13.7 萬面、3 張 4K 貼圖；實物大小（寬 15.9 cm），一個網格一個材質
  - 減面到約 9,000 面（6,000 面時鏡片下緣有暗斑），從原始高面數網格烘焙 1K 法線貼圖（減面後大片曲面鏡片的光影會起伏，轉移頂點法線補不回來）
  - 鏡腳往內摺起：打開時深 16 cm，桌上放不下；摺起後寬 14.3 cm、深約 10 cm
  - 原材質顏色貼圖整張接近白色（表示透明塑膠）。這裡輸出淡藍灰亮面、不用貼圖；
    2026-11-18 使用者要求透明一點，Unity 安裝工具改成同色半透明（PpeDonningInstaller.ApplyClear，箱子已移開不會前後重疊）

鞋套 C:/Users/User/Downloads/鞋套 20261112/鞋套 20261112/20261112 (調整白色帶子).glb → Optimized/ShoeCovers.glb
  - 原檔 24 萬面：一雙鞋套（同一網格兩片）＋左右兩圈白色鬆緊帶；比例約實物 3 倍（單隻近 1 m）
  - 縮成實物大小（單隻長 32 cm），桌上再由安裝工具縮成 17 cm（使用者同意比照隔離衣縮小，格位放不下實物大小）
  - 每個網格先合併接縫頂點再依面數比例減面（不合併會沿接縫碎開），合計約 4,000 面；同樣轉移原始法線保留皺褶光影
  - 原點放在底部中心
"""
import math
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

ROOT = Path(__file__).resolve().parents[1]
OUT_DIR = ROOT / "Chemotherapy_MR/Assets/Ace/Models/Optimized"
GOGGLES_SRC = Path("C:/Users/User/Downloads/safety_glasses/safety_glasses.fbx")
SHOE_SRC = Path("C:/Users/User/Downloads/鞋套 20261112/鞋套 20261112/20261112 (調整白色帶子).glb")
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
PREVIEW_DIR = Path(ARGS[0]) if ARGS else None

GOGGLES_TRIS = 9000
SHOE_TRIS = 4000
SHOE_LENGTH = 0.32
# 淡藍灰亮面塑膠（sRGB 0.80, 0.87, 0.92）
GOGGLES_COLOR_SRGB = (0.80, 0.87, 0.92)
GOGGLES_ROUGHNESS = 0.18


def srgb_to_linear(c):
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def import_meshes(path: Path):
    before = set(bpy.data.objects)
    if path.suffix.lower() == ".fbx":
        bpy.ops.import_scene.fbx(filepath=str(path))
    else:
        bpy.ops.import_scene.gltf(filepath=str(path))
    new = [o for o in bpy.data.objects if o not in before]
    meshes = [o for o in new if o.type == "MESH"]
    for o in meshes:
        world = o.matrix_world.copy()
        o.parent = None
        o.data = o.data.copy()
        o.data.transform(world)
        o.matrix_world = Matrix.Identity(4)
    for o in new:
        if o.type != "MESH":
            bpy.data.objects.remove(o, do_unlink=True)
    return meshes


def triangles(o):
    o.data.calc_loop_triangles()
    return len(o.data.loop_triangles)


def decimate_with_normals(o, target, transfer_normals=True):
    """合併接縫頂點後減面，再把原始網格的法線轉到減面結果（保留原本的平滑光影）。
    回傳原始網格的副本（烘焙法線貼圖用，用完由呼叫端刪除）；transfer_normals=False 時不轉法線。"""
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bm.to_mesh(o.data)
    bm.free()
    source = o.copy()
    source.data = o.data.copy()
    bpy.context.scene.collection.objects.link(source)
    before = triangles(o)
    bpy.context.view_layer.objects.active = o
    mod = o.modifiers.new("Decimate", "DECIMATE")
    mod.ratio = min(1.0, target / before)
    mod.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier=mod.name)
    for p in o.data.polygons:
        p.use_smooth = True
    print(f"  {o.name}: {before} -> {triangles(o)} tris")
    if not transfer_normals:
        return source
    transfer = o.modifiers.new("Normals", "DATA_TRANSFER")
    transfer.object = source
    transfer.use_loop_data = True
    transfer.data_types_loops = {"CUSTOM_NORMAL"}
    # 沿法線方向投射對應：鏡片前後兩面只差 2 mm，取最近的面會抓到背面的法線，出現一條條暗紋
    transfer.loop_mapping = "POLYINTERP_LNORPROJ"
    bpy.ops.object.modifier_apply(modifier=transfer.name)
    bpy.data.objects.remove(source, do_unlink=True)
    return None


def bake_normal_map(low, high, image_name, size=1024):
    """從原始高面數網格烘焙切線空間法線貼圖到減面後的網格（沿用原檔 UV）。
    鏡片是大片光滑曲面，減面後三角形細長，亮面反光下起伏明顯；搬頂點法線補不回來，要逐像素補。
    鏡片很薄（約 2 mm），射線距離要小於厚度，否則會打到背面。"""
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 1
    image = bpy.data.images.new(image_name, size, size, alpha=False)
    image.colorspace_settings.name = "Non-Color"
    mat = low.data.materials[0]
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = image
    tex.interpolation = "Linear"
    nodes.active = tex
    bpy.ops.object.select_all(action="DESELECT")
    high.select_set(True)
    low.select_set(True)
    bpy.context.view_layer.objects.active = low
    bake = scene.render.bake
    bake.use_selected_to_active = True
    bake.cage_extrusion = 0.0015
    bake.max_ray_distance = 0.003
    bake.margin = 8
    bpy.ops.object.bake(type="NORMAL", normal_space="TANGENT")
    normal_map = nodes.new("ShaderNodeNormalMap")
    links.new(tex.outputs["Color"], normal_map.inputs["Color"])
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    links.new(normal_map.outputs["Normal"], bsdf.inputs["Normal"])
    image.pack()
    print(f"  baked {image_name} {size}px")


def place_on_ground(meshes, scale=1.0):
    co = np.vstack([np.array([tuple(v.co) for v in o.data.vertices]) for o in meshes])
    center = (co.max(0) + co.min(0)) / 2
    offset = Vector((-center[0], -center[1], -co.min(0)[2]))
    for o in meshes:
        o.data.transform(Matrix.Scale(scale, 4) @ Matrix.Translation(offset))
    co = (co + np.array(offset)) * scale
    return co.max(0) - co.min(0)


def export(meshes, name):
    bpy.ops.object.select_all(action="DESELECT")
    for o in meshes:
        o.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    path = OUT_DIR / f"{name}.glb"
    bpy.ops.export_scene.gltf(filepath=str(path), export_format="GLB", use_selection=True, export_yup=True,
                              export_normals=True, export_image_format="AUTO")   # 法線貼圖保持 PNG（JPEG 會有壓縮雜訊）
    print(f"  exported {path}")


def fold_temples(o):
    """鏡腳往內摺起（收納時的樣子）：打開時整副深 16 cm，桌上放不下（2026-11-17）。
    原檔座標：鏡片在 -Y、鏡腳往 +Y；側翼（含通氣孔）到 y≈0，之後是鏡腳（約 7 cm，末端往內、往下彎）。
    每個鏡腳頂點繞各自鉸鏈的垂直軸旋轉，角度在鉸鏈後 1.2 cm 內由 0 平滑增加，彎折處不會出現硬折角。
    右腳摺 92°、左腳 80°：兩腳末端都會到中線附近，角度錯開讓左腳疊在右腳後方約 1.4 cm，不互相穿插。
    烘焙的是切線空間法線貼圖，跟著幾何一起轉，摺完仍正確。"""
    hinge_y, blend = 0.005, 0.012
    co = np.array([tuple(v.co) for v in o.data.vertices])
    hinge_x = np.abs(co[(co[:, 1] > hinge_y - 0.002) & (co[:, 1] < hinge_y + 0.002), 0]).mean()
    folded = 0
    for v in o.data.vertices:
        x, y, z = v.co
        if y <= hinge_y:
            continue
        t = min(1.0, (y - hinge_y) / blend)
        t = t * t * (3 - 2 * t)
        side = 1.0 if x > 0 else -1.0
        angle = math.radians(92.0 if side > 0 else -80.0) * t
        px, py = x - side * hinge_x, y - hinge_y
        v.co.x = side * hinge_x + px * math.cos(angle) - py * math.sin(angle)
        v.co.y = hinge_y + px * math.sin(angle) + py * math.cos(angle)
        folded += 1
    o.data.update()
    print(f"  folded temples: {folded} verts, hinge x ±{hinge_x:.3f} y {hinge_y}")


def goggles():
    print("[goggles]")
    reset()
    meshes = import_meshes(GOGGLES_SRC)
    total = sum(triangles(m) for m in meshes)
    sources = [decimate_with_normals(o, GOGGLES_TRIS * triangles(o) / total, transfer_normals=False) for o in meshes]
    mat = bpy.data.materials.new("GogglesPlastic")
    mat.use_nodes = True
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*srgb_to_linear(GOGGLES_COLOR_SRGB), 1.0)
    bsdf.inputs["Roughness"].default_value = GOGGLES_ROUGHNESS
    bsdf.inputs["Metallic"].default_value = 0.0
    for o, src in zip(meshes, sources):
        o.data.materials.clear()
        o.data.materials.append(mat)
        o.name = o.data.name = "Goggles"
        bake_normal_map(o, src, "Goggles_Normal")
        bpy.data.objects.remove(src, do_unlink=True)
        fold_temples(o)
    size = place_on_ground(meshes)
    print(f"  size {np.round(size, 3)} m")
    export(meshes, "Goggles")
    if PREVIEW_DIR:
        render(meshes, "goggles")


def shoe_covers():
    print("[shoe covers]")
    reset()
    meshes = import_meshes(SHOE_SRC)
    total = sum(triangles(o) for o in meshes)
    for o in meshes:
        decimate_with_normals(o, SHOE_TRIS * triangles(o) / total)
    co = np.vstack([np.array([tuple(v.co) for v in o.data.vertices]) for o in meshes])
    length = (co.max(0) - co.min(0))[1]   # 鞋長沿 Blender Y
    size = place_on_ground(meshes, SHOE_LENGTH / length)
    names = {"重构网格_1": "Covers", "右腳帶子": "BandRight", "左腳帶子": "BandLeft"}
    for o in meshes:
        o.name = o.data.name = names.get(o.name, o.name)
    print(f"  size {np.round(size, 3)} m (scale {SHOE_LENGTH / length:.3f})")
    export(meshes, "ShoeCovers")
    if PREVIEW_DIR:
        render(meshes, "shoecovers")


def render(meshes, tag):
    PREVIEW_DIR.mkdir(parents=True, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 32
    scene.cycles.device = "CPU"
    scene.render.resolution_x, scene.render.resolution_y = 640, 480
    world = bpy.data.worlds.new("W")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.45, 0.47, 0.5, 1)
    scene.world = world
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 3
    sun.rotation_euler = (math.radians(45), 0, math.radians(30))
    scene.collection.objects.link(sun)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    cam.data.lens = 50
    scene.collection.objects.link(cam)
    scene.camera = cam
    co = np.vstack([np.array([tuple(v.co) for v in o.data.vertices]) for o in meshes])
    center = Vector(((co.max(0) + co.min(0)) / 2).tolist())
    radius = float(np.linalg.norm(co.max(0) - co.min(0))) * 1.1
    cam.data.clip_start = radius * 0.01
    for name, d in (("front", (0, -1, 0.2)), ("threeq", (0.8, -0.8, 0.5)), ("back", (-0.6, 0.8, 0.4)), ("top", (0.05, -0.1, 1))):
        cam.location = center + Vector(d).normalized() * radius * 1.4
        cam.rotation_euler = (center - cam.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(PREVIEW_DIR / f"{tag}_{name}.png")
        bpy.ops.render.render(write_still=True)


goggles()
shoe_covers()
