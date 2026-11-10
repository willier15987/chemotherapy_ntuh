# Restart / Previous Step / UX 改動計畫

> ⚠️ **已過時（2026-10-21）**：本文是舊 Phase/checkpoint 架構時期的規格，相關腳本已刪除。
> 現行做法見 [NEW_ARCHITECTURE_PLAN.md](NEW_ARCHITECTURE_PLAN.md) 與 [ARCHITECTURE.md](ARCHITECTURE.md)，僅保留作為需求背景參考。

本文是後續實作「整個教案重來」、「上一步」、「操作完成後鎖定物件」、「物件掉落回復」的工作規格。  
實作時以此文件為準，避免開發過程中目標漂移或誤改不相關功能。

## 目標摘要

本次改動要完成四件事：

1. **整個教案重來**
   - 任意時間可回到教案初始狀態。
   - 所有可互動物件、UI、字幕、音訊、影片、計時器、Phase/Step 狀態都必須恢復。

2. **上一步功能**
   - Phase 內可回到上一個 Step 的開始狀態。
   - Phase 2 既有影片/動畫導覽模式要保留。
   - Phase 1/3/4 這類互動型流程要透過 checkpoint 還原物件與內部狀態。
   - 跨 Phase 上一步先以「回到前一 Phase 開頭」作為預設設計，除非後續明確需要完整跨 Phase step checkpoint。

3. **操作完成後鎖定物件**
   - 當某步驟的物件完成操作後，物件要停止物理掉落並禁止再次抓取。
   - 例如 Phase 1 警告牌放好後，應該吸附、鎖住、不能再拿起來。
   - Phase 3/4 已完成使用或丟棄的物件，也要避免被再次操作造成流程錯亂。

4. **掉落回復保護**
   - 在地板下方可放置一個 trigger collider。
   - 物件若碰到此 collider 時，自動回到最近一次合法位置或初始位置。
   - 避免物件穿過地板後消失或掉到無法拿取的位置。

## 不做的事

本次不處理下列項目，除非後續另開需求：

- 不重寫整套 Phase 流程架構。
- 不改教案文字內容。
- 不改模型、美術、動畫、音訊素材本身。
- 不做完整時間倒流系統。
- 不做所有 Unity 物件的全場景自動序列化快照。

## 功能語意定義

### Restart 的語意

Restart = 回到整個教案剛開始前的初始狀態。

應包含：

- `TutorialManager.CurrentPhaseID` 回到 `Phase1_InitialResponse`
- `CurrentPhase` 重新進入 Phase 1
- 所有 Phase 的 coroutine 停止
- 所有已訂閱事件移除
- 所有 checkpoint 清除
- 所有教案物件回到初始位置、旋轉、父物件、active 狀態、物理狀態與互動狀態
- UI 面板回到 Phase 1 Intro
- 字幕隱藏或顯示 Phase 1 Intro 字幕
- 音訊停止並準備播放 Phase 1 語音
- VideoPlayer 停止並回到 `time = 0`
- CountdownTimer 停止並重設
- WipeZone / PlacementZone / CordonSystem 等子系統恢復初始狀態

### Previous Step 的語意

Previous Step = 回到上一個 Step 的開始狀態。

範例：

- 從 Phase 3 `DisposeLiquidPad` 按上一步，回到 `AbsorbLiquid` 剛開始時，吸水墊、WipeZone、提示、事件監聽都恢復到該步開始狀態。
- 從 Phase 4 `WipeBleach` 按上一步，回到 `WetClothBleach` 剛開始時，抹布 2、漂白水瓶、材質、事件狀態都恢復到該步開始狀態。

設計原則：

- 還原時不只是改 `currentStep`。
- 必須還原該 Step 涉及的物件快照與 Phase 內部狀態。
- 還原後要重新接上該 Step 需要的事件 listener。
- 還原後 UI/字幕/提示要顯示該 Step 的內容。

### Step checkpoint 的建立時機

Step checkpoint 必須代表「該 Step 剛準備好、但使用者尚未操作前」的狀態。

固定流程：

```text
EnterStep(step, Normal)
→ 完成 deterministic setup
   - 顯示/隱藏該 Step 需要的物件
   - Reset 該 Step 需要的 WipeZone / PlacementZone / CordonSystem 等
   - 設定材質、active 狀態、Grabbable、Rigidbody、Collider
   - 更新 UI / 字幕 / 提示
→ CaptureStepCheckpoint(step)
→ 建立 runtime effect
   - 訂閱事件 listener
   - 啟動 coroutine
   - 啟動 timer
   - 播放語音/影片/動畫
```

