# ChemotherapyMR — MCP 連線與操作流程

> 本文件描述本專案在 Claude Code + MCP for Unity 環境下的標準連線流程、工具用法、已知限制與解法。
> 適用 Unity 6.4 + Meta XR SDK 85.0.0 + MCP for Unity skill。

---

## 1. 連線架構總覽

```
┌──────────────────┐   MCP Protocol   ┌──────────────────────┐
│  Claude Code     │ ───────────────► │  MCP for Unity Server │
│  (本對話視窗)     │                  │  (Unity Editor 內運行)│
└──────────────────┘                  └──────────────────────┘
        │                                       │
        │ 透過 tool calls / resources           │ Reflection / EditorAPI
        ▼                                       ▼
   skill: unity-mcp-skill              Unity Editor (PC 端)
   - tools-reference                   - 場景 / 物件 / 元件
   - workflows                         - C# script 編譯
   - resources-reference               - 控制台訊息
```

- **URI scheme**：`mcpforunity://` 開頭的資源都由 Unity 端提供
- **Skill 名稱**：`unity-mcp-skill`（位於 `~/.claude/skills/unity-mcp-skill`）
- **連線前提**：Unity Editor 必須已開啟且 MCP for Unity 套件已安裝並啟動

---

## 2. 標準工作循環（Resource-First）

任何操作前都遵循以下五步循環：

```
1. 檢查 Editor 狀態   → mcpforunity://editor/state
2. 理解場景結構       → mcpforunity://scene/gameobject-api
3. 找到目標物件       → find_gameobjects 或 scene resource
4. 執行動作          → manage_gameobject / manage_components / create_script ...
5. 驗證結果          → read_console / manage_camera(action="screenshot")
```

**核心原則**：先讀資源再呼叫工具，可避免大量盲操作。

---

## 3. 編輯器狀態檢查

在進行任何「會觸發編譯或場景變更」的操作前必檢：

```
mcpforunity://editor/state
```

關鍵欄位：

| 欄位 | 意義 | 處理方式 |
|------|------|---------|
| `is_compiling` | 是否正在編譯 | true 時等待，不要操作 |
| `is_domain_reload_pending` | 是否將 reload | true 時等待 |
| `ready_for_tools` | 是否可下指令 | 必須為 true |
| `blocking_reasons` | 阻塞原因 | 對症處理 |

---

## 4. 本專案常用操作流程

### 4.1 建立 / 修改腳本

```
1. create_script(path="Assets/Ace/Scripts/...", contents="...")
   ↓ 自動觸發 ImportAsset + RequestScriptCompilation
2. 輪詢 mcpforunity://editor/state，等 is_compiling == false
3. read_console(types=["error"], count=10)
4. 通過 → 接著掛元件 / 接線
```

> ⚠️ **不要再呼叫 `refresh_unity`** — `create_script` / `script_apply_edits` 已自動觸發。

### 4.2 場景物件接線（本專案最重要的場景）

當需要把多個 GameObject / Component 拖入 Inspector 欄位（特別是 `Step[]`、`PlacementZone[]` 這類陣列）時：

```
單一引用（非陣列）
└── 可用 instanceID 直接賦值
    manage_components(action="set_property", property_path="...", value=instanceID)

陣列引用（如 TutorialManager.phases、Phase.steps）
└── ✗ 無法用 MCP 直接賦值
└── ✓ 使用「臨時 MenuItem」解法（見第 5 節）
```

### 4.3 尋找場景物件

```
find_gameobjects(search_term="StepController", search_method="by_component", page_size=50)
   ↓
取得 instance_id
   ↓
mcpforunity://scene/gameobject/{instance_id}  ← 取得完整資料
```

### 4.4 多操作批次

```
batch_execute(
    commands=[
        {"tool": "manage_gameobject", "params": {...}},
        {"tool": "manage_components", "params": {...}},
        ...
    ],
    parallel=True,
    fail_fast=True  ← 接線流程建議開啟，避免半完成狀態
)
```

預設上限 25 條，Unity MCP Tools 視窗可調至 100。

---

## 5. 本專案 MCP 已知限制與解法

### 5.1 `execute_code` 不可用

**原因**：Windows MAX_PATH 限制（260 字元）
**狀況**：MCP for Unity 寫入臨時編譯目錄路徑過長
**替代**：所有需要執行任意 C# 的操作都改用「臨時 MenuItem 腳本」

### 5.2 陣列引用無法用 set_property 賦值

