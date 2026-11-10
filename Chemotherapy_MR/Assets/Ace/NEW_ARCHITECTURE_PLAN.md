# 新架構設計計畫

## 核心思想

每個 Step 是獨立的 GameObject，掛上 `StepController`（顯示/文字/音效）
與一個 `StepHandler`（完成條件判斷）。

**物件狀態快照機制：**
- 教案開始時 → 記錄所有物品的初始狀態（供 Restart 使用）
- 第一次進入某個 Step → 記錄這個 Step 關心的物件當下狀態
- 再次進入同一個 Step（上一步回來）→ 偵測到有快照 → 先還原物件狀態，再正常執行

物件狀態不只包含 Transform，也應包含 active、parent、Rigidbody、Grabbable/互動鎖定等通用狀態。
材質、WipeZone 格子、液體濕/乾等「特定互動邏輯」則由各 Handler 的 `ResetState()` 負責。

**重要原則：Handler 不負責所有底層物件還原。**
Handler 主要負責「這一步怎樣開始、怎樣完成」。
通用物件狀態應交給 `StepObjectState` / `RuntimeObjectState` 這類統一系統處理，避免每個 Handler 都重複處理位置、active、剛體、抓取鎖定等細節。

**物件歸屬原則：所有可互動物件都是全局的，各 Step 的 Handler 透過 Inspector 拖入所需的物件參考。**

---

## 整體結構

```
TutorialManager（場景中一個）
└── Phase[]（Inspector 拖入各 Phase 的 MonoBehaviour）

TutorialPhase（每個 Phase 一個 GameObject）
└── StepController[]（Inspector 排列）
    └── 每個 Step GameObject
        ├── StepController        ← 文字、顯示物件、按鈕設定、Step 狀態快照
        ├── XxxStepHandler        ← 完成條件判斷、ResetState（材質/格子/active）
        ├── IStepCondition[]      ← 選填：完成前的有效性檢查（如「必須是濕的」）
        └── IStepLifecycle[]      ← 選填：跟著 Step 進出啟動/停止的輔助元件
```

---

## 核心類別

### StepEnterMode
職責：讓 StepController 與 Handler 知道這次進入 Step 的原因。

```csharp
public enum StepEnterMode
{
    Normal,     // 正常往下一步進入
    Previous,   // 按上一個步驟回來
    Restart,    // 整個教案重來後進入
    Jump        // Debug 或指定跳步驟；不保證前置流程狀態完整
}
```

`ResetState(mode)` 每次進入 Step 都會執行，確保防呆。
- **Normal**：執行基本清理（如 WipeZone.ResetZone()），不還原材質（前一步的結果要保留）
- **Previous / Restart**：完整還原（材質回乾、SetActive 恢復、UnlockInteraction 等）
- **Jump**：Debug / 開發測試用，可直接跳步驟；若前面步驟沒有真的完成，後續狀態可能需要手動補齊。

### TutorialManager
職責：Phase 切換、全局初始狀態快照、UI 便利入口。

```
[Inspector]
- trackedItems : GameObject[]   ← 所有教案中會被操作的物件

[執行]
- phases : TutorialPhase[]
- CurrentPhase : TutorialPhase
- _initialSnapshots : Dictionary<GameObject, StepObjectState>

+ Start()
    → 記錄所有 trackedItems 的初始狀態（_initialSnapshots）
    → GoToPhase(Phase1, StepEnterMode.Normal)

+ GoToPhase(phaseID, StepEnterMode mode = StepEnterMode.Normal)
+ RequestNext()       → CurrentPhase.RequestCurrentStepComplete()
+ RequestPrevious()   → CurrentPhase.PreviousStep()
+ DebugNextStep()     → CurrentPhase.DebugNextStep()
+ DebugGoToStep(phaseID, stepIndex) → GoToPhase / GoToStep(..., StepEnterMode.Jump)
+ RestartTutorial()
    → CurrentPhase.Exit()，確保目前 Step 的 Handler / Lifecycle 都被停止
    → 還原所有 trackedItems 至 _initialSnapshots
    → 清除所有 StepController 的步驟快照
    → GoToPhase(Phase1, StepEnterMode.Restart)

// UI 便利方法
+ SetInstruction(title, body, showNext, showPrevious)
+ ShowSubtitle(text)
+ PlayStepDone()
```

