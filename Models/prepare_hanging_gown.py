"""Run with: blender --background --factory-startup --python Models/prepare_hanging_gown.py [-- preview_dir [out.glb]]

2026-11-12 隔離衣改布料物理：學員拿起桌上摺好的隔離衣（Gown.glb）時，換成整件隔離衣從手上垂下晃動
（Unity Cloth，由 HeldClothVisual 切換）。來源是使用者提供的立體隔離衣，先由 Models/join_gown_cuffs.py
把原本獨立的兩個袖口和衣身布林聯集成一塊相連的網格（Models/IsolationGown_20261111_joined.glb）：
Unity Cloth 只靠網格的邊連結頂點，不相連的袖口會各自掉落、和袖子分離（2026-11-12 使用者回報）。
  - 減面到約 3,000 面：Unity Cloth 在 CPU 模擬每個頂點，Quest 上頂點要少。glTF 匯入時頂點在貼圖接縫處是
    拆開的，減面前先合併，否則會沿接縫拆成碎片；最後確認仍是一整塊
  - 衣身顏色改成實物照片（Models/FoldedGownPhotos/derived/gown_top.jpg）的天藍色，和摺好的那包一致；
    PE 淋膜有光澤，粗糙度調低。袖口保留原本的白色棉布貼圖（縮到 512 px）
  - 原點在衣領上緣中心、衣服往下垂；正面朝 Blender -Y（匯出後是 Unity +Z，HeldClothVisual 會轉向學員）
輸出 Chemotherapy_MR/Assets/Ace/Models/Optimized/GownHanging.glb，由 Tools/Ace/Install PPE Donning Items 建立 Cloth。
"""
import math
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "Models/IsolationGown_20261111_joined.glb"   # join_gown_cuffs.py 產生
PHOTO_TOP = ROOT / "Models/FoldedGownPhotos/derived/gown_top.jpg"
ARGS = [a for a in (sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []) if not a.startswith("--")]
PREVIEW_DIR = Path(ARGS[0]) if ARGS else None
OUT = Path(ARGS[1]) if len(ARGS) > 1 else ROOT / "Chemotherapy_MR/Assets/Ace/Models/Optimized/GownHanging.glb"

TARGET_TRIS = 3000
MIN_ISLAND_VERTS = 30     # 減面若留下小於這個的零碎網格就刪除（單獨模擬會亂飛）
# 原模型正面朝 +X（Unity 匯入後看到正面是從 -X 方向），轉到 -Y
FRONT_ROTATION = Matrix.Rotation(math.radians(-90), 4, "Z")


def photo_blue():
    """照片中藍色布面的平均色（sRGB → 線性）。"""
    img = bpy.data.images.load(str(PHOTO_TOP))
    w, h = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h * w, 4)[:, :3]
    bpy.data.images.remove(img)
    r, g, b = px[:, 0], px[:, 1], px[:, 2]
    blue = px[(b > 0.45) & (b > r + 0.15) & (px.min(axis=1) < 0.7)]
    srgb = np.median(blue, axis=0)
    linear = np.where(srgb <= 0.04045, srgb / 12.92, ((srgb + 0.055) / 1.055) ** 2.4)
    print(f"[hanging gown] photo blue sRGB={np.round(srgb, 3)} linear={np.round(linear, 3)}")
    return (*linear, 1.0)


def import_decimated():
    """匯入連好袖口的整件隔離衣，合併接縫頂點後減面。"""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=str(SOURCE))
    new = [o for o in bpy.data.objects if o not in before]
    meshes = [o for o in new if o.type == "MESH"]
    if len(meshes) != 1:
        raise SystemExit(f"[hanging gown] expected one joined mesh in {SOURCE.name}, got {len(meshes)}; "
                         "run Models/join_gown_cuffs.py first")
    obj = meshes[0]
    world = obj.matrix_world.copy()
    obj.parent = None
    obj.data = obj.data.copy()
    obj.data.transform(world)
    obj.matrix_world = Matrix.Identity(4)
    for o in new:
        if o.type != "MESH":
            bpy.data.objects.remove(o, do_unlink=True)
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bm.to_mesh(obj.data)
    bm.free()
    bpy.context.view_layer.objects.active = obj
    if obj.data.has_custom_normals:
        bpy.ops.mesh.customdata_custom_splitnormals_clear()
    total = triangles(obj)
    mod = obj.modifiers.new("Decimate", "DECIMATE")
    mod.ratio = min(1.0, TARGET_TRIS / total)
    mod.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier=mod.name)
    obj.name = obj.data.name = "GownHanging"
    return obj, total


