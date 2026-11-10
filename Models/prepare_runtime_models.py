"""Run with Blender --background --factory-startup --python this_file.

Preserve user originals; export smaller, English-named runtime copies for Quest.
"""
from pathlib import Path
import bpy
import json
import re
import sys
import bmesh
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[1]
MODELS = ROOT / "Chemotherapy_MR/Assets/Ace/Models"
OUT = MODELS / "Optimized"
OUT.mkdir(exist_ok=True)

JOBS = [
    (MODELS / "3a4af5c67ca04b2986fc33b4d9c42809.glb", "SpillKit", None, 2048, False),
    (MODELS / "6af7bc4f82244f8ca0c019c370d3b515.glb", "WarningSign", None, 1024, True),
    (MODELS / "994ee7232fe64b838055ce6e5129e2e6.glb", "FoldedCloth", 4000, 1024, False),
    (MODELS / "gloves_-thicken.glb", "Gloves", 6000, 1024, False),
    (MODELS / "生物醫療廢棄物(4袋子)_不透明_標籤印在袋上.glb", "WasteBags", 6000, 2048, False),
    (ROOT / "model/pill+bottle+3d+model.glb", "BleachBottle", 4000, 1024, False),
]

def triangles(obj):
    obj.data.calc_loop_triangles()
    return len(obj.data.loop_triangles)

manifest = ROOT / "Models/runtime_model_optimization_2026-11-03.json"
only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
results = json.loads(manifest.read_text(encoding="utf-8")) if only and manifest.exists() else []
for source, name, limit, texture_limit, merge in JOBS:
    if only and name not in only:
        continue
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(source))
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    before = sum(triangles(o) for o in meshes)
    for index, obj in enumerate(meshes):
        if name == "WasteBags" and "Knot" not in obj.name and "String" not in obj.name:
            # The source models an extremely thin solid film. Reducing two
            # nearly coincident skins independently causes visible z fighting.
            # Keep its outside skin and render it double sided for runtime.
            bm = bmesh.new()
            bm.from_mesh(obj.data)
            bm.normal_update()
            points = [obj.matrix_world @ v.co for v in bm.verts]
            cx = (min(p.x for p in points) + max(p.x for p in points)) / 2
            cy = (min(p.y for p in points) + max(p.y for p in points)) / 2
            bottom = min(p.z for p in points)
            normal_matrix = obj.matrix_world.inverted().transposed().to_3x3()
            remove = []
            for face in bm.faces:
                center = obj.matrix_world @ face.calc_center_median()
                normal = (normal_matrix @ face.normal).normalized()
                radial = Vector((center.x - cx, center.y - cy, 0)).normalized()
                outside = normal.dot(radial) > 0.05
                base = center.z < bottom + 0.006 and normal.z < -0.5
                if not outside and not base:
                    remove.append(face)
            bmesh.ops.delete(bm, geom=remove, context="FACES")
            bm.to_mesh(obj.data)
            bm.free()
            for material in obj.data.materials:
                material.use_backface_culling = False
        tris = triangles(obj)
        target = limit
        if name == "WasteBags":
            target = 600 if "Knot" in obj.name or "String" in obj.name else 6000
        if target and tris > target:
            bpy.context.view_layer.objects.active = obj
            modifier = obj.modifiers.new("QuestReduction", "DECIMATE")
            modifier.ratio = target / tris
            bpy.ops.object.modifier_apply(modifier=modifier.name)
        if name != "WasteBags":
            obj.name = name + "_Part_" + str(index)
    if merge and len(meshes) > 1:
        bpy.ops.object.select_all(action="DESELECT")
        for obj in meshes:
            obj.select_set(True)
        bpy.context.view_layer.objects.active = meshes[0]
        bpy.ops.object.join()
        meshes = [bpy.context.object]
        meshes[0].name = name
    names = {"束口": "Closed", "開口": "Open", "開口_束口": "InnerSealed", "開口_開口": "DoubleOpen"}
    for obj in bpy.context.scene.objects:
        if obj.name in names:
            obj.name = names[obj.name]
        elif not obj.name.isascii():
            obj.name = re.sub(r"[^a-zA-Z0-9_.-]", "_", obj.name)
    for image in list(bpy.data.images):
        if image.size[0] < 1 or image.size[1] < 1:
            continue
        factor = min(1.0, texture_limit / max(image.size))
        if factor < 1.0:
            image.scale(max(1, round(image.size[0] * factor)), max(1, round(image.size[1] * factor)))
        image.pack()
    path = OUT / (name + ".glb")
    options = dict(filepath=str(path), export_format="GLB", export_yup=True,
                   export_animations=False, export_image_format="JPEG", export_jpeg_quality=90,
                   export_cameras=False, export_lights=False)
    supported = bpy.ops.export_scene.gltf.get_rna_type().properties.keys()
    bpy.ops.export_scene.gltf(**{k: v for k, v in options.items() if k in supported})
    after = sum(triangles(o) for o in meshes)
    row = dict(source=str(source.relative_to(ROOT)), output=str(path.relative_to(ROOT)),
               original_triangles=before, triangles=after, mesh_objects=len(meshes),
               max_texture_size=texture_limit, file_bytes=path.stat().st_size)
    results = [r for r in results if r["output"] != row["output"]]
    results.append(row)
    print("MODEL_RESULT " + json.dumps(row), flush=True)
manifest.write_text(json.dumps(results, indent=2), encoding="utf-8")