注意：

- 語音播放狀態、閃爍 coroutine、事件 listener、timer 正在倒數這類 runtime effect **不應該被當成 checkpoint 狀態本身**。
- 從 checkpoint 還原時，先恢復狀態，再透過 `EnterStep(step, Restored)` 重新建立該 Step 需要的 runtime effect。
- 若某 Step 的語意需要「還原後不要重播語音/影片」，由 `StepEnterMode.Restored` 分流處理，不要改 checkpoint capture 時機。

### 操作完成後鎖定的語意

完成操作後的物件，除非後續 Step 明確需要再次操作，否則要進入 Locked 狀態。

Locked 狀態應包含：

- `Grabbable.enabled = false`
- `Rigidbody.isKinematic = true`
- 清除速度與角速度
- 必要時關閉或調整 collider
- 保持在完成位置或指定吸附位置

### 掉落回復的語意

可抓取物件碰到下方回復 trigger 時：

- 若物件有最近一次合法位置，回到最近一次合法位置。
- 否則回到初始位置。
- 清除 rigidbody 速度與角速度。
- 若物件原本被鎖定，不應解除鎖定。
- 若物件正在被抓取，避免立即傳送造成手部互動異常；可在放手後回復，或只處理未被抓取狀態。

## 建議新增架構

### 1. Checkpoint 介面

新增通用介面，供可還原元件實作：

```csharp
public interface ICheckpointRestorable
{
    object CaptureState();
    void RestoreState(object state);
}
```

用途：

- 讓不同元件用自己的方式儲存狀態。
- 通用物件可以記 Transform / Rigidbody / Collider / Renderer / Grabbable。
- 特殊系統如 `WipeZone`、`PlacementZone`、`CordonSystem` 可以記自己的內部欄位。

### 2. 通用物件狀態元件

新增 `ObjectStateRestorable`，掛在會被玩家操作或流程改動的物件上。

應記錄：

- `transform.parent`
- `transform.localPosition`
- `transform.localRotation`
- `transform.localScale`
- `gameObject.activeSelf`
- `Rigidbody.isKinematic`
- `Rigidbody.linearVelocity`
- `Rigidbody.angularVelocity`
- `Collider.enabled`
- `Renderer.enabled`
- `Renderer.sharedMaterial`（固定用 `sharedMaterial`，不用 `renderer.material`，避免每次存取產生 instance 洩漏）
- `Oculus.Interaction.Grabbable.enabled`
- 物件是否 Locked
- 最近一次合法位置

> **注意**：Phase4 抹布、水瓶 B 的動態材質切換（乾／水濕／漂白水濕）**不透過 `ObjectStateRestorable` 管理**，改由 Phase4 的 `CapturePhaseState()` 直接記 `Material` reference。`ObjectStateRestorable` 只負責靜態初始快照。

### 3. Step Checkpoint

在 `TutorialPhaseBase` 增加 Step checkpoint 管理。

概念資料結構：

```csharp
public sealed class StepCheckpoint
{
    public int stepIndex;
    public List<ComponentCheckpoint> componentStates;
    public PhaseStateBase phaseState;
}
```

`componentStates` 保存每個 `ICheckpointRestorable` 的狀態。  
`phaseState` 保存 Phase 自己的內部狀態，例如計數器、wasHeld flag、材質階段等。

#### Restore 前的 runtime 清理

`RestoreStepCheckpoint(checkpoint)` 不可以只做資料還原。還原前必須先清掉目前 Step 的暫態執行內容，避免還原後被舊 coroutine 或舊 listener 推進流程。

固定流程：

```text
RestoreStepCheckpoint(checkpoint)
→ ClearCurrentStepRuntime()
   - StopAllCoroutines()
   - 移除目前 Step 的事件 listener
   - 停止 timer / video / pour target 等暫態行為
   - 停止或重設當前 Step 的提示閃爍
→ Restore checkpoint
→ currentStep = checkpoint.stepIndex
→ EnterStep(currentStep, Restored)
```

`ClearCurrentStepRuntime()` 應該是每個 Phase 可覆寫的清理入口，負責移除該 Phase 目前 Step 可能註冊的事件。  
只靠 `StopAllCoroutines()` 不夠，因為 UnityEvent listener 不會因 coroutine 停止而消失。

