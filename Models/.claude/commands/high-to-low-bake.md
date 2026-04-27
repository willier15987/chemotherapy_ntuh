# High-Poly to Low-Poly Full Bake Workflow

You are executing a complete game-asset pipeline: convert a high-poly model to a low-poly version and bake ALL texture maps from the high-poly onto the low-poly using Blender via MCP (blender-mcp, socket localhost:9876).

The user will provide:
- The high-poly object name (or ask you to detect it from the scene)
- Target decimate ratio (default: 0.25 = 25% poly retention)
- Output directory for baked textures
- Which maps to bake (default: Normal, Diffuse, Roughness, AO — bake all unless told otherwise)
- Bake image resolution (default: 2048)

---

## MCP Communication Rules

All Blender operations are sent via `execute_code` through blender-mcp. Never use `execute_python`.

```json
{"type": "get_scene_info"}
{"type": "get_object_info", "params": {"name": "<object_name>"}}
{"type": "execute_code", "params": {"code": "<python_script>"}}
```

After every `execute_code` call, check the result for errors before proceeding.

---

## Pipeline — Execute in Order

### Phase 1 · Scene Inspection

Query scene info. List all mesh objects with their polygon counts. Identify which is the high-poly (ask the user if ambiguous). Record the exact object name as `HIGH_NAME`.

```python
import bpy
for obj in bpy.data.objects:
    if obj.type == 'MESH':
        print(f"{obj.name}: {len(obj.data.polygons)} faces")
```

---

### Phase 2 · Preserve High-Poly & Create Low-Poly

Duplicate the high-poly. Name the duplicate `<HIGH_NAME>_LOW`. Move originals to a collection called `HIGH`, duplicates to `LOW`. Never modify the original high-poly.

```python
import bpy

high = bpy.data.objects['HIGH_NAME']

# Ensure HIGH collection
if 'HIGH' not in bpy.data.collections:
    col_high = bpy.data.collections.new('HIGH')
    bpy.context.scene.collection.children.link(col_high)

# Ensure LOW collection
if 'LOW' not in bpy.data.collections:
    col_low = bpy.data.collections.new('LOW')
    bpy.context.scene.collection.children.link(col_low)

# Duplicate for low-poly
bpy.ops.object.select_all(action='DESELECT')
high.select_set(True)
bpy.context.view_layer.objects.active = high
bpy.ops.object.duplicate(linked=False)
low = bpy.context.active_object
low.name = high.name + '_LOW'

# Move to collections
for col in list(low.users_collection):
    col.objects.unlink(low)
bpy.data.collections['LOW'].objects.link(low)

for col in list(high.users_collection):
    col.objects.unlink(high)
bpy.data.collections['HIGH'].objects.link(high)

print(f"High: {high.name} | Low: {low.name}")
```

---

### Phase 3 · Decimate Low-Poly

Apply Decimate modifier to the LOW object. Confirm resulting face count.

```python
import bpy

low = bpy.data.objects['HIGH_NAME_LOW']
bpy.context.view_layer.objects.active = low
low.select_set(True)

mod = low.modifiers.new(name='Decimate', type='DECIMATE')
mod.ratio = 0.25  # adjust per user input

bpy.ops.object.modifier_apply(modifier='Decimate')
print(f"Low-poly faces after decimate: {len(low.data.polygons)}")
```

**Ratio reference:**
| Level | Ratio | Retention |
|-------|-------|-----------|
| Light | 0.5   | ~50%      |
| Medium| 0.25  | ~25%      |
| Heavy | 0.1   | ~10%      |

For joints / articulation areas: prefer 0.25–0.5 to preserve deformation topology.

---

### Phase 4 · UV Unwrap Low-Poly

Check if the low-poly has a UV map. If missing or if the user requests a fresh unwrap, run Smart UV Project. This UV is the bake target — it must exist before baking.

```python
import bpy

low = bpy.data.objects['HIGH_NAME_LOW']
bpy.context.view_layer.objects.active = low
low.select_set(True)

if not low.data.uv_layers:
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=66.0, island_margin=0.02)
    bpy.ops.object.mode_set(mode='OBJECT')
    print("UV created via Smart UV Project")
else:
    print(f"Existing UV: {low.data.uv_layers.active.name}")
```

---

### Phase 5 · Bake All Texture Maps

For each map type requested (Normal, Diffuse/Albedo, Roughness, AO):

1. Create a new Image Texture node on the low-poly's material (or create a new material if none exists)
2. Set it as active (not connected — just selected in the node editor)
3. Set render engine to Cycles
4. Enable Selected to Active, set Extrusion = 0.05 (adjust if bake misses geometry)
5. Bake with high as selected source, low as active target
6. Save baked image to output directory