**狀況**：
- `TutorialManager.phases` (TutorialPhase[])
- `TutorialPhase.steps` (StepController[])
- `PlaceItemsHandler.zones` (PlacementZone[])
- `StepController.showObjects` / `hideObjects` / `blinkObjects` (GameObject[])

**解法 — 臨時 Editor MenuItem 腳本**：

```csharp
// Assets/Ace/Editor/TempWiring.cs（操作完即刪）
using UnityEditor;
using UnityEngine;

public static class TempWiring
{
    [MenuItem("Tools/Temp/Wire Phase1")]
    public static void WirePhase1()
    {
        var phase = GameObject.Find("Phase1").GetComponent<TutorialPhase>();
        var steps = new[]
        {
            GameObject.Find("Step1").GetComponent<StepController>(),
            GameObject.Find("Step2").GetComponent<StepController>(),
        };
        var so = new SerializedObject(phase);
        so.FindProperty("steps").arraySize = steps.Length;
        for (int i = 0; i < steps.Length; i++)
            so.FindProperty("steps").GetArrayElementAtIndex(i).objectReferenceValue = steps[i];
        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(phase);
        AssetDatabase.SaveAssets();
    }
}
```

**完整流程**：

```
1. create_script(...) 建立 TempWiring.cs（必須放 Assets/.../Editor/）
2. 等編譯完成
3. execute_menu_item(menu_path="Tools/Temp/Wire Phase1")
4. read_console 確認無錯誤
5. 開啟場景檢查 Inspector
6. delete_script(...) 刪除 TempWiring.cs
```

### 5.3 元件單一引用 OK

非陣列的單一引用可直接用 instanceID：

```python
manage_components(
    action="set_property",
    target=stepControllerID,
    component="StepController",
    property_path="m_Handler",
    value=handlerInstanceID  # 單一 component 引用 OK
)
```

---

## 6. 視覺驗證

本專案是 MR 教學，UI 與物件位置非常重要，定期截圖驗證：

```
# 主相機視角
manage_camera(action="screenshot", camera="MainCamera",
              include_image=True, max_resolution=512)

# 環場 6 視角（檢查場景整體佈局）
manage_camera(action="screenshot", batch="surround",
              view_target="TutorialRoot", max_resolution=256)

# 編輯器視角（含 Gizmo / wireframe，檢查 trigger collider 等）
manage_camera(action="screenshot", capture_source="scene_view",
              view_target="WipeZone", include_image=True)
```

---

## 7. 錯誤恢復對照表

| 症狀 | 可能原因 | 處理 |
|------|---------|------|
| Tool 回傳 `busy` | 編譯中 | 等待，輪詢 editor/state |
| `stale_file` 錯誤 | 檔案 SHA 已變 | `get_sha` 取新值後重試 |
| 連線中斷 | Domain reload | 等 ~5 秒，重新連線 |
| 指令靜默失敗 | 多 Unity instance 中走錯實例 | `set_active_instance` |
| MenuItem 找不到 | 腳本未編譯完 / 路徑錯 | 等編譯，確認 `[MenuItem]` 路徑 |
| 陣列賦值無效 | 走了 set_property | 改用 MenuItem 解法 |

---

## 8. 本專案 MCP 操作 Checklist

接線新 Phase 時的標準流程：

- [ ] 讀 `mcpforunity://editor/state` 確認可操作
- [ ] `find_gameobjects` 取得所有 Step / Handler / Zone 的 instanceID
- [ ] 單一引用欄位：用 `manage_components.set_property` + instanceID 賦值
- [ ] 陣列引用欄位：
  - [ ] 建立 `Assets/Ace/Editor/TempWiring.cs`
  - [ ] 等編譯完成 → `read_console` 無錯誤
  - [ ] `execute_menu_item` 執行接線
  - [ ] 開啟場景 Inspector 抽查
  - [ ] `delete_script` 刪除臨時腳本
- [ ] 儲存場景：`execute_menu_item("File/Save")`
- [ ] 截圖驗證：`manage_camera(action="screenshot")`

---

## 9. 參考資源

- Skill 主文件：`~/.claude/skills/unity-mcp-skill/SKILL.md`
- 工具完整參考：`~/.claude/skills/unity-mcp-skill/references/tools-reference.md`
- 資源完整參考：`~/.claude/skills/unity-mcp-skill/references/resources-reference.md`
- 工作流程範例：`~/.claude/skills/unity-mcp-skill/references/workflows.md`
- 專案進度：[.shared-ai-context.md](../../../.shared-ai-context.md)
- 架構設計：[ARCHITECTURE.md](ARCHITECTURE.md)