#### Restore 順序

checkpoint 還原必須固定順序，避免低階物件狀態與高階系統狀態互相覆蓋。

固定順序：

```text
1. 低階物件狀態
   - Transform
   - Active
   - Rigidbody
   - Collider
   - Grabbable
   - Renderer

2. 高階系統狀態
   - PlacementZone
   - WipeZone
   - CordonSystem
   - CountdownTimer
   - WearableItem
   - PourableBottle

3. Phase 內部狀態
   - currentStep
   - count
   - wasHeld
   - material phase
```

原因：

- 若先還原 `PlacementZone`，再還原物件的 `Grabbable.enabled`，可能把已鎖定物件意外解鎖。
- 若先還原 Phase state，再還原系統 state，Phase 內部計數可能與實際物件狀態不一致。
- 因此 `TutorialPhaseBase` 的 checkpoint 還原器需要能區分「通用物件 restorable」與「特殊系統 restorable」，或至少用 Inspector 清單順序明確保證還原順序。

### 4. Phase 內部狀態快照

新增 `PhaseStateBase` 抽象類別作為所有 Phase 狀態的基底型別：

```csharp
public abstract class PhaseStateBase { }
```

`TutorialPhaseBase` 提供兩個 virtual 方法，使用具體型別簽名而非 `object`，避免呼叫端需要額外型別判斷：

```csharp
protected virtual PhaseStateBase CapturePhaseState() => null;
protected virtual void RestorePhaseState(PhaseStateBase state) { }
```

各 Phase 視需要覆寫，並定義自己的具體 State 類別（繼承 `PhaseStateBase`）：

- Phase 1（`Phase1State : PhaseStateBase`）：
  - `signPlaceCount`
  - `signObjs`（`List<GameObject>` 快照）
  - `waitingForNext`
  - `currentStep`

- Phase 3（`Phase3State : PhaseStateBase`）：
  - `placedCount`
  - `absorbWasHeld`
  - `wetClothWasHeld`
  - `currentStep`

- Phase 4（`Phase4State : PhaseStateBase`）：
  - `cloth1WasHeld`
  - `cloth2WasHeld`
  - `waterBottleBActiveMat`（`Material` reference，非 instance）
  - `currentStep`

各 Phase 的 `RestorePhaseState(PhaseStateBase state)` 直接用具體型別轉型（`(Phase1State)state`）；型別錯誤時會明確拋出例外，不會靜默失敗。

### 5. Step 進入模式

目前各 Phase 多半是：

```csharp
EnterStep(step);
```

建議改成：

```csharp
EnterStep(step, StepEnterMode mode);
```

或簡化為：

```csharp
EnterStep(step, bool restored = false);
```

用途：

- 正常前進時，可以播放語音、重置區域、執行初始邏輯。
- 從 checkpoint 還原時，要避免把剛還原的狀態又重置掉。
- 兩種模式都必須更新 UI、字幕、提示與事件 listener。

建議 enum：

```csharp
public enum StepEnterMode
{
    Normal,
    Restored,
    Restart
}
```

## 預計新增或修改的檔案

### 新增檔案

| 檔案 | 用途 |
| --- | --- |
| `Assets/Ace/Scripts/ICheckpointRestorable.cs` | checkpoint 介面。 |
| `Assets/Ace/Scripts/ObjectStateRestorable.cs` | 通用 GameObject 狀態快照與還原。 |
| `Assets/Ace/Scripts/SceneResetManager.cs` | 管理全教案初始狀態與 Restart。 |
| `Assets/Ace/Scripts/FallRecoveryTrigger.cs` | 掛在地板下方 trigger collider，用來通知物件回復。 |
| `Assets/Ace/Scripts/FallRecoverableObject.cs` | 掛在可掉落物件上，保存初始/最近合法位置並執行回復。 |

### 修改檔案