```python
import bpy
import os

HIGH_NAME = 'HIGH_NAME'
LOW_NAME  = 'HIGH_NAME_LOW'
OUTPUT_DIR = 'C:/output/bakes'  # replace with actual path
RESOLUTION = 2048

os.makedirs(OUTPUT_DIR, exist_ok=True)

high = bpy.data.objects[HIGH_NAME]
low  = bpy.data.objects[LOW_NAME]

bpy.context.scene.render.engine = 'CYCLES'
bpy.context.scene.cycles.samples = 64  # fast; increase to 128+ for quality

# Ensure low has a material with nodes
if not low.data.materials:
    mat = bpy.data.materials.new(name=LOW_NAME + '_BakeMat')
    mat.use_nodes = True
    low.data.materials.append(mat)
else:
    mat = low.data.materials[0]
    mat.use_nodes = True

nodes = mat.node_tree.nodes

BAKE_TYPES = {
    'NORMAL':   LOW_NAME + '_Normal.png',
    'DIFFUSE':  LOW_NAME + '_Diffuse.png',
    'ROUGHNESS':LOW_NAME + '_Roughness.png',
    'AO':       LOW_NAME + '_AO.png',
}

for bake_type, filename in BAKE_TYPES.items():
    # Create target image
    img = bpy.data.images.new(
        name=filename, width=RESOLUTION, height=RESOLUTION, alpha=False,
        float_buffer=(bake_type == 'NORMAL')
    )

    # Add Image Texture node and set as active (selected, not connected)
    tex_node = nodes.new('ShaderNodeTexImage')
    tex_node.image = img
    nodes.active = tex_node

    # Select high first, then shift-select low as active
    bpy.ops.object.select_all(action='DESELECT')
    high.select_set(True)
    low.select_set(True)
    bpy.context.view_layer.objects.active = low

    # Bake settings
    bpy.context.scene.render.bake.use_selected_to_active = True
    bpy.context.scene.render.bake.cage_extrusion = 0.05

    if bake_type == 'DIFFUSE':
        bpy.context.scene.render.bake.use_pass_direct   = False
        bpy.context.scene.render.bake.use_pass_indirect = False
        bpy.context.scene.render.bake.use_pass_color    = True

    bpy.ops.object.bake(type=bake_type)

    # Save
    filepath = os.path.join(OUTPUT_DIR, filename)
    img.filepath_raw = filepath
    img.file_format = 'PNG'
    img.save()
    print(f"Saved: {filepath}")

    # Remove temp node after bake to keep node graph clean
    nodes.remove(tex_node)

print("All maps baked and saved.")
```

---

### Phase 6 · Wire Baked Maps into Low-Poly Material

After all bakes complete, set up the final PBR material on the low-poly by connecting:
- Normal Map → Normal Map node → BSDF Normal input
- Diffuse → BSDF Base Color
- Roughness → BSDF Roughness
- AO → multiply with Diffuse (optional, per user preference)

```python
import bpy

LOW_NAME   = 'HIGH_NAME_LOW'
OUTPUT_DIR = 'C:/output/bakes'

low = bpy.data.objects[LOW_NAME]
mat = low.data.materials[0]
mat.use_nodes = True
nodes = mat.node_tree.nodes
links = mat.node_tree.links

# Clear existing nodes
nodes.clear()

# Core nodes
output   = nodes.new('ShaderNodeOutputMaterial')
bsdf     = nodes.new('ShaderNodeBsdfPrincipled')
links.new(bsdf.outputs['BSDF'], output.inputs['Surface'])

def load_tex(name, colorspace='Non-Color'):
    node = nodes.new('ShaderNodeTexImage')
    img  = bpy.data.images.load(f"{OUTPUT_DIR}/{LOW_NAME}_{name}.png", check_existing=True)
    img.colorspace_settings.name = colorspace
    node.image = img
    return node

# Diffuse
diff = load_tex('Diffuse', colorspace='sRGB')
links.new(diff.outputs['Color'], bsdf.inputs['Base Color'])

# Roughness
rough = load_tex('Roughness')
links.new(rough.outputs['Color'], bsdf.inputs['Roughness'])

# Normal
norm_img  = load_tex('Normal')
norm_node = nodes.new('ShaderNodeNormalMap')
links.new(norm_img.outputs['Color'], norm_node.inputs['Color'])
links.new(norm_node.outputs['Normal'], bsdf.inputs['Normal'])

print("Material setup complete.")
```

---

### Phase 7 · Verify & Report

After the pipeline completes, report:
- High-poly name and original face count
- Low-poly name and final face count
- Reduction percentage
- List of saved texture files with file paths
- Any errors encountered and how they were resolved

---

## Error Handling Rules

| Error | Fix |
|-------|-----|
| No UV map on low-poly | Auto-run Smart UV Project (Phase 4) |
| Bake output path invalid | Create directory with `os.makedirs` |
| Black bake result | Increase `cage_extrusion` to 0.1 or 0.2 |
| High/low not overlapping | Warn user — models must share the same world-space position |
| Missing material on low-poly | Create new material before baking |
| Cycles not available | Check build; switch renderer and retry |

Always diagnose before giving up. Never skip a map type silently — report if it could not be baked.

---

## Checklist (confirm each before reporting done)

- [ ] High-poly preserved in HIGH collection, unmodified
- [ ] Low-poly in LOW collection, decimated
- [ ] Low-poly has valid UV map
- [ ] All requested maps baked (Normal, Diffuse, Roughness, AO)
- [ ] All images saved to output directory
- [ ] Low-poly material wired with all baked maps
- [ ] Final face count reported