正式流程的 `RequestNext()` 不直接呼叫 `NextStep()`。
它只會要求目前 Step 嘗試完成，是否真的能前進仍由 `StepHandler`、`StepController`、`IStepCondition` 決定。
Debug Mode 若需要直接跳步驟，使用 `DebugNextStep()` / `DebugGoToStep()`，並以 `StepEnterMode.Jump` 進入目標 Step。

`RestartTutorial()` 一定要先呼叫目前 Phase 的 `Exit()`。
這樣正在執行的 Handler、Timer、WipeZone listener、AutoAdvance coroutine、Condition 監控等都會被正常停止，
避免重來後舊事件還殘留。

---

### TutorialPhase
職責：管理一條步驟序列，支援 Next / Previous / GoToStep。

```
- steps : StepController[]
- currentIndex : int

+ Enter(mode)          → GoToStep(0, mode)
+ Exit()               → steps[currentIndex].Exit()
+ RequestCurrentStepComplete() → steps[currentIndex].RequestComplete()
+ OnStepCompleted()   → NextStep()
+ NextStep()           → GoToStep(currentIndex + 1, Normal)，到底則 CompletePhase()
+ PreviousStep()       → GoToStep(currentIndex - 1, Previous)，到頭則無效
+ DebugNextStep()      → GoToStep(currentIndex + 1, Jump)
+ DebugGoToStep(index) → GoToStep(index, Jump)
+ GoToStep(index, mode)
    → 取消舊 Step.StepCompleted 訂閱
    → Exit 舊 Step
    → currentIndex = index
    → 訂閱新 Step.StepCompleted
    → Enter 新 Step
```

`NextStep()` 是 Phase 內部流程推進方法，正式流程只應該在目前 Step 觸發 `StepCompleted` 後呼叫。
UI 的 Next 按鈕、語音/面板事件或 Manager 的 `RequestNext()` 都不應直接呼叫 `NextStep()`，避免跳過 Handler 與 Condition。

`TutorialPhase` 是唯一負責訂閱 `StepCompleted` 並推進流程的地方。
`StepController` 不直接知道下一個 Step，也不直接呼叫 `TutorialManager`。

---

### StepController
職責：顯示管理、說明面板、音效、驅動 Handler、管理 Step 狀態快照。

```
[Inspector]
- titleText, bodyText
- showNextButton, showPreviousButton
- showObjects   : GameObject[]   ← Enter 時 SetActive(true)
- hideObjects   : GameObject[]   ← Enter 時 SetActive(false)
- blinkObjects  : GameObject[]   ← Enter 時閃爍
- snapshotObjects : GameObject[] ← 選填；回到此 Step 時需要恢復到當時狀態的物件
- stepAudio     : AudioClip

[內部]
- _handler         : IStepHandler       （GetComponent 自動取得）
- _conditions      : IStepCondition[]   （GetComponents 自動取得）
- _lifecycles      : IStepLifecycle[]   （GetComponents 自動取得；不包含 _handler 自己也可以）
- _stateSnapshot   : Dictionary<GameObject, StepObjectState>
- _hasSnapshot     : bool
- _isComplete      : bool               ← 防止 OnComplete 被多次觸發
- StepCompleted    : event Action

Enter(StepEnterMode mode)
  1. _isComplete = false
  2. 先取消舊的 Handler.OnComplete 訂閱，再重新訂閱 Handler.OnComplete → OnHandlerComplete()
  3. 若 _hasSnapshot == true
       → 還原 _stateSnapshot 裡所有物件的通用狀態（由 RuntimeObjectState 統一處理）
  4. Handler.ResetState(mode)           ← 還原材質、WipeZone、互動邏輯等 Handler 專屬狀態
  5. SetActive / 閃爍 / 音效 / 說明面板
  6. 若 _hasSnapshot == false
       → 合併 snapshotObjects 與 Handler.GetTrackedObjects()
       → 記錄這些物件的當下通用狀態 → _hasSnapshot = true
  7. 呼叫所有 IStepLifecycle.OnStepEnter(mode)
  8. Handler.OnStepEnter(mode)

RequestComplete()
  → Handler.RequestComplete()
  注意：這不是直接切下一步，只是要求目前 Handler 嘗試完成。

OnHandlerComplete()
  1. 若 _isComplete == true → return（防止重複觸發）
  2. 檢查所有 _conditions.IsMet()，若有任一不滿足 → return，不觸發 StepCompleted
  3. _isComplete = true
  4. 觸發 StepCompleted

Exit()
  1. 停止閃爍、隱藏 blinkObjects
  2. Handler.OnStepExit()
  3. 呼叫所有 IStepLifecycle.OnStepExit()
  4. 取消訂閱 Handler.OnComplete
  注意：_stateSnapshot 不清除（保留供下次回來使用）
```