def triangles(obj):
    obj.data.calc_loop_triangles()
    return len(obj.data.loop_triangles)


def keep_connected(obj):
    """刪掉減面留下的零碎小片，確認整件仍是一塊相連的網格（經由「面」相連；只靠線段相連的匯出時會消失）。"""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.delete(bm, geom=[e for e in bm.edges if not e.link_faces], context="EDGES_FACES")
    seen, groups = set(), []
    for v in bm.verts:
        if v in seen:
            continue
        seen.add(v)
        stack, group = [v], []
        while stack:
            cur = stack.pop()
            group.append(cur)
            for f in cur.link_faces:
                for w in f.verts:
                    if w not in seen:
                        seen.add(w)
                        stack.append(w)
        groups.append(group)
    junk = [v for g in groups if len(g) < MIN_ISLAND_VERTS for v in g]
    bmesh.ops.delete(bm, geom=junk, context="VERTS")
    kept = sorted((len(g) for g in groups if len(g) >= MIN_ISLAND_VERTS), reverse=True)
    print(f"[hanging gown] islands {sorted((len(g) for g in groups), reverse=True)[:10]} -> kept {kept}")
    if len(kept) != 1:
        raise SystemExit(f"[hanging gown] gown is not one connected mesh after decimation: {kept}")
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    blue = photo_blue()
    obj, before = import_decimated()
    keep_connected(obj)

    obj.data.transform(FRONT_ROTATION)
    co = np.array([v.co for v in obj.data.vertices])
    top = co[:, 2].max()
    collar = co[co[:, 2] > top - 0.03]
    origin = Vector((collar[:, 0].mean(), collar[:, 1].mean(), top))
    obj.data.transform(Matrix.Translation(-origin))
    for p in obj.data.polygons:
        p.use_smooth = True
    obj.data.update()

    for mat in obj.data.materials:
        bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        tex = next((n for n in mat.node_tree.nodes if n.type == "TEX_IMAGE" and n.image), None)
        if tex is not None:
            if max(tex.image.size) > 512:
                tex.image.scale(512, 512)
            continue
        mat.name = "GownHangingFabric"
        for link in list(bsdf.inputs["Base Color"].links):
            mat.node_tree.links.remove(link)
        bsdf.inputs["Base Color"].default_value = blue
        bsdf.inputs["Roughness"].default_value = 0.45
        # 衣身是「加厚」的封閉雙層殼，布料模擬時內外層各自擺動，內層會穿出外層（雙面材質下看到深色背面斑點）。
        # 只畫正面：內層朝內，從外面看是背面不畫；從領口、衣襬往內看仍看得到內層
        mat.use_backface_culling = True

    co = np.array([v.co for v in obj.data.vertices])
    print(f"[hanging gown] tris {before} -> {triangles(obj)}, verts={len(co)}, "
          f"size={tuple(np.round(co.max(0) - co.min(0), 3))}, materials={[m.name for m in obj.data.materials]}")

    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.gltf(filepath=str(OUT), export_format="GLB", use_selection=True,
                              export_image_format="JPEG", export_yup=True)
    print(f"[hanging gown] exported {OUT}")
    if PREVIEW_DIR:
        render(obj)


def render(obj):
    PREVIEW_DIR.mkdir(parents=True, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 32
    scene.cycles.device = "CPU"
    scene.render.resolution_x, scene.render.resolution_y = 600, 800
    world = bpy.data.worlds.new("World")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.55, 0.57, 0.6, 1)
    scene.world = world
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 3
    sun.rotation_euler = (math.radians(50), 0, math.radians(-30))
    scene.collection.objects.link(sun)
    cam = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    cam.data.lens = 40
    scene.collection.objects.link(cam)
    scene.camera = cam
    target = Vector((0, 0, -0.5))
    for name, loc in (("front", (0, -2.2, -0.4)), ("side", (2.2, 0, -0.4)), ("threequarter", (1.4, -1.7, -0.2))):
        cam.location = loc
        cam.rotation_euler = (target - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(PREVIEW_DIR / f"hanging_{name}.png")
        bpy.ops.render.render(write_still=True)


main()
