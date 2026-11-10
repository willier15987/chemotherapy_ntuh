"""Run with Blender --background --factory-startup --python this_file.

吸水看護墊：保留使用者原檔，輸出英文檔名的 runtime 模型。
原檔以公分為單位（匯入成 40×70 m），且材質為白色 metallic=1、沒有 UV。
"""
from pathlib import Path
import bpy
import json
import math
from mathutils import Matrix, Vector

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "Chemotherapy_MR/Assets/Ace/Models/吸水看護墊.glb"
OUT = ROOT / "Chemotherapy_MR/Assets/Ace/Models/Optimized"
MANIFEST = ROOT / "Models/runtime_model_optimization_2026-11-03.json"

# 使用者要求與原本場景的看護墊同大小（碰撞 17×17 cm），放回器材箱原格位。
FOOTPRINT = 0.17
SHARP_ANGLE = math.radians(30)


def triangles(obj):
    obj.data.calc_loop_triangles()
    return len(obj.data.loop_triangles)


def material(name, color, roughness):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Metallic"].default_value = 0.0
    bsdf.inputs["Roughness"].default_value = roughness
    return mat


def join(objects, name):
    with bpy.context.temp_override(active_object=objects[0], selected_editable_objects=objects):
        bpy.ops.object.join()
    obj = objects[0]
    obj.name = name
    obj.data.name = name
    return obj


def bounds(objects):
    points = [v.co for o in objects for v in o.data.vertices]
    lo = Vector((min(p.x for p in points), min(p.y for p in points), min(p.z for p in points)))
    hi = Vector((max(p.x for p in points), max(p.y for p in points), max(p.z for p in points)))
    return lo, hi


bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(SOURCE))
meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
source_triangles = sum(triangles(o) for o in meshes)

for obj in meshes:
    obj.data.transform(obj.matrix_world)
    obj.parent = None
    obj.matrix_world = Matrix.Identity(4)
for obj in [o for o in bpy.context.scene.objects if o.type != "MESH"]:
    bpy.data.objects.remove(obj)

top = [o for o in meshes if o.name.startswith("表層")]
rest = [o for o in meshes if o not in top]
absorbent = join(top, "Absorbent")
backing = join(rest, "Backing")
for obj, mat in ((absorbent, material("PadAbsorbent", (0.93, 0.95, 0.97), 0.85)),
                 (backing, material("PadBacking", (0.30, 0.55, 0.80), 0.5))):
    obj.data.materials.clear()
    obj.data.materials.append(mat)
parts = [absorbent, backing]

# 長寬各自縮到 17 cm；厚度用兩者的幾何平均，壓紋深淺與縮小後的格子相稱。底面維持在 0。
lo, hi = bounds(parts)
sx, sy = FOOTPRINT / (hi.x - lo.x), FOOTPRINT / (hi.y - lo.y)
scale = Matrix.Diagonal((sx, sy, math.sqrt(sx * sy), 1.0))
for obj in parts:
    obj.data.transform(scale)
    with bpy.context.temp_override(object=obj, active_object=obj, selected_objects=[obj]):
        if obj.data.has_custom_normals:
            bpy.ops.mesh.customdata_custom_splitnormals_clear()
    obj.data.shade_smooth()
    obj.data.set_sharp_from_angle(angle=SHARP_ANGLE)

path = OUT / "AbsorbentPad.glb"
options = dict(filepath=str(path), export_format="GLB", export_yup=True,
               export_animations=False, export_cameras=False, export_lights=False)
supported = bpy.ops.export_scene.gltf.get_rna_type().properties.keys()
bpy.ops.export_scene.gltf(**{k: v for k, v in options.items() if k in supported})
lo, hi = bounds(parts)
row = dict(source=str(SOURCE.relative_to(ROOT)), output=str(path.relative_to(ROOT)),
           original_triangles=source_triangles, triangles=sum(triangles(o) for o in parts),
           mesh_objects=len(parts), max_texture_size=0, file_bytes=path.stat().st_size,
           size_m=[round(hi[i] - lo[i], 4) for i in range(3)])
print("MODEL_RESULT " + json.dumps(row), flush=True)

results = json.loads(MANIFEST.read_text(encoding="utf-8")) if MANIFEST.exists() else []
results = [r for r in results if "AbsorbentPad" not in r["output"]] + [row]
MANIFEST.write_text(json.dumps(results, indent=2), encoding="utf-8")