`snapshotObjects` 是為了避免快照完全依賴 Handler。
例如某個說明 Step 沒有 Handler 追蹤物件，但回到該 Step 時仍需要把上一個互動 Step 改動過的物件復原，就可以直接在 Inspector 補進 `snapshotObjects`。

---

### IStepHandler（介面）
每種完成條件實作一個 MonoBehaviour，掛在 Step GameObject 上。

```csharp
public interface IStepHandler
{
    event Action OnComplete;

    // 回傳這個 Step 會移動/改變的物件，供 StepController 快照
    IEnumerable<GameObject> GetTrackedObjects();

    // 還原材質、WipeZone 格子、互動邏輯等 Handler 專屬狀態
    void ResetState(StepEnterMode mode);

    // 訂閱事件、啟動偵測（通用狀態已還原、ResetState 已執行後才呼叫）
    void OnStepEnter(StepEnterMode mode);

    // UI Next 或外部流程要求目前 Step 嘗試完成。
    // NextButtonHandler 會在這裡觸發 OnComplete；無法手動完成的 Handler 可以忽略。
    void RequestComplete();

    // 取消訂閱、停止偵測
    void OnStepExit();
}
```

---

### IStepCondition（介面）
選填的完成有效性檢查元件，掛在同一個 Step GameObject 上。
Handler 偵測到操作完成後，先觸發 `OnComplete`。
`StepController` 收到後再檢查所有 `IStepCondition`，全部滿足才真正通知 `TutorialPhase` 進入下一步。
這樣 Handler 不需要知道有哪些 Condition，Condition 可以由 Inspector 自由增減。

目前不做 `EnterCondition`。
能否進入下一個 Step 由線性流程保證：上一個 Step 真正完成後才會推進。
`IStepCondition` 只用來檢查「這次完成事件是否有效」，不拿來檢查「上一個 Step 是否完成」。

若 Condition 不滿足，`StepController` 不進下一步。
對一次性完成事件的 Handler，實作時要確保使用者重新操作後仍可再次觸發 `OnComplete`，避免卡死。

```csharp
public interface IStepCondition
{
    bool IsMet();
}
```

目前實作：
- **`ItemWetCondition`** — 監控指定物件的材質，自動控制 WipeZone 是否可擦拭
  - Inspector：`targetRenderer`、`wetMaterial`、`wipeZone`
  - `IsWet()` → `targetRenderer.sharedMaterial == wetMaterial`
  - `IStepCondition.IsMet()` → 委派給 `IsWet()`
  - 同時實作 `IStepLifecycle`
  - `IStepLifecycle.OnStepEnter()`：開始每幀監控材質，濕 → `wipeZone.SetWipeable(true)`，乾 → `wipeZone.SetWipeable(false)`
  - `IStepLifecycle.OnStepExit()`：停止監控，`wipeZone.SetWipeable(false)`
  - 這樣乾的墊子**在物理層面就無法清格子**，不會有格子被清光卻無法完成的問題

`PourOnTargetHandler` 與 `ItemWetCondition` 必須統一使用 `Renderer.sharedMaterial`。
如果一邊使用 `renderer.material`，Unity 可能產生材質 instance，導致 `sharedMaterial == wetMaterial` 判斷失敗。

---

### IStepLifecycle（介面）
選填的 Step 生命週期元件，掛在同一個 Step GameObject 上。
它適合用來做「進入 Step 開始監控、離開 Step 停止監控」這類輔助行為。

```csharp
public interface IStepLifecycle
{
    void OnStepEnter(StepEnterMode mode);
    void OnStepExit();
}
```

