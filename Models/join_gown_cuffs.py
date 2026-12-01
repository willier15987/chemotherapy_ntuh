"""Run with: blender --background --factory-startup --python Models/join_gown_cuffs.py [-- preview_dir]

2026-11-12 使用者要求把隔離衣的袖口和衣服連在一起。
原檔 Models/IsolationGown_20261111.glb 是三個獨立物件：衣身（重构网格_1，封閉的加厚殼）和兩個袖口環
（挤压、挤压_2，各自封閉）。袖子末端收窄、插進袖口環的厚度裡（空間上交疊），但網格沒有相連；
Unity 布料模擬只靠網格的邊傳遞拉力，袖口就會和袖子分離。

做法：
  1. 套用節點座標轉換；glTF 匯入時頂點在貼圖接縫處是拆開的，先合併重疊頂點，網格才是封閉的
  2. 衣身和兩個袖口做布林聯集（Exact、容許小破洞、材質帶過來）：插在袖口環裡的那段袖子被吃掉，
     袖子表面直接接上袖口，手穿出的開口保留
  3. 檢查整件只剩一塊相連的網格，輸出 Models/IsolationGown_20261111_joined.glb（完整解析度、原材質與貼圖，
     座標和原檔相同）。原檔不動
之後 Models/prepare_hanging_gown.py 用這個檔案做手上垂掛的版本。
"""
import math
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "Models/IsolationGown_20261111.glb"
OUT = ROOT / "Models/IsolationGown_20261111_joined.glb"
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
PREVIEW_DIR = Path(ARGS[0]) if ARGS else None


def import_meshes():
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=str(SOURCE))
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
    body = max(meshes, key=lambda o: len(o.data.vertices))
    for o in meshes:
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
        before = signed_volume(bm)
        # 原檔一個袖口的法線是反的：布林運算會把它當成裡外顛倒的實體。袖口是封閉環，統一朝外；
        # 衣身有少數破洞（5 條邊界邊），只在整體朝內時翻面
        if o is not body:
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        elif before < 0:
            bmesh.ops.reverse_faces(bm, faces=bm.faces)
        print(f"[join cuffs] {o.name}: signed volume {before * 1e6:.1f} -> {signed_volume(bm) * 1e6:.1f} cm³")
        bm.to_mesh(o.data)
        bm.free()
        if o.data.has_custom_normals:
            bpy.context.view_layer.objects.active = o
            bpy.ops.mesh.customdata_custom_splitnormals_clear()
    return meshes


def signed_volume(bm):
    """封閉網格法線朝外時為正。"""
    total = 0.0
    for f in bm.faces:
        verts = [v.co for v in f.verts]
        for i in range(1, len(verts) - 1):
            total += verts[0].dot(verts[i].cross(verts[i + 1])) / 6.0
    return total


def mesh_islands(mesh):
    bm = bmesh.new()
    bm.from_mesh(mesh)
    seen, sizes = set(), []
    for v in bm.verts:
        if v.index in seen:
            continue
        seen.add(v.index)
        stack, count = [v], 0
        while stack:
            cur = stack.pop()
            count += 1
            for f in cur.link_faces:
                for w in f.verts:
                    if w.index not in seen:
                        seen.add(w.index)
                        stack.append(w)
        sizes.append(count)
    bm.free()
    return sorted(sizes, reverse=True)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    meshes = import_meshes()
    body = max(meshes, key=lambda o: len(o.data.vertices))
    cuffs = [o for o in meshes if o is not body]
    print(f"[join cuffs] body {body.name} {len(body.data.polygons)} faces, cuffs "
          f"{[(c.name, len(c.data.polygons)) for c in cuffs]}")

    bpy.context.view_layer.objects.active = body
    for cuff in cuffs:
        mod = body.modifiers.new(f"Join_{cuff.name}", "BOOLEAN")
        mod.operation = "UNION"
        mod.solver = "EXACT"
        mod.object = cuff
        mod.use_hole_tolerant = True
        mod.material_mode = "TRANSFER"
        bpy.ops.object.modifier_apply(modifier=mod.name)
        bpy.data.objects.remove(cuff, do_unlink=True)

    body.name = body.data.name = "IsolationGown"
    for p in body.data.polygons:
        p.use_smooth = True
    body.data.update()
    islands = mesh_islands(body.data)
    mats = [m.name for m in body.data.materials]
    counts = np.bincount([p.material_index for p in body.data.polygons], minlength=len(mats))
    print(f"[join cuffs] result {len(body.data.polygons)} faces, islands {islands[:10]}, "
          f"materials {list(zip(mats, counts.tolist()))}")
    if len(islands) != 1:
        raise SystemExit(f"[join cuffs] expected one connected mesh, got {len(islands)} islands")

    bpy.ops.object.select_all(action="DESELECT")
    body.select_set(True)
    bpy.ops.export_scene.gltf(filepath=str(OUT), export_format="GLB", use_selection=True, export_yup=True)
    print(f"[join cuffs] exported {OUT}")
    if PREVIEW_DIR:
        render(body)


def render(obj):
    PREVIEW_DIR.mkdir(parents=True, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 32
    scene.cycles.device = "CPU"
    scene.render.resolution_x = scene.render.resolution_y = 700
    world = bpy.data.worlds.new("World")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.55, 0.57, 0.6, 1)
    scene.world = world
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 3
    sun.rotation_euler = (math.radians(50), 0, math.radians(-30))
    scene.collection.objects.link(sun)
    cam = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    cam.data.lens = 60
    scene.collection.objects.link(cam)
    scene.camera = cam
    cuff_index = next(i for i, m in enumerate(obj.data.materials) if "White" in m.name)
    co = np.array([tuple(obj.data.vertices[v].co) for p in obj.data.polygons if p.material_index == cuff_index
                   for v in p.vertices])
    # 兩個袖口各自的中心（依離兩群中心較近的分群）
    left = co[:, 1] < np.median(co[:, 1])
    for i, group in enumerate((co[left], co[~left])):
        c = Vector(group.mean(0))
        for j, d in enumerate([(0.22, 0.0, 0.06), (0.0, 0.22, 0.06), (0.12, -0.12, -0.14)]):
            cam.location = c + Vector(d)
            cam.rotation_euler = (c - cam.location).to_track_quat("-Z", "Y").to_euler()
            scene.render.filepath = str(PREVIEW_DIR / f"joined_cuff{i}_view{j}.png")
            bpy.ops.render.render(write_still=True)


main()