| 檔案 | 預計修改 |
| --- | --- |
| `TutorialManager.cs` | 新增 Restart API、Previous API 整合、清理 UI/Audio/Video/Timer 的入口。 |
| `TutorialPhaseBase.cs` | 新增 checkpoint stack、Capture/Restore phase state、Step enter mode、共用 Previous 行為。 |
| `Phase1_InitialResponse.cs` | 接入 checkpoint、修正警告牌完成後鎖定、支援 Previous、Restart 清理事件。 |
| `Phase2_PPEDonning.cs` | 保留既有上一步，改接共用 API 時避免破壞影片/動畫流程。 |
| `Phase3_MaterialPrep.cs` | 接入 checkpoint、支援互動步驟 Previous、物件完成後鎖定。 |
| `Phase4_Decontamination.cs` | 接入 checkpoint、支援互動步驟 Previous、倒水/材質/計時器還原。 |
| `PlacementZone.cs` | 實作 `ICheckpointRestorable`，支援 `IsPlaced`、visual、物件鎖定狀態還原；同時支援 Phase 3 器材放置與 Phase 1 警告牌放置，警告牌可用 `placementAnchor` 指向實際吸附點。 |
| `WipeZone.cs` | 實作 `ICheckpointRestorable`，支援 cells、cleanedCount、IsComplete、cellObjects 顯示還原。 |
| `CordonSystem.cs` | 實作 `ICheckpointRestorable` 或強化 `ResetCordon()`，還原 line positions、post state、流程 index。 |
| `CordonPost.cs` | 視需要支援狀態快照，或由 `CordonSystem` 統一管理。 |
| `WearableItem.cs` | 實作重置/還原已穿戴狀態，避免只還原 Transform 但 `isWorn` 仍為 true。 |
| `PourableBottle.cs` | 支援清除 target、停止粒子、還原 `_isTilted` / `_isPouring`。 |
| `CountdownTimer.cs` | 支援目前剩餘時間快照，Restart 時停止/重設。 |
| `SubtitleDisplay.cs` | Restart/Previous 時可立即隱藏或重設 alpha。 |
| `AudioManager.cs` | 新增 Stop API。 |
| `VideoPlayerUIController.cs` | 新增 Reset/Stop API，或實作 checkpoint。 |

## Phase 目標行為

### Phase 1

必須修正：

- 警告牌放置完成後不可再抓取。
- 警告牌吸附到指定點後不可掉落。
- 若未完成前掉落到地板下，能回到初始或最近合法位置。
- 上一步要能從 `PullCordon` 回到 `PlaceWarning`，並恢復警告牌放置狀態。
- `CordonSystem` 上一步/重來時要清掉線段與 post 狀態。
- Phase 1 警告牌改用 `PlacementZone`，由 `ItemPlaced` 回報完成、吸附並鎖定物件。
- Phase1 的 `CapturePhaseState()` 必須包含 `signPlaceCount` 與已完成的 `PlacementAnchor` 快照，避免回上一步時重複計數。

### Phase 2

**明確邊界**：Phase 2 的「上一步」是影片導覽邏輯，**與 checkpoint 機制完全無關**。

- Phase 2 完全覆寫 `OnPreviousRequested()`，不建立 checkpoint stack，不呼叫 `base.TryGoPreviousStep()`。
- Phase 2 的上一步 = 播放上一段影片 + 觸發 Avatar 動畫，實作方式維持現有邏輯。
- 接入共用 Previous 入口（`TutorialManager.RequestPreviousStep()` → `CurrentPhase.OnPreviousRequested()`）時，Phase 2 透過覆寫自行處理，Manager 不需要感知差異。

### Phase 3

必須支援：

- 放置器材完成後該器材鎖定。
- `PlacementZone` 可被 checkpoint 還原。
- `WipeZone` 可被 checkpoint 還原。
- 吸水墊、濕抹布丟棄後鎖定或隱藏，不可再抓。
- 上一步能回到上一互動步驟的開始狀態。

### Phase 4

必須支援：

- 倒水後材質狀態可還原。
- 抹布完成該步後依流程鎖定或切換材質。
- `WipeZone` 在清水/漂白水兩段都可還原。
- `CountdownTimer` 可停止、重設、從 checkpoint 還原。
- 上一步能回到上一互動步驟的開始狀態。

### Phase 5 / Phase 6

後續新 Phase 應直接遵守本架構：

- 每個 Step 明確定義會動到的 restorable 物件。
- 使用 `EnterStep(step, mode)`。
- 完成操作後鎖定物件。
- 支援 `CapturePhaseState()` / `RestorePhaseState()`。
- 不直接依賴全場景掃描來推測狀態。

## 實作順序

### 階段 1：基礎 Reset / Lock / Fall Recovery

1. 新增 `ICheckpointRestorable`。
2. 新增 `ObjectStateRestorable`。
3. 新增物件鎖定 API，例如：

```csharp
public void LockInteraction();
public void UnlockInteraction();
```