`IStepLifecycle` 不負責判斷 Step 是否完成。
完成判斷仍然由 `IStepHandler` 觸發，最後有效性檢查由 `IStepCondition.IsMet()` 決定。

---

## Step 物件狀態快照結構

```csharp
public struct StepObjectState
{
    public bool       activeSelf;
    public Transform  parent;
    public Vector3    localPosition;
    public Quaternion localRotation;
    public Vector3    localScale;

    public bool       hasRigidbody;
    public bool       isKinematic;
    public Vector3    linearVelocity;
    public Vector3    angularVelocity;

    public bool       hasGrabbable;
    public bool       grabbableEnabled;
    public bool       interactionLocked;
}
```

通用狀態由 `RuntimeObjectState` 工具統一保存/還原（包含 `interactionLocked` 邏輯）。
還原時若 `interactionLocked == true`，`RuntimeObjectState` 自動禁用 Grabbable 並設 isKinematic，
Handler 不需要重複處理這些細節。

材質、WipeZone 格子、PourableBottle 目前目標、CountdownTimer 剩餘時間等特殊狀態，
仍由對應 Handler 或元件自己的 reset 方法處理。

**快照對象的判斷原則：**
- 需要快照：使用者會拿起/移動的物件（水瓶、看護墊、抹布等）
- 不需要快照：純粹作為目標位置參考、本身不移動的物件（廢棄袋、WipeZone 的 GameObject、PlacementZone 本體等）
- `DisposeItemHandler` 追蹤 `item`（會被丟入袋的物件），不追蹤 `wasteBagTarget`（袋子位置固定不變）

### RuntimeObjectState 工具 API

`RuntimeObjectState` 負責統一處理通用物件狀態，供 `StepController`、Handler、掉落回復機制共用。
它對外可以維持 static API，但內部不要只靠 static dictionary 保存狀態。
需要在目標物件上取得或自動掛上 `RuntimeObjectStateHolder` component，保存 last legal pose、lock 狀態等物件自己的執行期資料。

```csharp
public static class RuntimeObjectState
{
    public static StepObjectState Capture(GameObject obj);
    public static void Restore(GameObject obj, StepObjectState state);

    public static void LockInteraction(GameObject obj);
    public static void UnlockInteraction(GameObject obj);

    public static void MarkLegalPose(GameObject obj);
    public static void RecoverToLegalPose(GameObject obj);
}
```

`LockInteraction()` / `UnlockInteraction()` 是給放置完成、丟棄完成、穿戴完成等 Handler 使用。
`MarkLegalPose()` / `RecoverToLegalPose()` 是給 `RecoverableItem` 與 `FallRecoveryZone` 使用。

```csharp
public sealed class RuntimeObjectStateHolder : MonoBehaviour
{
    public bool HasLegalPose { get; private set; }
    public StepObjectState LastLegalState { get; private set; }
    public bool InteractionLocked { get; private set; }
}
```

`RuntimeObjectStateHolder` 不放教學流程邏輯，只保存單一物件自己的 runtime 狀態。
這樣場景生命週期比純 static dictionary 穩定，也方便在 Inspector 檢查物件目前是否被鎖定或有合法回復點。

---

## Handler 種類（可重複使用）

| Handler | 完成條件 | GetTrackedObjects | ResetState 負責 |
|---|---|---|---|
| `NextButtonHandler` | 按下 Next | 空 | — |
| `AutoAdvanceHandler` | N 秒後自動 | 空 | — |
| `WearItemHandler` | WearableItem.OnWorn | wearable item | 依模式重設穿戴狀態 / UnlockInteraction |
| `PlaceItemsHandler` | 所有 PlacementZone 完成 | 每個 zone.ExpectedItem | 每個 zone.ResetZone() |
| `WipeZoneHandler` | WipeZone 完成擦拭 | requiredWiper | WipeZone.ResetZone()、SetWipeable(false) |
| `PourOnTargetHandler` | 水瓶倒到指定目標 | bottle, target | target 材質→dryMaterial |
| `DisposeItemHandler` | 手持物放開靠近廢棄袋 | item | SetActive(true)、UnlockInteraction |
| `TimerHandler` | CountdownTimer 結束 | 空 | Timer.Reset() |
| `CordonHandler` | CordonSystem 完成 | 空 | CordonSystem.ResetCordon() |

