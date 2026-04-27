# 高模轉低模全貼圖烘焙工作流程

你正在執行一套完整的遊戲資產製作流程：將高多邊形模型（High-Poly）轉換為低多邊形版本（Low-Poly），並透過 Blender MCP（blender-mcp，Socket localhost:9876）將高模的**所有貼圖**烘焙至低模上。

使用者需提供：
- 高模物件名稱（或請 AI 自動從場景偵測）
- 目標減面比例（預設：0.25 = 保留 25% 面數）
- 烘焙貼圖的輸出資料夾路徑
- 要烘焙的貼圖類型（預設：法線、漫射色、粗糙度、AO — 除非另有指定，否則全部烘焙）
- 烘焙影像解析度（預設：2048）

---

## MCP 通訊規則

所有 Blender 操作皆透過 blender-mcp 的 `execute_code` 指令傳送。**不可**使用 `execute_python`。

```json
{"type": "get_scene_info"}
{"type": "get_object_info", "params": {"name": "<物件名稱>"}}
{"type": "execute_code", "params": {"code": "<Python 腳本>"}}
```

每次 `execute_code` 執行後，必須確認結果無錯誤，才能繼續下一步。

---

## 流程階段 — 依序執行

### 第一階段 · 場景確認

查詢場景資訊，列出所有 Mesh 物件與其面數。確認哪個是高模（不確定時詢問使用者），記錄其確切名稱為 `HIGH_NAME`。

```python
import bpy
for obj in bpy.data.objects:
    if obj.type == 'MESH':
        print(f"{obj.name}: {len(obj.data.polygons)} 面")
```

---

### 第二階段 · 保留高模並建立低模

複製高模，將複製品命名為 `<HIGH_NAME>_LOW`。原始高模移入名為 `HIGH` 的 Collection，複製品移入 `LOW` 的 Collection。**絕對不修改原始高模。**

```python
import bpy

high = bpy.data.objects['HIGH_NAME']

if 'HIGH' not in bpy.data.collections:
    col_high = bpy.data.collections.new('HIGH')
    bpy.context.scene.collection.children.link(col_high)

if 'LOW' not in bpy.data.collections:
    col_low = bpy.data.collections.new('LOW')
    bpy.context.scene.collection.children.link(col_low)

bpy.ops.object.select_all(action='DESELECT')
high.select_set(True)
bpy.context.view_layer.objects.active = high
bpy.ops.object.duplicate(linked=False)
low = bpy.context.active_object
low.name = high.name + '_LOW'

for col in list(low.users_collection):
    col.objects.unlink(low)
bpy.data.collections['LOW'].objects.link(low)

for col in list(high.users_collection):
    col.objects.unlink(high)
bpy.data.collections['HIGH'].objects.link(high)

print(f"高模：{high.name} | 低模：{low.name}")
```

---

### 第三階段 · 低模減面

對 LOW 物件套用 Decimate Modifier，完成後確認輸出面數。

```python
import bpy

low = bpy.data.objects['HIGH_NAME_LOW']
bpy.context.view_layer.objects.active = low
low.select_set(True)

mod = low.modifiers.new(name='Decimate', type='DECIMATE')
mod.ratio = 0.25  # 依使用者指定調整

bpy.ops.object.modifier_apply(modifier='Decimate')
print(f"減面後面數：{len(low.data.polygons)}")
```

**常用 Ratio 對照表：**

| 程度 | Ratio | 保留面數 |
|------|-------|----------|
| 輕度 | 0.5   | ~50%     |
| 中度 | 0.25  | ~25%     |
| 重度 | 0.1   | ~10%     |

關節與形變區域（肩、肘、膝、髖等）建議使用 0.25～0.5，以保留足夠的拓撲支撐骨架形變。

---

### 第四階段 · 低模 UV 展開

確認低模是否有 UV 圖層。若無 UV 或使用者要求重新展開，執行 Smart UV Project。此 UV 是烘焙的輸出目標，烘焙前必須存在。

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
    print("已透過 Smart UV Project 建立 UV")
else:
    print(f"現有 UV 圖層：{low.data.uv_layers.active.name}")
```

---

### 第五階段 · 烘焙所有貼圖

針對每個貼圖類型（法線、漫射色、粗糙度、AO）依序執行：

1. 在低模材質中建立新的 Image Texture 節點（若無材質則先建立）
2. 將該節點設為 Active（選取但不接線）
3. 渲染引擎切換為 Cycles
4. 啟用 Selected to Active，Extrusion 設為 0.05（若烘焙有缺漏可調高）
5. 選取高模後 Shift 選取低模（低模為 Active），執行烘焙
6. 將烘焙影像儲存至指定輸出路徑

```python
import bpy
import os

HIGH_NAME  = 'HIGH_NAME'
LOW_NAME   = 'HIGH_NAME_LOW'
OUTPUT_DIR = 'C:/output/bakes'  # 替換為實際路徑
RESOLUTION = 2048

os.makedirs(OUTPUT_DIR, exist_ok=True)

high = bpy.data.objects[HIGH_NAME]
low  = bpy.data.objects[LOW_NAME]