4. 新增 `FallRecoverableObject`。
5. 新增 `FallRecoveryTrigger`。
6. 在幾個高風險物件上先接：
   - 警告牌
   - N95 口罩
   - 吸水墊
   - 濕抹布
   - 水瓶
   - 漂白錠罐

驗收：

- 警告牌放好後不能再拿起。
- 物件掉到地板下 trigger 後會回到合法位置。
- 鎖定物件碰到 trigger 不會被錯誤解鎖。

### 階段 2：Restart

1. 新增 `SceneResetManager`。
2. 啟動時 capture 初始狀態。
3. `TutorialManager` 新增 `RestartTutorial()`。
4. Restart 時依序：

```text
CurrentPhase.OnPhaseExit()
CurrentPhase = null                ← 避免後續 GoToPhase 再次呼叫同一個 Phase 的 OnPhaseExit()
Stop UI / Subtitle / Audio / Video / Timer
SceneResetManager.ResetAll()
Clear all phase checkpoints
CurrentPhaseID = TutorialPhaseID.None   ← 必須先重設，否則 GoToPhase 同 Phase 時會被擋住
GoToPhase(Phase1_InitialResponse)
```

注意：

- 目前 `GoToPhase()` 內部會呼叫 `CurrentPhase?.OnPhaseExit()`。
- 因此 Restart 若已手動呼叫 `CurrentPhase.OnPhaseExit()`，必須在 `GoToPhase()` 前把 `CurrentPhase = null`。
- 另一種可接受做法是新增 `GoToPhase(phaseID, skipExit: true)` 或 `ForceGoToPhase()`，讓 Restart 不會 double exit。
- 不可讓同一個 Phase 在一次 Restart 流程中執行兩次 `OnPhaseExit()`，否則可能重複移除 listener、重複 stop coroutine，或造成狀態清理順序難以追蹤。

驗收：

- 任意 Phase 按 Restart，都回到 Phase 1 Intro。
- 可互動物件回到初始位置。
- 已完成的 WipeZone / PlacementZone / CordonSystem 都回到初始狀態。
- 沒有重複事件導致按一次跳兩步。

### 階段 3：TutorialPhaseBase checkpoint 架構

1. 在 `TutorialPhaseBase` 實作 checkpoint stack。
2. 定義 `CaptureStepCheckpoint(stepIndex)`。
3. 定義 `RestoreStepCheckpoint(checkpoint)`。
   - 第一段必須呼叫 `ClearCurrentStepRuntime()`，其中至少包含 `StopAllCoroutines()` 與目前 Step 的事件 listener 清理。
   - 這是為了確保 `BlinkRenderers`、`AutoAdvanceAfter`、UnityEvent listener 等暫態內容不會在還原後繼續觸發推進。
4. 定義共用 `RequestPreviousStep()` 或 `TryGoPreviousStep()`。
5. 新增 `CapturePhaseState()` / `RestorePhaseState(PhaseStateBase)` virtual。
6. 新增 `PhaseStateBase` 抽象類別。

驗收：

- Phase 可保存 Step 開始狀態。
- 還原後能恢復 Transform / Active / Rigidbody / Grabbable / Renderer 基本狀態。
- Phase 可額外保存自己的內部欄位。
- 還原後不會因殘餘 coroutine 自動推進步驟。

### 階段 4：Phase 1/2/3/4 接入 Previous

建議順序：

1. Phase 1：處理警告牌與 Cordon（無影片/動畫複雜度，最適合驗證 checkpoint 機制正確性）。
2. Phase 2：接 API，Phase 2 完全覆寫 `OnPreviousRequested()`，保持影片導覽行為，不接 checkpoint stack。
3. Phase 3：處理 PlacementZone、WipeZone、丟棄偵測。
4. Phase 4：處理 PourableBottle、材質、WipeZone、CountdownTimer。

驗收：

- 每個 Phase 內從任何 Step 按上一步，不會卡住。
- 上一步後 UI / 字幕 / 提示 / 事件 listener 正確。
- 上一步後再下一步，可以重新完成該步。

### 階段 5：整理與防呆

1. 檢查所有事件訂閱/移除是否成對。
2. 檢查所有 coroutine 是否在 Exit/Restart/Restore 時停止。
3. 檢查 `stepGroups` index 與 Step enum 是否一致。
4. 檢查 null reference 防護。
5. 補 Debug log，必要時保留但不要過度洗 console。

## 測試清單

### Restart 測試