`CordonHandler` 的狀態全部交給 `CordonSystem.ResetCordon()` 管理，因此 `GetTrackedObjects` 可以維持空。
若未來 Cordon 拆成多個可獨立抓取的物件，再視情況把那些物件加入追蹤。

`NextButtonHandler` 是正式 Next 流程的入口。
UI 按鈕呼叫 `TutorialManager.RequestNext()`，最後會轉成目前 Step 的 `Handler.RequestComplete()`；
只有 `NextButtonHandler` 這類允許手動完成的 Handler 會在 `RequestComplete()` 中觸發 `OnComplete`。

---

## Previous Step 運作範例（Phase3）

```
狀態：正在 Step4_AbsorbLiquid（WipeZone 擦拭中）
按「上一步」→

  Step4.Exit()
    → WipeZoneHandler.OnStepExit()
         liquidWipeZone.SetWipeable(false)，移除 onWipeComplete listener

  Step3.Enter(Previous)
    → _hasSnapshot == true
         absorbPad1 和 waterBottleA 的通用狀態還原至第一次進入 Step3 時的狀態
    → PourOnTargetHandler.ResetState(Previous)
         absorbPad1 材質還原 → dryMaterial（undo 倒水的結果）
    → 說明文字、音效
    → PourOnTargetHandler.OnStepEnter(Previous)
         waterBottleA.SetTarget(absorbPad1Collider)，訂閱 OnPourStart
    （使用者重新操作倒水）
```

---

## Restart Tutorial 運作方式

```
RestartTutorial()
  → CurrentPhase.Exit()（停止目前 Step 的 Handler / Lifecycle / event listener）
  → 所有 trackedItems 還原至 TutorialManager._initialSnapshots（初始狀態）
  → 所有 StepController._hasSnapshot = false（清除步驟快照）
  → GoToPhase(Phase1, StepEnterMode.Restart)（Phase1 的 Step0 以 Restart 模式 Enter）
```

---

## 場景物件結構（範例：Phase 3）

```
Phase3_MaterialPrep  [TutorialPhase]
├── Step0_Intro          [StepController + NextButtonHandler]
├── Step1_PlaceItems     [StepController + PlaceItemsHandler]
├── Step2_IdentifySpill  [StepController + NextButtonHandler]
├── Step3_WetLiquidPad   [StepController + PourOnTargetHandler]
│     PourOnTargetHandler: bottle=WaterBottleA, target=AbsorbPad1, dryMat=pad_dry, wetMat=pad_wet
├── Step4_AbsorbLiquid   [StepController + WipeZoneHandler + ItemWetCondition]
│     WipeZoneHandler: wipeZone=LiquidWipeZone, requiredWiper=AbsorbPad1
│     ItemWetCondition: targetRenderer=AbsorbPad1, wetMaterial=pad_wet
├── Step5_DisposePad1    [StepController + DisposeItemHandler]
│     DisposeItemHandler: item=AbsorbPad1, wasteBagTarget=WasteBag
├── Step6_WetPowderPad   [StepController + PourOnTargetHandler]
│     PourOnTargetHandler: bottle=WaterBottleA, target=AbsorbPad2, dryMat=pad_dry, wetMat=pad_wet
├── Step7_WipePowder     [StepController + WipeZoneHandler + ItemWetCondition]
│     WipeZoneHandler: wipeZone=PowderWipeZone, requiredWiper=AbsorbPad2
│     ItemWetCondition: targetRenderer=AbsorbPad2, wetMaterial=pad_wet
├── Step8_DisposePad2    [StepController + DisposeItemHandler]
│     DisposeItemHandler: item=AbsorbPad2, wasteBagTarget=WasteBag
└── Step9_Complete       [StepController + NextButtonHandler]
```

---

## 與現有元件的關係

### 保留不動（被 Handler 呼叫）
- `WipeZone`、`PlacementZone`、`PourableBottle`
- `WearableItem`、`CordonSystem`、`CountdownTimer`
- `SubtitleDisplay`、`InstructionPanel`、`AudioManager`