bpy.context.scene.render.engine = 'CYCLES'
bpy.context.scene.cycles.samples = 64  # 快速預覽；品質輸出建議 128+

if not low.data.materials:
    mat = bpy.data.materials.new(name=LOW_NAME + '_BakeMat')
    mat.use_nodes = True
    low.data.materials.append(mat)
else:
    mat = low.data.materials[0]
    mat.use_nodes = True

nodes = mat.node_tree.nodes

BAKE_TYPES = {
    'NORMAL':    LOW_NAME + '_Normal.png',
    'DIFFUSE':   LOW_NAME + '_Diffuse.png',
    'ROUGHNESS': LOW_NAME + '_Roughness.png',
    'AO':        LOW_NAME + '_AO.png',
}

for bake_type, filename in BAKE_TYPES.items():
    img = bpy.data.images.new(
        name=filename, width=RESOLUTION, height=RESOLUTION, alpha=False,
        float_buffer=(bake_type == 'NORMAL')
    )

    tex_node = nodes.new('ShaderNodeTexImage')
    tex_node.image = img
    nodes.active = tex_node

    bpy.ops.object.select_all(action='DESELECT')
    high.select_set(True)
    low.select_set(True)
    bpy.context.view_layer.objects.active = low

    bpy.context.scene.render.bake.use_selected_to_active = True
    bpy.context.scene.render.bake.cage_extrusion = 0.05

    if bake_type == 'DIFFUSE':
        bpy.context.scene.render.bake.use_pass_direct   = False
        bpy.context.scene.render.bake.use_pass_indirect = False
        bpy.context.scene.render.bake.use_pass_color    = True

    bpy.ops.object.bake(type=bake_type)

    filepath = os.path.join(OUTPUT_DIR, filename)
    img.filepath_raw = filepath
    img.file_format = 'PNG'
    img.save()
    print(f"已儲存：{filepath}")

    nodes.remove(tex_node)

print("所有貼圖烘焙完成。")
```

---

### 第六階段 · 將烘焙貼圖接回低模材質

烘焙全部完成後，在低模上建立完整 PBR 材質，接線方式如下：
- 法線貼圖 → Normal Map 節點 → BSDF Normal 輸入
- 漫射色 → BSDF Base Color
- 粗糙度 → BSDF Roughness
- AO → 與漫射色相乘（選用，依使用者偏好）

```python
import bpy

LOW_NAME   = 'HIGH_NAME_LOW'
OUTPUT_DIR = 'C:/output/bakes'

low = bpy.data.objects[LOW_NAME]
mat = low.data.materials[0]
mat.use_nodes = True
nodes = mat.node_tree.nodes
links = mat.node_tree.links

nodes.clear()

output = nodes.new('ShaderNodeOutputMaterial')
bsdf   = nodes.new('ShaderNodeBsdfPrincipled')
links.new(bsdf.outputs['BSDF'], output.inputs['Surface'])

def load_tex(name, colorspace='Non-Color'):
    node = nodes.new('ShaderNodeTexImage')
    img  = bpy.data.images.load(f"{OUTPUT_DIR}/{LOW_NAME}_{name}.png", check_existing=True)
    img.colorspace_settings.name = colorspace
    node.image = img
    return node

diff = load_tex('Diffuse', colorspace='sRGB')
links.new(diff.outputs['Color'], bsdf.inputs['Base Color'])

rough = load_tex('Roughness')
links.new(rough.outputs['Color'], bsdf.inputs['Roughness'])

norm_img  = load_tex('Normal')
norm_node = nodes.new('ShaderNodeNormalMap')
links.new(norm_img.outputs['Color'], norm_node.inputs['Color'])
links.new(norm_node.outputs['Normal'], bsdf.inputs['Normal'])

print("材質接線完成。")
```

---

### 第七階段 · 驗證並回報結果

流程結束後回報以下資訊：
- 高模名稱與原始面數
- 低模名稱與最終面數
- 減面百分比
- 所有已儲存貼圖的檔案路徑清單
- 執行過程中遇到的錯誤與解決方式

---

## 錯誤處理對照表

| 錯誤情況 | 處理方式 |
|----------|----------|
| 低模無 UV 圖層 | 自動執行 Smart UV Project（第四階段） |
| 輸出路徑不存在 | 以 `os.makedirs` 自動建立 |
| 烘焙結果全黑 | 將 `cage_extrusion` 調高至 0.1 或 0.2 |
| 高模與低模位置不重疊 | 警告使用者 — 兩者必須在相同世界座標位置 |
| 低模無材質 | 烘焙前自動建立新材質 |
| Cycles 無法使用 | 確認 Blender 版本；切換渲染引擎後重試 |

不可靜默略過任何貼圖類型，若無法烘焙必須明確回報原因。

---

## 完工確認清單

- [ ] 高模已保留至 HIGH Collection，未被修改
- [ ] 低模已放入 LOW Collection，並完成減面
- [ ] 低模具備有效的 UV 圖層
- [ ] 所有指定貼圖已烘焙（法線、漫射色、粗糙度、AO）
- [ ] 所有影像已儲存至輸出資料夾
- [ ] 低模材質已接上所有烘焙貼圖
- [ ] 最終面數已回報