- Phase 1 戴上口罩後 Restart。
- Phase 1 放好一個警告牌後 Restart。
- Phase 1 警戒線拉到一半後 Restart。
- Phase 2 播放影片中 Restart。
- Phase 3 放好部分器材後 Restart。
- Phase 3 擦拭到一半後 Restart。
- Phase 4 倒水後 Restart。
- Phase 4 倒數中 Restart。

### Previous 測試

- Phase 1：`WearMask` 往前/往後。
- Phase 1：`PlaceWarning` 完成後上一步再重做。
- Phase 1：`PullCordon` 拉到一半上一步。
- Phase 2：影片步驟上一步。
- Phase 3：`PlaceItems` 完成部分或全部後上一步。
- Phase 3：`AbsorbLiquid` 擦拭到一半上一步。
- Phase 3：`DisposeLiquidPad` 上一步。
- Phase 4：`WetCloth` 倒水後上一步。
- Phase 4：`WipeClean` 擦拭到一半上一步。
- Phase 4：`AddBleach` 後上一步，水瓶 B 材質要還原。
- Phase 4：`WaitDeactivate` 倒數中上一步。

### UX 鎖定測試

- 警告牌放好後不能抓取。
- 器材放置完成後不能再次抓取。
- 丟棄的抹布/吸水墊不能再次抓取或亂飛。
- 鎖定後 Rigidbody 不再受重力掉落。

### 掉落回復測試

- 未鎖定可抓物件掉到地板下 trigger，回到初始或合法位置。
- 已鎖定物件掉到 trigger，不應解除鎖定。
- 手正在抓物件時碰到 trigger，不應造成手部互動爆掉。
- 物件回復後速度為 0，不會繼續彈飛。

## 風險與處理方式

| 風險 | 處理 |
| --- | --- |
| 還原後事件 listener 重複，導致一步跳兩次 | 所有事件訂閱集中在 `EnterStep`，移除集中在 `ExitStep`，Restart/Restore 也要先清。 |
| 還原 Transform 但內部狀態沒還原 | 特殊元件實作 `ICheckpointRestorable`，不要只靠通用 Transform 快照。 |
| 材質使用 `renderer.material` 造成 instance 洩漏 | `ObjectStateRestorable` 固定使用 `sharedMaterial`；Phase4 動態材質改由 `CapturePhaseState()` 記 `Material` reference，不走通用元件。 |
| Restart 時同一個 Phase 被 exit 兩次 | 手動 `CurrentPhase.OnPhaseExit()` 後必須設 `CurrentPhase = null`，或提供 `skipExit` / `ForceGoToPhase()` 路徑。 |
| checkpoint 抓到錯誤時間點的狀態 | checkpoint 固定在 Step deterministic setup 完成後、使用者互動前建立；runtime effect 不納入 checkpoint。 |
| 還原後殘餘 coroutine 自動推進剛還原的步驟 | `RestoreStepCheckpoint()` 第一段必須呼叫 `ClearCurrentStepRuntime()`，不只 stop coroutine，也要清 listener。 |
| 還原順序互相覆蓋 | 固定先還原低階物件，再還原高階系統，最後還原 PhaseState。 |
| Grabbable / Rigidbody / Collider 狀態不同步 | 物件鎖定與解鎖統一走 `ObjectStateRestorable` API。 |
| Step enum、文字陣列、stepGroups index 不一致 | 每個 Phase 改完後逐步測試，文件中要求三者同步。 |
| Previous 還原時重新播放語音或重置剛還原的狀態 | 使用 `StepEnterMode.Restored` 分流。 |
| Restart 時 `GoToPhase` 被同 Phase 判斷擋住 | `RestartTutorial()` 在 `GoToPhase` 前先將 `CurrentPhaseID` 重設為 `TutorialPhaseID.None`。 |
| 跨 Phase 上一步太複雜 | 第一版只支援回前一 Phase 開頭，完整跨 Phase checkpoint 後續再評估。 |

## 完成標準

本次功能完成時，應達到：

- `TutorialManager` 有清楚的 Restart API。
- Phase 內 Previous 有通用 checkpoint 架構，不是每個 Phase 各自硬寫一套。
- Phase 1/2/3/4 都可在主要 Step 使用上一步。
- 操作完成的物件不會再被誤拿、掉落或影響後續流程。
- 掉到地板下的可操作物件會回復。
- Phase 5/6 可直接依照此架構開發，不需要再另設一套上一步/重來邏輯。