### 移除 / 重寫
- `TutorialPhaseBase`、`Phase1~4` 各自的大型 switch 腳本
- `StepCheckpoint`、`SceneResetManager`
- `ICheckpointRestorable` 可以移除，或改成新版狀態介面，但不要保留舊的 Phase checkpoint 架構
- `ObjectStateRestorable` 不建議直接刪除能力，建議重寫成較簡化的 `RuntimeObjectState` / `StepObjectState` 工具
- `FallRecoverableObject`、`FallRecoveryTrigger` 的功能仍然需要，建議重寫成 `RecoverableItem` / `FallRecoveryZone`

### 必須保留的 UX 保護機制
- 物件完成操作後要能鎖定，避免再次拿起造成流程錯亂
- 物件掉落地板（y ≈ 0）：使用者自行撿起，不自動歸位
- 物件穿透地板（y < 0）：自動歸位至最後合法位置（`RecoverToLegalPose`）
  - 場景中設置兩層地板 Collider Trigger：
    - 上層（y ≈ 0）：不觸發回復，使用者可自行撿起
    - 下層（y < 0）：`FallRecoveryZone` 觸發 → `RecoverToLegalPose()`
  - `MarkLegalPose()` 呼叫時機：
    - `TutorialManager.Start()` 捕捉初始快照時
    - `StepController` 完成快照後（物件剛到位）
    - `PlacementZone.Snap()` 吸附完成後
- Restart 時要恢復初始狀態
- Previous Step 時要恢復到目標 Step 第一次進入時的狀態

---

## 腳本資料夾結構

```
Assets/Ace/Scripts/
├── Core/               ← 教學流程骨架
│   ├── TutorialManager.cs
│   ├── TutorialPhase.cs
│   └── StepController.cs
│
├── Interfaces/         ← 介面、列舉、資料結構（無 MonoBehaviour）
│   ├── IStepHandler.cs
│   ├── IStepCondition.cs
│   ├── IStepLifecycle.cs
│   ├── StepEnterMode.cs
│   └── StepObjectState.cs
│
├── Handlers/           ← 各種 IStepHandler 實作
│   ├── NextButtonHandler.cs
│   ├── AutoAdvanceHandler.cs
│   ├── WearItemHandler.cs
│   ├── PlaceItemsHandler.cs
│   ├── WipeZoneHandler.cs
│   ├── PourOnTargetHandler.cs
│   ├── DisposeItemHandler.cs
│   ├── TimerHandler.cs
│   └── CordonHandler.cs
│
├── Conditions/         ← 各種 IStepCondition 實作
│   └── ItemWetCondition.cs
│
├── Interactables/      ← 可互動物件元件（不屬於教學流程邏輯）
│   ├── WipeZone.cs
│   ├── PlacementZone.cs
│   ├── PourableBottle.cs
│   ├── WearableItem.cs
│   ├── CordonSystem.cs
│   ├── CordonReel.cs
│   ├── CordonPost.cs
│   └── CountdownTimer.cs
│
├── Runtime/            ← 通用物件狀態管理與保護機制
│   ├── RuntimeObjectState.cs   ← Capture / Restore / Lock / MarkLegalPose
│   ├── RuntimeObjectStateHolder.cs
│   └── FallRecoveryZone.cs     ← y < 0 觸發自動歸位
│
└── UI/                 ← 純 UI 元件
    ├── InstructionPanel.cs
    ├── SubtitleDisplay.cs
    ├── AudioManager.cs
    └── VideoPlayerUIController.cs
```

---

## 重做順序

1. `Interfaces/`：`StepEnterMode`、`IStepHandler`、`IStepCondition`、`IStepLifecycle`、`StepObjectState`
2. `Runtime/`：`RuntimeObjectStateHolder`、`RuntimeObjectState`（Capture / Restore / Lock / MarkLegalPose / RecoverToLegalPose）
3. `Core/`：`StepController` → `TutorialPhase` → `TutorialManager`
4. `Runtime/`：`FallRecoveryZone`（兩層地板 Trigger 架構）
5. `Handlers/`：`NextButtonHandler` → `WearItemHandler` → `PlaceItemsHandler` → `PourOnTargetHandler` → `WipeZoneHandler` → `DisposeItemHandler` → `AutoAdvanceHandler` → `TimerHandler` → `CordonHandler`
6. `Conditions/`：`ItemWetCondition`
7. 場景重建：Phase1（驗證架構）→ Phase2 → Phase3 → Phase4
