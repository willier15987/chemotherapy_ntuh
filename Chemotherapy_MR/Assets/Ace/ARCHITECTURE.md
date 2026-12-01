# Assets/Ace 架構說明

本文描述 `Assets/Ace` 目前實際的程式與場景架構（2026-11-02 更新）。
設計理由與完整規格見 [NEW_ARCHITECTURE_PLAN.md](NEW_ARCHITECTURE_PLAN.md)；MCP 操作方式見 [MCP_WORKFLOW.md](MCP_WORKFLOW.md)。

## 專案背景

- 化療藥品溢灑處理 MR 教學，目標裝置 Meta Quest 3（Passthrough + Hand Tracking）
- Unity `6000.4.0f1`、URP `17.4`、Meta XR SDK `85.0.0`、OpenXR
- 主場景：`Assets/Ace/Scene/NewLesson.unity`（Build Settings 唯一場景）
- `Main.unity` 只是倒水測試場景
- 主要程式在 `Ace.Tutorial` namespace；`AudioManager`、`LiquidController`、`UIHandler`、`UIStepController`、`WipeBox` 目前在 global namespace

## 目錄分工

| 路徑 | 用途 |
| --- | --- |
| `Scripts/Core` | 教學流程骨架：`TutorialManager`、`TutorialPhase`、`StepController`；溢灑類型 `SpillScenario`、`ScenarioStep` |
| `Scripts/Interfaces` | `IStepHandler`、`IStepCondition`、`IStepLifecycle`、`StepEnterMode`、`StepObjectState` |
| `Scripts/Handlers` | 各種 Step 完成條件（9 個可重用 Handler） |
| `Scripts/Conditions` | 完成有效性檢查（`ItemWetCondition`） |
| `Scripts/Lifecycles` | 跟著 Step 進出的輔助元件（`VideoAnimStep`） |
| `Scripts/Interactables` | MR 互動元件，不含流程邏輯（WipeZone、WipeBox、SpillVisual、PlacementZone、PourableBottle、WearableItem、Cordon*（含 `CordonBoundaryMonitor`）、CountdownTimer、LiquidController） |
| `shader` | `Ace/SpillLiquid`、`Ace/SpillPowder`（溢灑擦除效果，共用 `SpillCommon.hlsl`）、liquid.shadergraph |
| `Models/Spill` | 溢灑模型 ChemoLiquid.glb、ChemoPowder.glb（減面烘焙版）與粉末貼圖 |
| `Models/PPE`、`Models/Bottle` | N95Mask.glb（Phase 1 口罩外觀）、WaterBottle.glb（Phase 3 水瓶，Body/Cap/Label 三部件）。來源與處理方式見專案根目錄 `1021_Model/SOURCES.md` |
| `Scripts/Runtime` | 通用物件狀態：`RuntimeObjectState`、`RuntimeObjectStateHolder`、`FallRecoveryZone`、`FloorObjectRecovery`；學員使用紀錄 `CourseRecordLog` |
| `Scripts/UI` | `InstructionPanel`、`SubtitleDisplay`、`AudioManager`、`VideoPlayerUIController`、`UIHandler`、`UIStepController`、`SceneAdjustMenu`、`CourseStartPanel` |
| `Scene` / `Prefabs` / `Models` / `Mat` / `shader` / `Anima` / `Audio` / `video` / `Font` | 場景與美術、音訊素材 |

## 流程骨架

```
TutorialManager ── phases[] ──► TutorialPhase ── steps[] ──► StepController
                                                              ├─ IStepHandler      （必填，決定何時完成）
                                                              ├─ IStepCondition[]  （選填，完成時的有效性檢查）
                                                              └─ IStepLifecycle[]  （選填，跟著 Step 進出）
```

所有元件都在 Inspector 組裝：每個 Step 是一個 GameObject，掛 `StepController` + 一個 Handler（+ 選填 Condition / Lifecycle）。
新增步驟不需要改程式。

### 推進規則

- UI 的 Next 按鈕 → `TutorialManager.RequestNext()` → 目前 Step 的 `Handler.RequestComplete()`
  - 只有 `NextButtonHandler` 會在這裡完成，其他 Handler 會忽略 → Next 按鈕不會跳過互動步驟
- Handler 觸發 `OnComplete` → `StepController` 檢查所有 `IStepCondition.IsMet()` → 全部通過才發 `StepCompleted`
- `TutorialPhase` 是唯一訂閱 `StepCompleted` 並推進下一步的地方；最後一步完成 → `PhaseCompleted` → Manager 進下一個 Phase
- 開始前先出現開課面板（學號 → 溢灑類型），選完才進 Phase 1；面板開著時 Next / 上一步 / Debug 鍵都無效（見〈開課面板與溢灑類型〉）
- 最後一個 Phase 完成 → 結訓畫面（`completionTitle` / `completionBody` 可在 Inspector 編輯），Next 按鈕改為「重新練習」，按下即重來
- 說明面板的 Next 按鈕只在 Handler 是 `NextButtonHandler` 時顯示；上一步按鈕只在同一 Phase 前面還有適用的步驟時顯示（不跨 Phase）
- 掛了 `ScenarioStep` 且不符目前溢灑類型的步驟，前進與上一步都會直接跳過
- 實際操作型步驟完成時播放 `AudioManager.PlayStepDone()`（按鈕確認型與 `UIHandler` 不播）；音效走獨立音源，不會被下一步語音切斷
- Handler 可用 `InstructionPanel.SetProgress()` 在內文下方顯示進度（擺放 x/n、擦拭 %、樁位），換步驟時自動清除
- 步驟文字與語音稿（2026-11-16）：台詞以專案根目錄最新的 `VoiceScript_*.csv` 為準（2026-11-20 起 `VoiceScript_2026-11-20.csv`，舊版在 `VoiceTools/archive/`）（使用者直接編輯；`.md` 由 `VoiceTools/compare_old_narration.py --md-only` 產生）。`Tools/Ace/Apply Voice Script Texts`（`Assets/Editor/VoiceScriptSync.cs`）依「建議檔名」P{階段}_{序號}[_L/_P] 找到對應步驟（核對「步驟物件」名稱，不符就略過），只更新內容不同的 `StepController.bodyText`／`ScenarioStepText` 液體或粉末內文，句號後換行。內文自動字級 9～11：四行的頁面縮到約 9.3，不溢出。語音（2026-11-20）由 `VoiceTools/generate_tts.py` 產生到 `Assets/Ace/Audio/Narration/{建議檔名}.mp3`，`Tools/Ace/Apply Voice Script Audio` 用同一套對應接回 `stepAudio`（_L／_P 接 `ScenarioStepText.liquidAudio/powderAudio`），見文末〈旁白語音重新產生〉

**「要用就解鎖」原則**：物件完成操作會被鎖定（放好、穿好、丟棄）。下一個需要使用該物件的 Handler 必須在 `OnStepEnter` 自行 `RuntimeObjectState.UnlockInteraction()`，不依賴前一步或放置區的歷史紀錄（`WipeZoneHandler`、`DisposeItemHandler`、`PourOnTargetHandler`、`PlaceItemsHandler` 皆已如此）。

### StepController.Enter(mode)

1. 重新訂閱 `Handler.OnComplete`
2. 若已有快照（之前進過這一步）→ 用 `RuntimeObjectState.Restore` 還原追蹤物件的通用狀態，掉落回復點也還原成第一次進入時的紀錄（後面步驟的吸附會把回復點改到吸附處；不還原時，回到這步放在地上的物品會被 `FloorObjectRecovery` 送回吸附處而自動完成，例如 Phase6 收警示牌。不用還原後的位置重記，因為快照當下若拿在手上，那是空中位置）
3. `Handler.ResetState(mode)` → 還原材質、WipeZone 格子、警戒線等 Handler 專屬狀態
4. 顯示 `showObjects`、更新說明面板、播 `stepAudio`（掛有影片的步驟不播旁白並停掉上一段，2026-11-26）、閃爍 `blinkObjects`
5. 第一次進入 → 捕捉 `Handler.GetTrackedObjects()` + `snapshotObjects` 的快照，並 `MarkLegalPose`，同時記下當下的回復點供上一步還原
6. 所有 `IStepLifecycle.OnStepEnter(mode)` → `Handler.OnStepEnter(mode)`

`Exit()` 依序停止閃爍、`Handler.OnStepExit()`、隱藏 `hideObjects`/`blinkObjects`、`IStepLifecycle.OnStepExit()`。快照不會清除。

> 注意：`StepController.Awake()` 會對所有 Step 呼叫一次 `Handler.ResetState(Normal)` 做初始化，所以 `ResetState` 必須可以在任何時間點安全地呼叫。

### StepEnterMode

| Mode | 何時 | Handler 的 ResetState 行為 |
| --- | --- | --- |
| `Normal` | 正常往下一步 | 只做基本清理，保留前一步的結果（例如布已經濕了） |
| `Previous` | 按上一步 | 完整還原（材質回乾、解鎖等） |
| `Restart` | 整個教案重來 | 同 Previous |
| `Jump` | Debug 跳步 | 不保證前置狀態完整 |

### 上一步與重來

- **上一步**（`TutorialPhase.PreviousStep`）：只在同一個 Phase 內有效。回到的那一步以 `Previous` 進入，還原它第一次進入時的快照。
- **重來**（`TutorialManager.RestartTutorial`）：
  1. 離開目前的 Step
  2. 由最後一個 Phase、最後一個 Step 往前，對每個 Handler 呼叫 `ResetState(Restart)`
  3. 把所有追蹤物件還原到教案開始時的快照
  4. 把各 Step 的 `showObjects`/`hideObjects`/`blinkObjects` 還原到開場時的顯示狀態（影片面板、提示不殘留）
  5. 清除所有 Step 快照 → 重新開啟開課面板（學號必須重填），選完溢灑類型後從 Phase 1 以 `Restart` 開始
  - 尚未完成就重來時，使用紀錄寫一列「中斷（重新開始）」
- 初始快照的範圍 = Inspector 的 `trackedItems` + 每個 Step 的 `GetTrackedObjects()`，後者會自動收集，不必手動拖入。
- `RuntimeObjectState.Restore` 完全依快照還原，不強制解鎖。擷取快照時若物件正被手持，不把 ISDK 暫時設定的 kinematic 記進去。
- 讀 `Grabbable.SelectingPointsCount` 前一定要先檢查 `isActiveAndEnabled`：從未啟用過的 Grabbable 內部清單尚未建立，會拋例外。

### Debug

勾選 `TutorialManager.isDebugMode`：Space = 強制下一步（`Jump`），Backspace = 上一步，R = 重來（開課面板開著時無效）。`DebugGoToStep` 跨 Phase 時會先離開目前步驟；若開課面板還開著，會直接關掉並沿用目前溢灑類型（`defaultScenario`）。

Editor 中開課面板可用鍵盤：數字鍵輸入學號、Backspace 刪除、Enter 確認、L / P 選液體 / 粉末。

## Handler 一覽

| Handler | 完成條件 | 追蹤物件 | ResetState |
| --- | --- | --- | --- |
| `NextButtonHandler` | 按 Next | — | — |
| `AutoAdvanceHandler` | N 秒後 | — | — |
| `WearItemHandler` | `WearableItem.OnWorn` | 穿戴物 | 進入時 `CanWear=true`、離開時關閉，只有本步驟能穿戴（提早戴上會漏接事件而卡關）；Previous/Restart 時 `ResetWear()`；一律解鎖（Phase1 N95） |
| `WearSequenceHandler` | `items[]` 依陣列順序全部戴上 | 所有穿戴物 | 全部解鎖可拿，只有輪到的一件 `CanWear`；還沒輪到的物品在穿戴位置（`WearableItem.IsAtWearPose`）停留 `warnDelay` 0.4 秒 → `orderWarning`（`TimedWarningPopup`）跳出「穿戴順序不正確」＋提示音，間隔至少 `warnCooldown` 2 秒；戴對一件收起提示、播成功音效；進度只顯示「已穿戴 n / 6」。除 Debug 跳步外進入時一律 `ResetWear()`（上一步回開場不會經過別的重置） |
| `PlaceItemsHandler` | 所有 `PlacementZone` 放好 | 各 zone 的 ExpectedItem | 每個 zone `ResetZone()`；進入時解鎖未放好的預期物品；逐幀驅動 `zone.Tick()`；顯示擺放進度 |
| `WipeZoneHandler` | `WipeZone.onWipeComplete`（擦拭物須被手持） | requiredWiper | `ResetZone()`、關閉擦拭、解鎖擦拭物；顯示擦拭 % |
| `PourOnTargetHandler` | 瓶口向下的射線路徑上命中目標 Collider | 瓶子、目標、目標本體（Collider 所屬剛體，如 cloth_sim → cloth） | Previous/Restart 時目標材質回 dryMaterial；進入時解鎖瓶子與目標本體（學員會拿起抹布/看護墊接水）。`targetCollider` 留空時往 target 子物件、再往父物件找，找不到報錯 |
| `ShakeItemHandler` | 手持物件來回搖晃達 `requiredShakes` 下（速度方向反轉計次，移動或手腕轉動皆可） | item | 進入時解鎖、停用該物件的 `PourableBottle`（蓋著瓶蓋搖不噴水），離開時恢復；顯示搖晃進度；停手超過 `resetAfter` 秒歸零；選填 `liquidRenderer`／`unmixedMaterial`／`mixedMaterial`：液體是未搖勻材質時，依進度把顏色漸變到搖勻色，完成換成 `mixedMaterial`，沒搖完離開或上一步回來恢復未搖勻 |
| `DisposeItemHandler` | 放開手時距離廢棄袋夠近 → 物件 SetActive(false) | item | `lockOnReset` 勾選時先鎖定 |
| `TimerHandler` | `CountdownTimer.OnTimerComplete` | — | `ResetTimer()` |
| `CordonHandler` | 拉線完成 / 撤除完成（`isTeardown`） | 繩捲（設立、撤除共用） | `Init()` 或 `ResetTeardown()`；顯示樁位進度 |

警戒線（`CordonSystem`）：`posts` 每根樁只放一次；`closeLoopAtStart` 勾選時繞完後須回到第一根才封閉。放手或手部追蹤中斷會保留已繞過的樁。封閉後繩捲從手上消失（放開、移回原位、隱藏；2026-11-26 起原位在器材箱內）。撤除時（2026-11-12 使用者更正：要從樁那邊開始收；2026-11-18 再更正：一開始拿的就是繩捲，不換成警戒帶末端，`TapeEndVisual` 已刪）繩捲 kinematic 立在第一根樁（封閉點）頂上（中心離樁中心 `reelHeightOnPost` 10.4 cm）；學員拿起它依反序收回，第一根最後收，收到一半放手會回到最後收回的那根樁上。四根收完繩捲仍在手上，放手後由 `CordonSystem.LateUpdate` 恢復重力（ISDK 放手會還原成拿起前的 kinematic；已被放置區鎖定則不動），下一步 `Step2_ReturnReel` 用 `PlaceItemsHandler` 放回 `Cordon/reel_placeZone`（2026-11-11 使用者要求，取代原本的方塊收線器與代表警戒帶的球、丟入雙層袋）。撤除與歸還期間掉到地上回到 `Cordon/ReelRecoveryPoint`（2026-11-18 起借用北邊那面警示牌的方格，撤除與歸還時警示牌還在地上；離歸還位置 21 cm，在吸附距離 15 cm 外，不會被自動判定放回）。
| `UIHandler` | 彈出 `UIStepController` 面板按確認 | — | 隱藏面板 |

輔助元件：
- `ItemWetCondition`（Condition）：`targetRenderer.sharedMaterial == wetMaterial` 才算完成，用於「必須先沾濕才能擦」
- `VideoAnimStep`（Lifecycle）：進入時播影片，離開時停止影片；`showAvatar` 預設 false，人物暫時隱藏且不觸發動作，保留 Animator 引用供日後啟用（2026-11-02）
  - 片段（2026-11-26，取代 2026-11-10 的 `continueAcrossSteps` 接著播）：`startTime`／`endTime`（0＝到結尾）指定這一步播的那一段，由影片播放器上的 `VideoSegmentPlayer` 執行（跳到段首、播到段尾自動暫停、在段尾按播放從段首重播；影片面板進度條、時間只顯示這一段）。離開時先不停，`LateUpdate` 檢查同一幀有沒有步驟接手這台播放器，有就直接跳到新段首（不閃黑），沒有才停止。跳轉是非同步的，跳完前讀到的是舊時間，跳轉期間不做段尾暫停（`seekCompleted` 比時間更新早一幀觸發，不能拿來判斷）
  - 有影片的步驟 `StepController` 不播旁白（影片自帶聲音）

材質比對一律使用 `Renderer.sharedMaterial`，用 `.material` 會產生材質 instance，導致比對失敗。

## 物件狀態與保護機制

- `RuntimeObjectState`（static API）＋ `RuntimeObjectStateHolder`（自動掛在物件上）負責：
  - `Capture` / `Restore`：active、parent、local transform、Rigidbody、Grabbable、鎖定狀態
  - `LockInteraction` / `UnlockInteraction`：完成操作後鎖定（kinematic + 停用 Grabbable）
  - `MarkLegalPose` / `RecoverToLegalPose`：記錄與回復合法位置
- `MarkLegalPose` 的時機：教案開始、Step 第一次快照、`PlacementZone` 吸附完成、警戒線撤除開始（繩捲回復點）；手持中不覆寫回復點，以免記成空中的手持位置。上一步還原快照時，回復點還原成該步第一次進入時的紀錄（`RuntimeObjectState.TryGetLegalPose`／`SetLegalPose`）
- 已有快照的步驟每次進入都會還原快照；但正常往下一步進入（`StepEnterMode.Normal`，即上一步後重做前一步）時，學員正拿在手上的物件不還原（2026-11-12）：快照是第一次進入時記的，手持物會被拉回當時的空中位置並取消抓取（實測撤除警戒繩重做後繩捲從手上掉落）
- `PlacementZone` 吸附後會從物件底部往下找最近的表面（`settleDistance`，預設 15 cm），貼合後才鎖定。吸附點普遍比桌面高 4~5 cm，鎖定為 kinematic 後原本會浮在空中，看起來像「沒有重力」
- `FallRecoveryZone`：掛在地板下方的 Trigger（場景中的 `fallDetecte`，y ≈ -0.8），物件掉進去就回到最後合法位置。只對有合法位置記錄的物件（也就是被追蹤的物件）有效。
- `FloorObjectRecovery`：Ground 上的落地回復；可抓教具接觸地板、未被手持／鎖定且速度 ≤ 0.08 m/s，停穩 0.75 秒後回到合法位置。回復後仍可抓取，清除掉落速度；睡眠剛體也可回復。撤除／歸還警戒線時的繩捲回復點在桌上（`ReelRecoveryPoint`，2026-11-03 使用者選擇桌上回復點）
- 地板高度：Ground Collider 上表面與 FloorLevel 原點皆為世界 y＝0。擦拭區根物件 y＝0.012，溢灑外觀約 y＝0.013；`WipeZone.interactionHeight=0.16` 將 Trigger 向上延伸至約 17 cm，不加厚貼地外觀。四個樁中心 y＝0.08；警示牌用獨立 FloorPlacementAnchor 貼地；水槽／垃圾桶外觀底部 y＝0.002。詳細量測與驗證見專案根目錄 `FLOOR_HEIGHT_REVIEW_2026-11-03.md`

## 場景位置調整選單

`SceneAdjustMenu`（場景根物件）＋ `SceneAdjustMenu/ScenePlacementHandle`（地板射線擺位板）＋ `[BuildingBlock] Camera Rig/SceneAdjustPanel`（Meta UI Set 面板）：

- 開關：看左手掌心並捏合（Quest 系統左手選單手勢 = `OVRInput.Button.Start`；控制器為選單鍵；Editor 按 M）
- 面板開在視線前方 45 cm、略低於眼睛，掛在 Rig 底下，調整時相對使用者不動
- 操作參照 `1017/CleanAndRunableMeta` 的 `ScenePlacement`：開啟後射線捏住地板擺位板，單手水平平移、雙手繞中點水平旋轉；高度、傾斜與縮放鎖住。原方向與步距按鈕已移除，只保留重設與「完成並鎖定」
- 關閉或停用選單會立即撤銷拖曳權限、取消抓取、停用 RayInteractable / Grabbable / Collider 並隱藏擺位板；延遲抵達的 Move 事件無法移動場景
- 開啟擺位時暫藏開課面板，關閉後恢復原本頁面與已輸入學號，避免兩個面板重疊
- 原理：`SceneAdjustMenu` 實作 ISDK `ITransformer`，保留反向調整 Camera Rig 的方式，場景物件、物理與課程快照完全不動。每筆 PointerEvent 立即換算到 Rig 追蹤座標並各自保存，避免移動 Rig 後將另一隻手的舊世界座標重複算入，造成漂移
- 偏移量延用 PlayerPrefs `Ace.SceneOffset.x/y/z`，新增 `Ace.SceneOffset.yaw`；放手與關閉時保存，下次啟動自動套用。重設會清除位移與旋轉，拖曳途中重設也會先取消選取
- `floorCollider` 指向 Ground；啟動時以碰撞面上緣決定 FloorLevel 高度，舊版 Y 偏移不再套用，避免虛擬掉落地板低於實體地板。Y key 僅保留相容性，實際值固定為 0
- 2026-11-03 Play Mode：23 項射線事件模擬檢查、4 項非零位姿重新載入檢查、4 項面板恢復與關閉檢查通過；Console 無 error。Quest 3 的真實捏合與雙手手感仍待實機確認
- 面板使用專案的中文主題 `Assets/Ace/UIThemeQuest_Ch_Dark/Light.asset`。**UI Set 的 `UIThemeManager.Start()` 會把底下所有 TMP 字型換成主題字型**，用原版主題中文會變成方框

## 開課面板與溢灑類型

`CourseStart`（場景根物件，`CourseStartPanel`）＋ `[BuildingBlock] Camera Rig/CourseStartPanel`（Meta UI Set 面板，中文主題）：

- `TutorialManager.Start` 與每次 `RestartTutorial` 都會開面板，並隱藏說明面板；學號每次清空
- 第一頁：學號只收數字（數字鍵盤 0~9、刪除、確認；最多 12 碼，空白時確認鍵不可按）
- 第二頁：液體溢灑 / 粉末溢灑 / 返回修改學號 → `TutorialManager.BeginCourse(學號, 類型)` → Phase 1
- 面板在視線前方 45 cm；視線偏離超過 40° 或人走遠時才移回正前方（開機時頭部追蹤尚未就緒也找得到面板）
- 按鈕事件在 `Awake` 以程式綁定，Inspector 只拖參照
- `startPanel` 留空時直接以 `defaultScenario` 開始，不寫使用紀錄

溢灑類型如何影響流程：

- `ScenarioStep`：目前只在 Phase3 `Step3_WetPowderPad` 限定粉末；液體前進／上一步都略過沾濕。只有一張 `pad`、一個看護墊放置區，共七件器材
- `ScenarioStepText`：共用辨識／擦拭／丟棄頁依情境顯示說明與編號。液體辨識→乾墊吸附（步驟3）→丟棄（4）；粉末辨識→沾濕（3）→清除（4）→丟棄（5）
- `WipeZoneHandler.powderWipeZone` 選填，填入時粉末使用該區域、液體用原 wipeZone；其餘清水／漂白水抹布步驟留空。ResetState 重設兩個污染區，OnStepExit 只取消實際作用區域的訂閱。`ItemWetCondition.onlyForPowder` 讓共用步驟只對粉末要求濕材質
- 共用辨識／擦拭／丟棄頁的語音也分液體／粉末：`ScenarioStepText.liquidAudio/powderAudio`，有填就優先於 `stepAudio`（2026-11-20；兩種都有時 `stepAudio` 清空）
- `TutorialManager.liquidOnlyObjects` / `powderOnlyObjects`（目前為各自的 `*_wipeZone` 與 `*_spill_tip`）：選定後另一種隱藏、選中的回到開場狀態；Step 的 `showObjects` / `blinkObjects` 不會打開另一種的物件（`Step2_IdentifySpill` 同時列了兩個提示，靠這條規則過濾）
- 新增只屬於某一種溢灑的步驟或物件時：步驟掛 `ScenarioStep`，物件加進對應陣列

使用紀錄（`CourseRecordLog`）：

- `Application.persistentDataPath/CourseRecords.csv`，Quest 上是 `/sdcard/Android/data/<套件名稱>/files/CourseRecords.csv`（adb pull 或接電腦取出）
- 欄位：學號、溢灑類型、事件（開始 / 完成 / 中斷（重新開始）/ 中斷（關閉程式））、事件時間、開始時間、用時（秒）；同一次練習以「學號 + 開始時間」對應
- UTF-8 BOM，Excel 直接開啟中文不亂碼；寫檔失敗只記 Warning，不影響教學
- 「關閉程式」靠 `OnApplicationQuit`，Quest 上直接被系統結束時可能收不到，那一次只會有「開始」列

## 警戒範圍監控

`CordonBoundaryMonitor`（與 `CordonSystem` 同層）＋ `[BuildingBlock] Camera Rig/CordonWarningPanel`：

- 規則（2026-11-04）：警戒線封閉後（`CordonSystem.IsEnclosing`），`entryStep`（Phase2 `Step1_DonPPE`，2026-11-10 前為 `Step5_Gloves`）尚未完成時須在線外；完成後才可進入。首次深入超過 margin 後記錄已進入，直到 `releaseStep`（Phase5 `Step1e_DoffShoeCovers`；2026-11-10～11-26 為合併的 `Step1_DoffPPE`）完成確認前須在線內；確認後（鞋套已脫）必須離開，撤除警戒線前都不可再待在線內（2026-11-11 使用者要求，SOP「脫除鞋套後方可跨出污染區」）。按下一步後有 `exitGrace` 3 秒讓學員跨出去，之後還在線內就警告 `exitRequiredMessage`
- 「完成前」用 `TutorialManager.HasPassed(step)` 判斷：目前所在 Phase / Step 已在該步驟之後或已結訓。直接輪詢，不依賴步驟事件，上一步回到脫鞋套會重新限制，重來、跳步都自動正確
- 判定：頭部（CenterEyeAnchor）水平位置對 P1~P4 圍成的多邊形；違反當前進出規則、深入禁入側超過 `margin`（0.3 m）連續 `exitDelay`（0.5 s）才警告。穿完但還沒進入時不警告；重來／退回未穿完時清除首次進入紀錄，脫鞋套頁回退則恢復留在線內限制
- 警告：紅色面板跟著視線（0.6 m，含距離提示）＋ 每 `repeatInterval`（2 s）嗶聲；早入時退回線外、早出時回線內立即停止。`entryWarningMessage` 與 `warningMessage` 分別顯示未穿完／未脫鞋套提示，切換規則時重設計時與文字
- 當前共 51 個設定步驟，液體走 50 步、粉末 51 步；面板、操作判定、情境分支與影音接線見根目錄 `CURRENT_COURSE_FLOW_2026-11-04.md`。44 項規則／步序檢查通過，最新單墊流程另有 72 項整合檢查與 101 個情境版面檢查通過

場景配置配合此規則（2026-11-02）：

- 警戒線 P1 (-0.45, 0.38) → P2 (1.45, 0.38) → P3 (1.45, 2.45) → P4 (-0.45, 2.45)，約 1.9×2.1 m；西邊線外緊貼著地上的器材箱（2026-11-26 起沒有桌子，見〈桌子拿掉、器材入箱〉）
- 線內伸手可及：器材箱東側那條（Phase3／4 器材）離線 5～34 cm；兩種溢灑、兩個 Phase4 擦拭區、廢棄桶（`DeskTrashBin` 與 `WasteBag_placeZone` 一起移到西北角）都在線內（2026-11-09 起放置區在 z 2.77、袋子跟著放置區，前緣約在警戒線外 14 cm，線內伸手可丟）
- 兩塊警示牌開場立在器材箱裡（2026-11-26 前在桌上）。Phase6 收回放置區 `sign_placeZone`、`sign_placeZone2` 與初始位置角度完全相同，收回後就回到原處；兩個放置區都接受任一塊牌子（2026-11-10 使用者要求，原放置區照舊模型設定，收回後會沉入桌面約 7 cm）。2026-11-18 起位置與方格見「桌面重新擺位」；放置區原本是器材箱的子物件，箱子移動時跟著跑掉，已移到 `Phase1` 底下
- 南北兩個警示牌放置點都在線外；說明面板 `TutorialMainMenu` 在西南角外側、面向警戒區內（距離起點與線內西南角約 0.5 m，可直接按）
- 撤除警戒線後才用到的水槽、大垃圾桶（Phase6）維持在東側線外
- 調整樁位時，記得確認器材箱東側仍在線內伸手範圍、警示牌仍在線外

## 溢灑模型與擦拭效果

Phase 3 的液體、粉末溢灑是真實模型，從教案一開始就在地上，擦到哪裡、哪裡消失：

```
liquid_wipeZone [WipeZone: 6×8 格, hideCellVisuals, requiredRatio 0.9]
├── WipeCell_r_c ×48     ← 執行期生成，只剩隱形 Trigger 負責判定
└── SpillModel_Liquid [SpillVisual]
    └── ChemoLiquid (Ace/SpillLiquid 材質)
```

- `WipeZone` 每擦掉一格觸發 `CellCleaned(index)`，`ResetZone()` 觸發 `ZoneReset`
- `SpillVisual` 建一張「每格一像素」的遮罩貼圖（1 = 有溢灑），被擦掉的格子 0.3 秒內淡到 0；完成時剩下的格子一起淡出；`ZoneReset`（上一步、重來）時全部恢復
- Shader 把世界座標換到 WipeZone 的 XZ 平面取樣遮罩：液體依遮罩淡出（半透明），粉末依遮罩 + 雜訊做顆粒溶解（Alpha Clip）
- 兩個 shader 都支援 Single Pass Instanced（Quest 雙眼）
- 調整格子數或範圍時，改 WipeZone 的 `columns`/`rows`/`zoneSize` 即可，遮罩會跟著變；格子約 5 cm 一格，墊子（17 cm）一次約蓋 3×3 格

## 場景結構（NewLesson.unity）

`Ace/TutorialRoot`（`TutorialManager`）底下有 6 個 Phase：

| Phase GameObject | Steps | 內容 |
| --- | --- | --- |
| `Phase1_InitialResponse` | 6 | 戴 N95 → 確認污染範圍 → 放警示牌 → 拉警戒線 |
| `Phase2_PPEDonning` | 3 | 開場 → `Step1_DonPPE` 依序穿戴髮帽 → 護目鏡 → 隔離衣 → 鞋套 → 內層手套（藍）→ 外層手套（紫）（一步，`WearSequenceHandler`；一支完整示範影片，人物動畫暫時隱藏）→ `Step2_Complete` |
| `Phase3_MaterialPrep` | 7 | 擺放廢棄物袋（2026-11-26 起只剩袋子，其他器材用到才從箱子拿） → 辨識 → 粉末才沾濕 → 共用一張看護墊吸附／清除 → 共用丟棄；液體只走 6 步 |
| `Phase4_Decontamination` | 14 | 濕布 → 丟清水瓶 → 清水擦 → 丟布 → 加漂白錠 → 丟漂白錠罐 → 搖勻 → 沾漂白水 → 丟漂白水瓶 → 擦 → 丟布 → 等待去活性 |
| `Phase5_PPEDoffing` | 7 | 開場 → `Step1_DoffOuterGloves` → `Step1b_DoffGoggles` → `Step1c_DoffHairCap` → `Step1d_DoffGown` → `Step1e_DoffShoeCovers`（一件一步，各播脫除影片的一段＋下一步確認；鞋套確認後須跨出警戒線）→ `Step2_Complete` |
| `Phase6_FinalCleanup` | 14 | 去活性完成 → 撤除警戒線 → 丟棄警戒繩 → 束內袋 → 脫內手套（影片前段）→ 從箱子拿白色新手套戴上（影片後段）→ 束外袋 → 丟袋 → 脫 N95 → 脫手套 → 洗手 → 撤警示牌（放回箱子）→ 聯絡清潔 → 通報 |

Steps 數量包含各 Phase 的開場（Intro）與完成（Complete）步驟。

其他重要物件：`SoundManager`（AudioManager）、`LinesCanvas`（SubtitleDisplay）、`CordonSystem` + `P1`~`P4` 樁 + `reel`、各 `*_placeZone`、各 `*_wipeZone`、`timer`（CountdownTimer）、`fallDetecte`。

## 擴充方式

### 新增一個 Step

1. 在 Phase 底下建立 GameObject，掛 `StepController`，填標題、內文、顯示/隱藏/閃爍物件、語音
2. 掛一個 Handler 並填好它的欄位；需要時加上 Condition / Lifecycle
3. 把 `StepController` 加進 `TutorialPhase.steps` 的正確位置
   - 透過 MCP 時，陣列欄位無法直接賦值，需要用臨時 Editor MenuItem（見 MCP_WORKFLOW.md）

### 新增一種完成條件

1. 在 `Handlers/` 新增實作 `IStepHandler` 的 MonoBehaviour
2. `OnStepEnter` 訂閱事件或開始偵測，`OnStepExit` 必須對稱地取消
3. `ResetState` 依 `StepEnterMode` 決定要還原多少；它在 Awake 和 Restart 時也會被呼叫
4. `GetTrackedObjects` 回傳這一步會移動的物件（會自動納入上一步快照與重來快照）
5. 需要逐幀偵測時，由 Handler 自己的 `Update()` 驅動（例如 `PlaceItemsHandler` 驅動 `PlacementZone.Tick()`），並用 `_isActive` 旗標限制只在 Step 進行中執行

## 已知限制 / 待辦

- 場景確認 UI：`ContentRoot/UI_NextBtn` 的位置由四個 `UIHandler.uiPosition` 決定（Phase6 Step3／6／8／9）。`faceUser=true` 時 LateUpdate 以 `viewer=CenterEyeAnchor` 位置轉向，關閉則套用定位物件旋轉。
- 面向學員的 UI 一律只轉 Y 軸（2026-11-12 使用者要求，`UiFacing.Upright`）：場景確認面板、警戒區警告、穿戴順序警告、課程完成頁、字幕；開課面板、擺位面板本來就是。面板保持直立，不隨頭的高度前後仰（原本近看時洗手海報呈梯形、看起來變形）；跟隨視線的面板位置仍可上下移動。主教學文字面板為 `ContentRoot/TutorialMainMenu/ControlMenu`，由 `InstructionPanel` 控制。
- 提示圖片（2026-11-12）：`UIHandler.tipImage` 有指定時，共用面板上方會浮出一張圖。目前只有洗手步驟用，是使用者提供的七步洗手法海報 `Assets/Ace/Images/HandWashing7Steps.jpg`（700×495；之後有高解析版可直接覆蓋同檔名）。
  - 圖片是 `UI_NextBtn/CanvasRoot/Illustration`，平常隱藏，寬 44 cm（1 px = 1 mm）。
  - 它不參與排版（`LayoutElement.ignoreLayout`），`UIStepController.LateUpdate` 每幀把它的底邊貼齊對話框卡片頂邊上方 12 px。
  - 不放進對話框排版：對話框若變高，確認按鈕會移出 ISDK 觸控／射線範圍（Surface 大小固定 442×330）。
  - 其他三個確認步驟沒給圖，所以會隱藏。
  - 洗手面板定位點 `step9_UI_position` 由 1.39 m 降到 1.29 m：海報中心約在 1.57 m 視線高度，對話框底邊仍高於洗手台約 4.5 cm。
- 場景 UI 都由 Meta UI Set 改出來。2026-11-10 已刪除停用的範例展示（`Patterns1~3`、`UI_Button`、`UI_Controls`、`UI_Slider`、`UI_InputField & Tooltip`、`UI_Dialog`、`ThemeMenu`、`MainMenu`），以及 `UI_NextBtn`／`CourseCompletionUI` 中沒用到的對話框版型、各對話框隱藏的 `Image_VideoPlayer`；場景只剩影片面板一個 VideoPlayer。需要其他版型時，從 `Packages/com.meta.xr.sdk.interaction/Runtime/Sample/Objects/UISet/Prefabs/` 拉 prefab（展示場景 `UISet.unity`、`UISetPatterns.unity` 在同層 `Scenes/`）。
- 整袋丟桶：`Step7_DisposeBag.disposalArea` 指向 `Ace/Phase6/trashCan/BagDisposalVolume`（Box Trigger，對齊四面桶壁內側）。放手後以物件所屬有效非 Trigger Collider 的合併 Bounds 中心進入區域判定，支援傾斜及偏側，不再用袋底 pivot 距單點 20 cm。未指定 disposalArea 的墊／抹布／警戒帶維持原袋口判定。

- 2026-11-04 實測修正：`CourseCompletionPanel` 使用獨立 Meta Poke／Ray UI，顯示七頁回顧，距視線約 55 cm 並平滑跟隨；最後一頁重開開課面板。既有場景 UI 方向由使用者手動調整。
- Phase6 內／外袋束口都用 `UIHandler` 場景確認，透過 `trackedObjects` 納入袋子快照；`StepModelState.lockInteraction` 在束口時鎖住袋子，到搬運步驟才解鎖。`UIStepController.Hide` 清除確認回呼，避免隱藏 UI 留下操作。
- `StepObjectState` 記錄袋子模型狀態與各互動入口啟用值；`RuntimeObjectState` 鎖定時先取消手持並停用所屬 `IInteractable`／`Grabbable`，再設為 kinematic。解鎖一起恢復，避免 HandGrab 仍能選取無物理的固定物。`WearableItem` 與 `PlacementZone` 使用同一套 API。
- Restart 完整還原袋子位置、父物件、開口外觀並重設合法回復點；落地回復只還原姿態，保留目前已封口的模型狀態。
- （2026-11-26 起改為地上的大箱子，見〈桌子拿掉、器材入箱〉）當時 `SupplyBoxLayout` 將 Container 外觀設為寬 56 × 深 44 × 高 24 cm，七件原尺寸物資單層分區放置，箱體固定並用底板＋四壁碰撞，物資保留重力與連續碰撞。驗證見根目錄 `USER_FEEDBACK_FIXES_2026-11-04.md`。

- 模型外觀與袋狀態：`Models/Optimized/` 使用減面素材；互動根物件不替換。`ModelStateController` 切換袋子的 DoubleOpen／InnerSealed／Closed 與開袋薄壁／封袋完整碰撞，`StepModelState` 在步驟進入時還原狀態。Phase6 Step0–3→0、Step4–6→1、Step7 後→2，課程／器材準備 Intro→0。
- `StepController` 閃爍作用於原已可見的模型子 Renderer，跳過隱藏代理、文字、粒子與線段。`DisposeItemHandler` 用 FixedUpdate 依袋口 WasteOpening 判定，整袋丟棄仍依最終收集桶位置。
- 模型安裝選單 `Tools/Ace/Install Reviewed Runtime Models` 位於 Editor 工具，需退出 Play。四個新素材／既有廢棄袋與藥罐之規格、套用及 65 項 Play Mode 驗證見根目錄 `MODEL_IMPORT_REVIEW_2026-11-03.md`；警戒帶器材仍需正確模型。
- 看護墊（2026-11-05）：使用者原檔 `Models/吸水看護墊.glb`（公分單位，已設 Scale Factor 0.01，場景不使用）→ 根目錄 `Models/prepare_absorbent_pad.py`（Blender）產生 `Optimized/AbsorbentPad.glb`，依使用者要求縮成原本看護墊大小 17×17 cm（9,694 面，長寬分別縮放，厚度取兩者幾何平均 → 2.7 mm）。模型沒有 UV，用純色 `Mat/RuntimeModels/PadDry／PadWet／PadBacking`。
  - `pad` 根物件、BoxCollider（17×17×1.7 cm，底面對齊外觀）、箱內格位與 `AbsorbPad_placeZone` 都與原本相同，外觀在 `pad/RuntimeVisual/Model`。倒水目標與 `ItemWetCondition` 指向 `Model/Absorbent`，只有吸收層變濕，防水膜維持藍色。
  - 單獨重裝：`Tools/Ace/Install Absorbent Pad Model`。
- 器材箱開場穩定性（2026-11-05）：`ContentRoot/PassthroughVisualizeHitTarget`（Meta 範例場景帶進來、無任何引用的 Water 層實體 Box）壓在箱子上半部，開場把物資往下推，已停用。Phase1 捲盤 `Cordon/reel` 原本在擴大後的箱內，掉落時撞倒漂白錠，移到箱子右側桌面（-0.635, 0.50）。漂白錠罐的直立 Capsule 底部是半球、必倒，改為同尺寸 BoxCollider。

- Phase 4 `Step9_WaitDeactivate` 與 Phase 6 `Step0_Timer` 使用 `NextButtonHandler`，以教學快轉取代實際等待 10 分鐘；這是使用者於 2026-11-02 確認的設計，無須接入倒數
- 上一步不能跨 Phase（第一步不顯示上一步按鈕）
- 影片（2026-11-10 使用者提供，原檔在專案根目錄 `video/`，複製進 `Assets/Ace/video/` 改英文檔名）：`PPE_Donning.mp4`（穿隔離衣整段，63 s）→ Phase2 `Step1_DonPPE`；`PPE_Doffing.mp4`（脫除整段，36 s）→ Phase5 `Step1_DoffPPE`；`InnerGloves_Change.mp4`（脫內層手套、換新手套，17 s）→ Phase6 `Step4_RemoveInnerGloves`、`Step5_WearNewGloves`（Step5 新增 VideoAnimStep 並自己顯示影片面板，上一步回來時面板才會出現）。原檔 4K 60fps，Android 匯入設定轉為 1920×1080 H.264（影片面板 RT 只有 1920×1080，且 4K60 解碼在 Quest 上負擔大）。舊的 `00`～`04.mp4` 已依使用者指示刪除（移到資源回收筒）；`video/化療藥品溢灑處理v12.mp4`（450 MB 全片）未匯入
- PPE 脫除合併為一步（2026-11-10 使用者要求「跟穿戴一樣變成一步驟」）：Phase5 由 7 步改為 `Step0_Intro` → `Step1_DoffPPE`（原外層手套步驟改名，播 `PPE_Doffing.mp4`，`NextButtonHandler`，語音清空待重錄）→ `Step2_Complete`（原 `Step6_Complete`）。脫除仍是影片＋下一步確認，不做實際脫除動作判定。刪除 `Step2_Goggles`～`Step5_ShoeCovers` 與早已停用的 `Step6_InnerGloves`（舊版內層手套步驟，已移到 Phase6）。`CordonBoundaryMonitor.releaseStep` 改指 `Step1_DoffPPE`：按下一步確認脫除完成後才可離開警戒區（鞋套是最後一項，語意不變）。Play Mode：影片播放、文字無溢出、確認前不可離開／確認後可離開、上一步／下一步、接續 Phase6，Console 無 error
- （2026-11-11 起影片面板改用合成層，`CanvasRenderTexture` 與 `CanvasRenderTextureGuard` 已移除、腳本已刪，以下為當時紀錄）影片面板 `ContentRoot/Phase2_UI/ContentUIExample-VideoPlayer/CanvasRoot` 掛 `CanvasRenderTextureGuard`（2026-11-10）：Meta ISDK `CanvasRenderTexture` 在 OnDisable 用 `Destroy` 排程刪渲染攝影機，面板同一幀隱藏又顯示（開場步驟離開時 hideObjects、下一步 showObjects；例如 Phase5 在步驟 1 按上一步再按下一步，或 Debug 跨 Phase 跳步）時 OnEnable 沿用即將被刪的攝影機，幀尾刪掉後面板畫面停止更新，下次隱藏丟 `MissingReferenceException`。Guard 每幀檢查，攝影機已被刪就用反射清掉 `_camera`、呼叫 `UpdateCamera()` 重建，並把現有貼圖接回新攝影機（SDK 只在貼圖重建時設 targetTexture）。反射欄位找不到時停用並警告，升級 SDK 後要確認原 bug 是否已修。Play Mode：上一步／下一步與跨 Phase 跳步後攝影機皆存活、只有一台、貼圖正確，Console 無 error
- 尚未在實機上完整跑過 6 個 Phase

## PPE 穿戴、說明面板移動、邊界（2026-11-05）

- （2026-11-10 起五項合併為一步，見下方「PPE 穿戴合併為一步」）Phase2 五項穿戴改為實際拿取：`Ace/Phase2/PPEItems` 五件物品放桌子左側器材箱旁（學員從桌子南側、警戒線外拿取），各步驟 `WearItemHandler` 取代 `NextButtonHandler`，`VideoAnimStep` 照常播放示範。脫除（Phase5）仍是影片＋下一步。
  - 判定錨點：髮帽 `CenterEyeAnchor/HeadTopPosition`、護目鏡 `EyesPosition`、隔離衣 `Camera Rig/ChestPosition`、鞋套 `FeetPosition`（`BodyAnchor` 跟頭部水平位置與朝向，不隨低頭擺動；腳邊以地板 y＝0 為準）、手套 `LeftHandAnchor`＋`RightHandAnchor`。
  - `WearableItem` 新選項：`extraAnchors`、`requireAllAnchors`（手套：一手拿著、另一手靠近才算）、`requireHeld`（放桌上不會被路過的頭或手觸發）、`hideWhenWorn`（戴上後隱藏，護目鏡貼在眼前會擋視線）。
  - 髮帽、手套用 `Optimized/HairCap.glb`、`Gloves.glb`；護目鏡、隔離衣、鞋套暫為方塊替代，放入 `Optimized/Goggles.glb`／`Gown.glb`／`ShoeCovers.glb` 後執行 `Tools/Ace/Install PPE Donning Items` 即替換（同時重建物品與步驟接線，可重複執行）。
  - 尺寸（2026-11-06 使用者反映太小）：`PpeDonningInstaller` 的 `Spec.Size` 是模型水平最長邊。髮帽 22 cm（立放，約 20 cm 高）、手套一雙並排 28 cm（單隻約 25 cm 長），其餘 14 cm。判定點是物品底部中心，物品變大後離手／頭頂較遠，髮帽距離 0.18→0.20 m、手套 0.18→0.22 m。桌面重新排成三排：前排手套、中排護目鏡＋鞋套、後排隔離衣＋髮帽（最遠 z 0.81，比原本遠約 17 cm）。2026-11-11 手套改兩雙後重排，見下方「2026-11-11 調整」。
- 口罩重來後戴不上的原因：`WearableItem` 原本任何時候都會判定穿戴。第二次練習若在說明頁先把口罩拿到臉上，口罩就戴上了，但「戴口罩」步驟還沒訂閱 `OnWorn`，進入該步後等不到事件而卡住。改為只有所屬步驟進行中（`CanWear`）才能穿戴，也藉此強制 PPE 穿戴順序。
- 說明面板 `TutorialMainMenu` 可移動：`ControlMenu/PanelHandle`（面板下緣的把手，隨面板隱藏）掛 `Grabbable`＋`HandGrabInteractable`（近距離捏住）＋`RayInteractable`（遠距離射線，拖曳面為隨面板移動的垂直 `DragPlane`）。`PanelGrabTransformer` 讓位置跟抓取點、旋轉只取抓取的水平朝向，保留面板 40° 仰角與滾轉。位置不存檔，重開 App 回到場景預設。
- 邊界：`OculusProjectConfig.boundaryVisibilitySupport=Supported`、OVRManager `shouldBoundaryVisibilityBeSuppressed=true`。原本 Guardian 邊界作用中，學員走出邊界時系統會以 Passthrough 蓋過整個 App（虛擬物件與跟隨視線的 UI 全消失，但程式與聲音照常）。警戒區擴大且 Phase6 要走到水槽／垃圾桶，容易超出原地或小範圍邊界。Passthrough 開啟時才允許抑制；學員仍看得到真實環境。

## 字型與說明面板合成層（2026-11-05～06）

- 全場景字型為 `Font/微軟正黑體 SDF.asset`（動態、4096 圖集＋多頁）；`UIThemeQuest_Ch_Dark/Light` 的三個字型欄位也指向它，因為主題會在執行時覆寫按鈕文字。正黑體原生行高 1.33 倍，字型資產 Line Height 改 100（約 1.11 倍）以符合原本依 1.0 倍設計的版面；主面板內文 `fontSizeMin` 9。
- 主講解面板 `ControlMenu` 掛 Meta `OVROverlayCanvas`：面板另外畫成貼圖、直接交給 Quest 合成層，字比一般 world-space Canvas 清楚。
  - 圖層：面板與 UI 子物件在 `Overlay UI`（layer 6），三個眼睛攝影機的 cullingMask 排除它，避免畫兩次；`PanelHandle`（3D 把手）維持 Default。layer 31 `OVROverlayCanvas Rendering` 保留給元件暫時渲染，不要放物件。之後若在面板底下新增 UI，要用 layer 6，否則會被主攝影機畫成模糊的一般 UI。
  - Punch-A-Hole（underlay）：眼前的警戒區警告面板、手上物品仍能正確擋住它。Depth Tested 會蓋過不寫深度的 UI，所以不用。Passthrough `compositionDepth` 設 +10：數值**越小越前面**（SDK v85 `OVROverlay.compositionDepth` 註解寫「越小越後面」是錯的，`OVROverlayCanvasManager` 給最近的畫布最小值；首版設 −10 時實機面板被 Passthrough 蓋住而透明）。畫布為 0、−1…，Passthrough 大於 0 才會在所有畫布之下。
  - `Assets/Resources/OVROverlayCanvasSettings.asset` 已寫入 URP imposter shader 參考，避免打包後 `Shader.Find` 找不到。
  - Editor 未接頭盔時動態解析度只有 32 px，Play 中面板看起來糊是正常的；以實機或 Link 為準。
  - 套用／還原：`Tools/Ace/Install Overlay Canvas (Instruction Panel)`、`Tools/Ace/Remove Overlay Canvas (Instruction Panel)`（`Assets/Editor/OverlayCanvasInstaller.cs`，可重複執行）。
  - 影片面板（2026-11-11，使用者確認主面板實機較清楚後套用）：`ContentUIExample-VideoPlayer/CanvasRoot` 同樣掛 `OVROverlayCanvas`（Punch-A-Hole、Super Sample），CanvasRoot 子樹移到 layer 6。`manualRedraw` 關閉、`renderInterval` 1，每幀重畫，影片持續更新。原本的 ISDK `CanvasRenderTexture` 把畫布畫到一張沒有任何物件顯示的貼圖（主攝影機直接畫 Water 層的畫布），只是每幀多畫一次，一併移除。選單 `Tools/Ace/Install｜Remove Overlay Canvas (Video Panel)`；Remove 時另一面板仍用合成層就保留隱藏圖層與 Passthrough 排序。
  - 確認面板＋七步洗手海報（2026-11-18，使用者反映海報糊、像主面板改合成層前）：
    - 原因有二：海報原圖只有 700×495（當初是貼進對話的圖，已被縮小，說明小字只有約 10 px 高），卻顯示成 44×31 cm，約 0.7 m 看實機能顯示約 870 px，原圖被放大；且確認面板 `UI_NextBtn` 是一般 Canvas，在眼睛畫面裡再被重新取樣一次。
    - 海報浮在對話框上方、超出對話框 Canvas 的矩形，合成層只畫 Canvas 自己的範圍 → 海報移到自己的世界空間 Canvas `UI_NextBtn/PosterCanvas`（440×311、pivot 底邊中央、1 px = 1 mm），`UIStepController.illustrationRoot` 指向它，由它定位（世界座標，對話框頂邊上方 12 mm）與顯示／隱藏。對話框 `CanvasRoot` 與 `PosterCanvas` 各掛 `OVROverlayCanvas`（設定同主面板）。對話框卡片在 `CanvasRoot` 矩形內，不會被裁；觸控 Surface 仍是 442×330。
    - 海報貼圖 Android 改 ASTC 4×4（小字邊緣不糊色塊）、上限 4096（換高解析度原圖不會被縮），保留 mipmap。
    - 選單 `Tools/Ace/Install｜Remove Overlay Canvas (Confirm Panel + Poster)`。
    - **原圖解析度仍是上限**：要真正清楚需要海報原始檔（寬至少 2000 px），覆蓋 `Assets/Ace/Images/HandWashing7Steps.jpg`（同檔名，引用不變）即可。
    - Play Mode：洗手步驟海報在對話框上方 12 mm、置中同平面、兩個合成層啟用；束袋步驟不顯示海報；按確認正常前進。Console 無 error。清晰度要實機確認（Editor 動態解析度低）。

## 水瓶／漂白錠材質與搖晃偵測（2026-11-06）

- 實機破圖原因與修正（`Tools/Ace/Fix Bottle And Cloth Materials`，`RuntimeModelInstaller.InstallBottleMaterials`，完整安裝也會執行）：
  - 兩個水瓶的瓶身、瓶蓋、液體 Renderer 都只有一個 submesh，卻掛三個材質（舊 fiji／waterbottle 模型留下的），同一面畫三次：透明瓶身疊成半白並和標籤打架，瓶蓋三色互蓋；液體只有第一層會被 `PourOnTargetHandler` 換掉，加漂白錠後看不出顏色變化。現在各一個材質：`Mat/RuntimeModels/BottleGlass`（URP Lit 透明）、`BottleCap`、液體 `liquid_shader`。
  - 標籤半徑和瓶身只差 0.2 mm → `Label` 的 x/z 縮放 1.02，往外推約 0.8 mm。
  - `shader/liquid.shadergraph` 由透明改為不透明＋Alpha Clip（alpha 原本就只有 0／1）：寫入深度後不會和瓶身玻璃、器材箱壁隨視角互換前後。不要再改回透明，或用佇列排序取代——液體排在其他透明物之前畫時，後面的箱壁會蓋過液體。
  - 漂白錠罐 PillFlask 原檔材質為透明且不寫深度，瓶蓋內側透出來像缺口 → 改不透明 `BleachFlask`。（2026-11-18 已換成使用者提供的模型，見「漂白錠罐模型與錠片掉落特效」）
  - 漂白水抹布 `ClothBleach`：2026-11-06 改亮黃色（0.85, 0.80, 0.18），2026-11-09 使用者認為濕抹布不會是那個顏色，改為深橄欖綠（0.36, 0.47, 0.22）、roughness 0.35：濕布的深色＋光澤，色相偏暖，和清水濕布的偏藍深綠區分。
- Phase4 `Step5_ShakeMix` 改用 `ShakeItemHandler`（item＝`fiji water bottle 2`），不再顯示 Next。預設 8 下、移動門檻 0.3 m/s、轉動門檻 200°/s、停手 1.5 秒歸零；速度先做 0.03 秒低通，靜止拿著與手部追蹤抖動不會計數。
- Play Mode 以 ISDK pointer 事件驗證：倒入漂白錠後水變黃（單一材質）、靜止 1 秒與慢動 2 秒不計、上下搖 3 Hz 約 1.3 秒完成、只轉手腕也能完成、搖 3 下後停 2 秒歸零、上一步回來重新計數、離開步驟恢復倒水偵測，Console 無 error。
- 用過的瓶罐在最後一次使用後立刻丟（學員手上還拿著）：Phase4 新增 `Step1b_DisposeWaterBottle`（清水瓶，粉末情境 Phase3 也用過它）、`Step4b_DisposeBleachJar`（漂白錠罐）、`Step6b_DisposeBleachBottle`（水2／漂白水瓶），皆為 `DisposeItemHandler`，袋口 `WasteOpening`、距離 0.2 m，沿用丟抹布步驟。原步驟物件名稱保留不改號，面板標題「步驟 N」依新順序重編為 1～12。文字依使用者指定格式「將使用過的＿丟入毒性廢棄物雙層垃圾袋中。」；新步驟尚無語音，其他步驟語音中的步驟編號待使用者重錄時一併更正。Play Mode：倒完即進入丟棄步驟、丟進袋子才前進、放桌上不算、上一步瓶子回來可再丟、重來三個瓶子回到原位，Console 無 error。
- 丟入雙層袋的步驟文字統一為「將使用過的＿丟入毒性廢棄物雙層垃圾袋中。」（使用者指定格式）：Phase3 看護墊（含 `ScenarioStepText` 兩種情境）、Phase4 清水抹布／漂白水抹布與三個瓶罐、Phase6 警戒帶。Phase5 脫除說明與 Phase6 整袋丟桶不屬此格式，未改。

## 垃圾袋位置與漂白水顏色（2026-11-09）

- 垃圾袋跟著放置區：學員在 Phase3 把摺好的袋子（`bag`）放到 `WasteBag_placeZone` 後，`onItemPlaced` 隱藏小袋子、顯示整組 `DeskTrashBin`。原本整組袋子在放置區南方 47 cm 的舊位置，看起來像出現在別處。現在 `DeskTrashBin` 平移 (0.031, 0, 0.467)，袋子中心與放置區水平重合；袋口 `WasteOpening`（所有丟入雙層袋的步驟目標）跟著移到 (-0.116, 0.50, 2.766)。Phase6 內／外層束口確認面板的定位點 `step3_UI_position`、`step6_UI_position` 同量平移，維持在袋子上方。`RuntimeModelInstaller.InstallBags` 的袋子中心改由放置區位置計算，重跑工具不會回到舊座標。
- 放置區的方塊標記與「毒性廢棄物雙層塑膠袋」標籤收進 `WasteBag_placeZone/WaitingVisual`，接 `PlacementZone.waitingVisual`：袋子出現時隱藏（否則會疊在袋子裡），重來時恢復；放置區本身的 MeshRenderer 已停用，判定不變。
- 漂白水顏色分三段：清水 `liquid_shader`（藍綠）→ 加錠後 `liquid_shader unmixed`（混濁淡青，Phase4 `Step4_AddBleach` 的 wetMaterial）→ 搖勻後 `liquid_shader 1`（淡黃）。`Step5_ShakeMix` 的 `ShakeItemHandler` 搖晃時用暫時材質依進度漸變顏色。
- Play Mode：放袋後袋子中心與放置區水平距離 0、標記隱藏；水瓶丟進新位置袋子成功；加錠後為未搖勻色，搖到一半為中間色，搖完換成淡黃；從下一步回到搖晃恢復未搖勻、再回加錠後步驟仍為未搖勻；Phase6 兩個束口面板出現在新定位點；重來後清水、袋子隱藏、標記恢復，Console 無 error。

## PPE 穿戴合併為一步、依序判定（2026-11-10）

- 使用者要求：示範影片改成從頭到尾一支（可重播、拖曳），所以五項穿戴合併成一個步驟，靠「有沒有依序穿」決定能否前進；順序不對就戴不上。使用者選定：跳出 UI 顯示「穿戴順序不正確」＋提示音；開場照列順序、穿戴中只顯示件數；影片播放中即可穿；暫不記錄錯誤次數。
- Phase2 由 7 步改為 3 步：`Step0_Intro` → `Step1_DonPPE`（沿用原髮帽步驟物件，影片 `PPE_Donning.mp4`，語音清空待使用者重錄）→ `Step2_Complete`（原 `Step6_Complete` 改名）。舊 `Step2_Goggles`～`Step5_Gloves` 已刪除；`CordonBoundaryMonitor.entryStep` 改指 `Step1_DonPPE`，HasPassed 語意不變（完成整套才可進警戒區）。
- 上一步：穿戴中按上一步回開場，`Step0_Intro.snapshotObjects` 含全部 PPE（2026-11-11 起六件），已戴的回到桌上；再進穿戴步驟全部重新開始。從完成頁按上一步也是全部重來（不做單件撤回）。
- 順序錯誤提示：`[BuildingBlock] Camera Rig/WearOrderWarningPanel`（複製警戒區警告面板版型，橘色），`TimedWarningPopup` 顯示 2.5 秒、在視線前 0.55 m 略低 0.12 m 處跟隨，避免和警戒區紅色面板重疊。提示音由 `WarningTone` 程式產生低音雙響（330→247 Hz），和警戒區高音嗶聲（988→740 Hz）區分；欄位 `clip` 可換音檔。
- 誤報防護：只看手上拿著的物品，且要停在穿戴位置 0.4 秒；拿起或路過手套等短暫經過不提示（Play Mode：手套經過雙手 0.1 秒無提示，停 0.5 秒才提示）。
- 穿戴步驟面板內文兩行＋進度列已是上限（自動字級 9.3），多一行會溢出。
- 由 `Tools/Ace/Install PPE Donning Items`（`PpeDonningInstaller.InstallSteps`／`InstallOrderWarning`）建立，可重複執行；之後放入護目鏡／隔離衣／鞋套模型重跑也會維持合併後的步驟。
- Play Mode（ISDK pointer 模擬，正常啟動後 Debug 進 Phase2）：先拿護目鏡到眼前 → 跳出提示＋提示音、戴不上；依序戴髮帽／護目鏡／隔離衣／鞋套／手套逐件前進（進度 1～4 / 5），戴對一件即收起提示；戴完進完成頁、可進警戒區；穿戴中上一步回開場五件回到桌上、再進入 0 / 5；完成頁上一步五件重來；重來後全部歸位。過程只出現既有的 Meta SDK `CanvasRenderTexture.OnDisable` 例外（隱藏影片面板時；同日以 `CanvasRenderTextureGuard` 修補，見「影片」段）。

## 2026-11-11 調整（手套兩雙、脫除後須離開、警戒繩歸還、影片清晰度）

- 手套分內外兩雙（SOP：內層手套在隔離衣袖口下，外層手套包住袖口）：Phase2 穿戴改為六件，順序 髮帽 → 護目鏡 → 隔離衣 → 鞋套 → `PPE_InnerGloves` → `PPE_OuterGloves`，進度「已穿戴 n / 6」。使用者選擇用顏色區分：內層藍、外層紫（`Mat/RuntimeModels/PPE_InnerGloves_Tint`、`PPE_OuterGloves_Tint`，取代模型原材質），桌上標籤寫「內層手套（藍）」「外層手套（紫）」並用同色字。開場與穿戴步驟面板也寫明（四行、字級 9.3 無溢出）。
  - 擺位（`PpeDonningInstaller.Slots`）：兩雙手套各 28×25 cm，箱子左側（x −1.64～−1.29）只放得下兩排手套＋一排隔離衣／鞋套（最遠 z 0.80，與先前後排相同）。箱蓋往南倒，箱子前方只剩 z 0.195 以南，放得下扁的護目鏡；髮帽放箱子右前方桌角（x −0.63，說明面板旁），第一件就近拿。標籤不超出桌子南緣（`minLabelZ`）。舊的單一 `PPE_Gloves` 重跑工具時刪除。（2026-11-18 箱子移位後已重新擺位，見「桌面重新擺位」）
  - 方塊替代的護目鏡／鞋套換成模型時，尺寸不同要重新檢查 `Slots`。
  - 隔離衣模型：使用者 2026-11-11 提供的隔離衣（原檔 `隔離衣 20261111.glb`，複製為根目錄 `Models/IsolationGown_20261111.glb`，另匯入 `Assets/Ace/Models/` 供檢視、場景未使用）是穿在人台上的立體形狀、高約 1 m，不適合放桌上拿取。第一版用抹布摺疊模型加程式建模的袖子，使用者認為不像。
  - 2026-11-12 改依使用者拍的實物照片（`Models/FoldedGownPhotos/folded_gown_01～06.jpg`）重做，`Models/prepare_folded_gown.py`（Blender）：照片自動找出藍色衣服四角、透視拉正當貼圖（05 頂面有袖口那面、06 底面、02 側面摺邊，存在 `FoldedGownPhotos/derived/`）；幾何是扁平長方包（實物 31×25 cm、中間厚 6.5 cm、邊緣圓），頂面依照片白色處讓袖口平緩隆起約 7 mm、照片明暗細節做成 6 mm 內的小皺摺，側面三層摺邊外鼓。橫放，袖口在學員右前方；13,862 面，三張 1024 貼圖。面朝向以整片判斷（逐面判斷在陡坡會誤翻成黑點）。
  - 擺位：隔離衣那格只放得下 20×16 cm，`Spec.Size` 0.20（實物的 2/3），slot (−1.535, 0.754)，鞋套右移到 −1.36；放實物大小最後一排會到 z 0.92，學員從桌子南側拿不到。
- 脫除後必須離開（`CordonBoundaryMonitor` 規則 3，`IsExitRequired`）：見「警戒範圍監控」。Phase5 開場、脫除步驟、完成頁文字改為「鞋套最後脫，脫完立即跨出警戒線」。
- 警戒繩（`CordonSystem`）：拉線封閉後繩捲放開、移回桌上原位並隱藏（`StowReel`；停用互動元件不一定送出放開事件，手動 `SetHeld(false)`）。撤除時同一個繩捲在桌上原位重新出現（取代 `teardown.prefab` 方塊收線器，prefab 已刪），收完留在手上；`Phase6/Step2_ReturnReel`（原 `Step2_DisposeTape`，`DisposeItemHandler` 換成 `PlaceItemsHandler`）放回 `Cordon/reel_placeZone`（2026-11-20 使用者改回丟入雙層袋，步驟改名 `Step2_DisposeReel`、換回 `DisposeItemHandler`，見最後一節）。警告帶球 `lineBall` 已刪。`CordonHandler` 撤除模式也追蹤繩捲，上一步會還原它的顯示與位置。原步驟語音 `P6_2`（丟入垃圾袋）內容不符已清空，待使用者重錄。
  - 繩捲模型：同日使用者提供 `Optimized/CautionTapeRoll.glb`（黃色警戒帶捲，直立 8.1×15.3×4.8 cm，13,816 面），取代借用的醫療膠帶 `TapeMedical`。`RuntimeModelInstaller.InstallReel`（`Tools/Ace/Install Caution Tape Roll`，完整安裝也會執行）：原尺寸放在 `reel/RuntimeVisual`，根物件縮放改回 1 並貼合 BoxCollider，根物件＝碰撞中心（y 1.034，底部貼桌面），`reel_placeZone`、`ReelRecoveryPoint` 跟著移到新高度；改 ContinuousDynamic 避免穿過桌面。Play Mode：開場直立不倒、拉線後消失、撤除時在原位出現、歸還誤差 1 mm、掉地回到回復點、重來歸位。
- 影片清晰度：Android 位元率 Medium → High（Unity 轉檔最高檔；三支 43.3／24.7／12.0 → 57.9／33.5／16.1 MB，合計約 80 → 108 MB，轉檔約 3 分鐘；解析度維持 1080p：面板 1.5 m 寬，在頭盔上不到 1000 px，4K 不會更清楚、解碼更重）；影片面板改用合成層，見「字型與說明面板合成層」。
- 上一步的回復點：2026-11-10 改成還原快照後用當下位置重記，但快照當下若拿在手上（例如歸還繩捲步驟），還原後會把空中位置記成回復點。改為快照時一併記下回復點，上一步原樣還原。
- Play Mode（正常啟動後 Debug 跳步，ISDK pointer 模擬手持、移動 Camera Rig 模擬走位）：六件依序穿戴、外層先拿跳提示且戴不上、完成頁上一步六件重來、開場↔穿戴切換影片面板合成層正常；拉線封閉繩捲消失、上一步回桌上；脫除確認後 3 秒內不警告、之後在線內警告、出去停止、再進去又警告、回脫除步驟恢復須在線內；撤除用原繩捲、收完在手上、放回原位誤差 1 mm、上一步後掉地回到回復點不自動完成、重來歸位；三支影片在合成層上播放、Phase6 第 4→5 步接續播，Console 無 error。

## 布料物理（2026-11-12）

使用者要求隔離衣與抹布改成布料物理，只在拿在手上時變形（省 Quest 效能），只換外觀：碰撞體、抓取、穿戴、擦拭、倒水目標、放置與快照都還是原物件，步驟判定不受影響。

**關鍵限制**：Unity Cloth 逐頂點模擬，頂點之間只靠網格的邊連結。網格裡互不相連的部分會各自掉落、擺動。第一版在實機上出現兩個問題，都是這個原因：袖口和衣服分離、抹布像碎掉。

- `HeldClothVisual`（Interactables，隔離衣用）：掛在可抓取物件根部，偵測 `Grabbable.SelectingPointsCount`，手持時開 `Cloth`、放下時關閉（SkinnedMeshRenderer 回到原形狀）。物件被停用時（穿上隱藏、上一步還原）只做標記，啟用後第一個 LateUpdate 再重設，避免在父物件停用途中切換子物件。
- 隔離衣（`PpeDonningInstaller.InstallHangingGown`，Unity Cloth）：
  - 拿起桌上摺好的那包時，`RuntimeVisual` 隱藏、改顯示子物件 `HangingVisual`：整件隔離衣從手上垂下。`hangUpright` 讓它保持直立、正面轉向主攝影機，衣領在手持點上方 3 cm。
  - 模型 `Optimized/GownHanging.glb` 由 `Models/prepare_hanging_gown.py` 從使用者的立體隔離衣減面到約 3,000 面，衣身改成實物照片的天藍色。
  - 衣領上緣 5 cm 固定，往下越遠越能擺，衣襬最多 18 cm（保留衣服形狀，不塌成一片）。
  - 穿上後物件隱藏；沒穿就放手，變回摺好的那包落下。
  - 袖口處理：原檔 `Models/IsolationGown_20261111.glb` 是三個獨立物件：衣身和兩個封閉的袖口環。袖子末端收窄，插進袖口環的厚度裡，空間上交疊但網格不相連。
    - `Models/join_gown_cuffs.py` 在完整解析度上把衣身和兩個袖口做布林聯集（Exact、容許小破洞、材質帶過來），輸出 `Models/IsolationGown_20261111_joined.glb`，約 2.7 萬面、一整塊，原檔不動。
    - 插在環裡的那段袖子被吃掉，袖子表面直接接上袖口，手口保留。
    - 布林運算前先合併頂點：glTF 匯入時頂點在貼圖接縫處是拆開的，不合併網格就不封閉，減面也會沿接縫碎成幾十片。
    - `prepare_hanging_gown.py` 再從這個檔案減面，並檢查仍是一整塊：1,491 個布料粒子，其中 46 個由袖口和袖子共用。
  - Unity Cloth 會自動合併位置完全相同的頂點，跨材質也一樣，所以袖口與袖子的交界頂點在 Unity 裡就是同一個粒子。
- 抹布（`cloth`、`cloth2`，`RuntimeModelInstaller.InstallCloths`，單獨選單 `Tools/Ace/Install Soft Wiping Cloths`）：使用者選「摺著但變軟」，**不用 Unity Cloth**，改用 `HeldClothDroop`（Interactables）。
  - 為什麼不用 Cloth：摺疊布模型是 5 片互不相連的布層疊成的，逐頂點模擬會各層各自垂動、看起來像碎掉。沒辦法焊成一塊，因為各層只在摺邊相接。
  - 運作方式：四個角各有一個彈簧質點跟著手。重力造成下垂，對世界速度的阻尼造成甩動和拖曳。只取垂直布面的分量，沿布面位移會把布拉長。
  - 每個頂點依布面位置雙線性內插四角位移，再乘上「中心 4 cm 為 0、往角落平滑到 1」的權重；法線依斜率傾斜。同一個布面位置的上下層位移相同，所以不會裂開。
  - 剛度由「水平靜止時角落下垂 2.2 cm」反推（約 3.4 Hz），阻尼比 0.3，角落最多偏 4 cm。放下後 0.15 秒恢復平整並換回共用網格。
  - 外觀 `cloth_sim`／`clothe2_sim` 名稱不變，倒水步驟以它為目標換材質。外觀改回 MeshRenderer，網格 `Optimized/FoldedClothSim.asset` 用公尺單位；外觀用反向縮放抵銷根物件的非等比縮放，下垂距離才是真實公尺。
  - 材質恢復原本的雙面。不再有層間穿插，原模型的開放布邊需要雙面。
  - 層間錯開（2026-11-12 使用者回報仍有破圖、建議讓五片散開）：幾片布的底面高度完全相同，重疊處互相搶深度，邊緣出現黑線、閃爍。`ClothSetup.SpreadIslands` 產生 `FoldedClothSim` 時把互不相連的片（0.01 mm 內的頂點視為相連，實際 3 片）依平均高度由低到高、每片多墊高 1 mm（`ClothLayerSpacing`），最底層仍貼桌面，總高 1.7→1.93 cm。
  - 單獨選單會接著套用 `InstallBottleMaterials`，否則漂白水抹布的深橄欖綠會被算回基本色。
- 雙層網格：隔離衣衣身是「加厚」的封閉雙層殼，模擬時內層會穿出外層，雙面材質下會露出深色背面斑點。衣身材質 `GownHangingFabric` 改成只畫正面；袖口維持雙面。
- 共用工具 `Assets/Editor/ClothSetup.cs`：
  - 產生可讀網格資產（已存在就原地更新、保留 GUID）。
  - 換成 SkinnedMeshRenderer＋Cloth，依規則寫入每個頂點的 `maxDistance`（`Cloth.coefficients` 在編輯器設定後存進場景）。
  - **原地更新不可用 `EditorUtility.CopySerialized`**：頂點數改變時已上傳的 GPU 緩衝不會更新，畫出一團亂三角形，隔離衣重做後一度整件看不到。改用 Mesh API 清空後逐項寫入。
- Play Mode（ISDK pointer 模擬）：
  - 抹布：水平靜止時四角正好下垂 2.2 cm、無水平拉伸；上下甩動時四角在 ±4 cm 上限內擺動；快速翻轉 70° 時前後兩邊反向甩動，約 0.5 秒穩定在 0.75 cm（= 2.2 cm × cos70°）；放手換回共用網格；倒水兩個步驟都換到新的 MeshRenderer。
  - 隔離衣（布林聯集版）：左右甩 ±25 cm 時衣襬移動 19 cm，袖口到最近袖子頂點的距離最多只比靜止時多 0.6 cm（不再分離），截圖確認白色袖口接在袖子末端；放手後垂掛外觀收起。
  - Console 無 error。Quest 實機效能未測（同時最多一件 Cloth 在模擬，抹布變形成本可忽略）。

## 護目鏡、鞋套模型（2026-11-17）

使用者提供護目鏡（`safety_glasses.fbx`）與鞋套（`20261112 (調整白色帶子).glb`），取代方塊替代外觀。`Models/prepare_ppe_models.py`（Blender）產生 `Optimized/Goggles.glb`、`ShoeCovers.glb`，`Tools/Ace/Install PPE Donning Items` 安裝（只對這兩個模型套用執行期匯入設定：關閉讀寫、GPU instancing、貼圖壓縮；隔離衣垂掛版要保持可讀，不能一起套）。

- 護目鏡：原檔 13.7 萬面、3 張 4K 貼圖，實物大小。
  - 減到 9,000 面，從原始網格烘焙 1K 切線空間法線貼圖（PNG）。只轉移頂點法線補不回減面後大片曲面鏡片的光影起伏；4,000、6,000 面時鏡片仍有紋路或下緣暗斑。
  - 原顏色貼圖整張接近白色（表示透明塑膠），改成淡藍灰亮面、不用顏色貼圖。原本不透明（放在半透明器材箱附近，Quest 上前後重疊容易顯示錯亂，同水瓶）；2026-11-18 使用者要求透明一點、箱子也已移開，安裝工具改成同色半透明（見「桌面重新擺位」）。
  - 鏡腳往內摺起（收納狀態）：打開時深 16 cm，桌上沒有位置。右腳摺 92°、左腳 80°，兩腳在鏡片後方前後錯開不穿插；摺起後 14.3×9 cm。原檔鏡片朝北，安裝時轉 180° 朝向學員。
- 鞋套：原檔 24 萬面（鞋身一個網格兩片＋左右鬆緊帶），比例約實物 3 倍。每個網格先合併接縫頂點再依面數比例減到合計約 4,000 面，轉移原始法線保留皺褶光影；縮回實物（單隻長 32 cm）。
- 桌面擺位（`Slots`，已由 2026-11-18 擺位取代）：箱子前方被倒下的箱蓋佔到 z 0.188，只剩約 8 cm 可放（扣標籤），護目鏡移到右側桌角髮帽北邊。鞋套 2/3 大小仍會壓到外層手套，縮成 17 cm（約 53%）。
- Play Mode（ISDK pointer 模擬）：六件依序拿到各自穿戴位置都在 0.5 秒內判定穿上，前進到穿戴完成；Console 無 error。

## 桌面重新擺位（2026-11-18）

使用者把器材箱移到桌子中段（`Container` 在 x −1.20～−0.62、z 0.71～1.29；箱內器材是它的子物件，一起移動），要求穿戴物品放在一起、警戒繩與警示牌重新擺位，且這兩種的位置也要像器材擺放區（清水等）一樣有方格和文字。箱子南側桌面 z 0.08～0.70（62 cm 深）全部重新安排：

- 穿戴物品（`PpeDonningInstaller.Slots`＋N95）集中在西側 x −1.64～−0.89，學員從桌子南側（警戒線外）拿，最遠到 z 0.66（原本 0.84）：
  - 前排由東往西依穿戴順序：髮帽｜護目鏡（後方 N95）｜隔離衣｜鞋套；後排由西往東接續：內層手套｜外層手套。左右、前後都留約 3 cm，標籤在物品南側。
  - N95 原位置被移過來的箱子蓋住，放到護目鏡後方，標籤「N95 口罩」同 PPE 樣式（`Phase1/DeskMarkers/Label_N95`）。N95 碰撞體比外觀高 3 cm，貼桌後外觀下緣（耳帶）在桌面下，與先前落下靜止時相同。
- 警示牌兩面、警戒繩捲（`DeskLayoutInstaller`，`Tools/Ace/Arrange Desk Signs, Reel And N95`）在東側 x −0.87～−0.55 由南往北一列，學員 Phase1 從東側拿、Phase6 放回：
  - 警示牌改成牌面朝南（三角框平面朝 ±z，原本朝東）：朝東時兩面前後排要 66 cm 深，放不下。從東側正面看是側面，從說明面板旁斜看可辨識三角框。
  - 方格：半透明方塊平貼桌面（沿用器材擺放區的 `tranparent.mat`），大小＝底面＋各邊 0.5 cm，繩捲至少 10 cm；舊的警示牌放置區 10 cm 方塊在牌子樞紐高度（離桌 8.6 cm）浮在牌子裡，已移除。
  - 文字：白字，角度同清水等（75°, 270°，朝東側學員），放在方格東側離桌緣 3.2 cm；三組沿桌緣排成一列，字級 0.42（清水等為 0.54）才分得開，間隔 6.7 cm 以上。
  - 放置區 `sign_placeZone`／`sign_placeZone2` 從器材箱移到 `Phase1` 底下並對齊警示牌初始位置；`reel_placeZone` 對齊繩捲原位，`ReelRecoveryPoint` 借用北邊警示牌方格（撤除與歸還時警示牌還在地上）。
- 護目鏡改半透明（使用者要求透明一點）：`PpeDonningInstaller.ApplyClear` 把模型材質換成 URP Lit 半透明 `PPE_Goggles_Clear.mat`（同色、不透明度 0.4、沿用烘焙法線貼圖、保留高光），只畫正面、不寫深度、不投影。整件同一顏色，前後兩層疊色與繪製順序無關，不會排序錯亂；箱子已移開，不會和半透明箱壁前後重疊。
- 語音稿同步更新兩句（`VoiceScript_2026-11-12.csv`）：P2_0「裝備在器材箱周圍」→「器材箱前方」，P6_2「（器材箱右側）」→「（標示「警戒繩」的方格）」。`PpeDonningInstaller` 內建的開場／穿戴文字改成與語音稿一致——之前重跑此工具會把面板蓋回舊文字（2026-11-17 起 P2_0、P2_1 面板一度是舊稿，已由 `Apply Voice Script Texts` 還原）。
- 驗證：
  - 編輯器重疊檢查：物品之間、物品與箱子、標籤之間 0 處。
  - Play Mode 正常啟動 16 秒：所有桌上物品位移 ≤ 2 mm、無傾倒。
  - 實際拉線封閉後撤除：繩捲立在 P1 頂上（kinematic）；收兩根後半空放手回到 P3 頂上；再收完四根仍在手上，前進到歸還步驟；放回新位置誤差 1 mm 並鎖定。
  - 重來：繩捲回到新原位。
  - Phase6 撤除警示牌：兩面交換放回各自吸附到新方格（誤差 1 mm、角度一致）並前進。
  - 面板無溢出，Console 無 error。
- （已過時）2026-11-26 桌子拿掉，`SupplyBoxLayout` 改寫成地上器材箱的擺位（`Tools/Ace/Arrange Floor Supply Box`），`DeskLayoutInstaller` 已刪除。

## 漂白錠罐模型與錠片掉落特效（2026-11-18）

使用者提供漂白錠罐模型（`漂白錠(瓶子).glb`，院內實際標籤：漂白錠 7 顆 2.5 g 泡 500 ml 清水、骷髏「漂白錠 勿食」），並要求倒入特效要像真的有錠片掉落（原本是一片白色方形看板粒子往下飄，看不出是什麼）。`Tools/Ace/Install Bleach Tablet Bottle`（`BleachBottleInstaller`）原地替換外觀與特效，不動器材箱與其他器材；完整安裝 `InstallBoxAndBottle` 也改呼叫它。

- 模型（`Models/prepare_bleach_bottle.py` → `Optimized/BleachTabletBottle.glb`，0.26 MB）：
  - 原檔 44 MB 幾乎都是兩張貼圖：8K 法線貼圖整張是平的、4K 金屬度／粗糙度整張同值，拿掉改材質數值（白色亮面塑膠，粗糙度 0.3）。標籤貼圖縮到 1024×653；原標籤材質金屬度 1（Unity 會變暗）改 0。
  - 4,312 面不減（瓶蓋防滑紋 3,836 面，減面會糊）；瓶身＋瓶蓋與標籤合成一個網格兩個材質。
  - 標籤半徑只比瓶身大 0.16 mm，Quest 上會深度互搶（同水瓶），徑向放大 1.2%（約 0.6 mm）。
  - 實物大小高 14.5 cm、直徑 7.2 cm（和舊藥罐相同）。骷髏框由標籤 UV 找出方位轉到正面；安裝時朝世界 +X，罐子偏航設 0——放到 `Bleach_placeZone` 會套用放置區角度（偏航 0），框正好朝警戒區內的學員，箱子裡開場也同角度。
  - 不再加「漂白錠」TMP 文字（標籤已印）。舊 `RuntimeModelInstaller.InstallBottleMaterials` 會把罐子材質蓋成 `BleachFlask`，已移除那段。
  - `top`（倒出射線起點）移到新瓶蓋頂中心；它身上的膠囊碰撞體是舊瓶蓋形狀，移過來會凸出 1.3 cm、讓錠片一出來就撞到消失，已關閉（新瓶蓋在根物件 BoxCollider 內）。
- 錠片特效 `bleach/TabletParticles`（取代 `top/water_particle`）：
  - 網格粒子 `BleachTablet.asset`（程式產生的圓角錠片：直徑 2 cm、厚 5.6 mm、24 等分，可讀網格）＋ `BleachTablet.mat`（URP Particles/Lit 不透明白色）。標籤寫 7 顆 → 每次傾倒（超過 100°）依序掉 7 顆、間隔 0.16 秒，不循環；再傾倒一次會再掉一輪。
  - 隨機初始角度＋三軸翻滾（±9 rad/s）、重力 1、世界座標模擬；大小與速度用世界單位（ScalingMode.Shape，不受罐子 0.07 縮放影響）。
  - 出口速度 0.06～0.14 m/s、錐角 8°：錠片是從瓶口滑出來；原先 0.18～0.32 會往前飛 4 cm 掉到水瓶外，和「瓶口正下方射線對準」的判定不一致。
  - 發射點在瓶蓋頂外 1.5 cm：傾斜超過 100° 時錠片一路在瓶口平面外側，不會撞到罐子自己。碰撞（World、High）碰到任何碰撞體就消失（lifetimeLoss 1）：倒準時消失在水瓶頂，看起來像掉進瓶裡；沒對準掉在桌上也會消失。
- 驗證（Play Mode，ISDK pointer 模擬抓取）：Phase4 `Step4_AddBleach` 傾斜 120° 對準清水 2 → 步驟前進、水換成「加錠未搖勻」材質；逐幀模擬 7 顆都消失在清水 2 瓶頂（離瓶軸 2.2～3.9 cm、碰撞體半徑 3.8 cm），同時最多 1 顆在空中；截圖確認是翻滾的白色錠片。Console 無 error。瓶蓋倒的時候仍蓋著（錠片從瓶蓋處出來），未做開蓋。

## 步驟引導與擦拭濕潤層（2026-11-18）

使用者反映學員常分不清當下步驟是要實作還是按下一步；並希望 Phase4「去除活性」看得到表面有漂白水覆蓋。討論後決定：面板上的「實作／按下一步」標籤不做，做目標標記＋視線外方向箭頭，一直顯示並保留開關；擦拭後加濕潤層（清水也加）。`Tools/Ace/Install Step Guide And Wet Films`（`StepGuideInstaller`）安裝，可重複執行。

- 步驟引導 `TutorialRoot/StepGuide`（`StepGuide`，`guidesEnabled` 總開關，之後考核模式可關）：
  - 目標由各 Handler 實作 `IStepGuide.CollectGuideTargets` 每幀回報，不需逐步設定；新步驟用既有 Handler 會自動有引導。`StepController.CollectGuideTargets`、`TutorialPhase.CurrentStep` 轉接。
  - 規則：
    - 「拿工具→對目標」兩段式：倒水、加錠（瓶子→倒的目標）、擦拭（抹布／看護墊→擦拭區）、丟棄（物品→袋口或收集區）、繩捲（繩捲→下一根要繞過／收回的樁，`CordonSystem.GuidePost`）。
    - 擺放：手上拿著 → 可以放的位置；沒拿 → 還沒放好的物品（`PlacementZone.PlacedItem`）。
    - 穿戴 N95、搖晃：還沒拿起時標物品，拿在手上不標。
    - 依序穿戴 PPE：標出**所有**還沒穿上的裝備，不只下一件——2026-11-10 使用者決定穿戴中不提示下一件，順序是學習重點。
    - 只按下一步：說明面板「下一步」按鈕（`InstructionPanel.NextButton`）；跳在別處的確認面板（束袋、脫裝備、洗手）：面板本身。這兩種只出方向箭頭、不加標記。開課面板與結訓時不顯示。
  - 目標標記：青色立體向下箭頭（圓錐＋短柄，5 cm），在目標頂部上方 4 cm，上下浮動 1.5 cm。頂部取目標的實體碰撞體，沒有就往上找最近一層有碰撞體的父物件（瓶內液體 → 瓶子），再沒有用外觀（不含旁邊的說明文字）。7 cm 時往下看箱內會像標在後面的物品上，拉近到 4 cm。
  - 方向箭頭：目標偏離視線超過 40° 且持續 1 秒才出現，回到 30° 內消失（遲滯避免閃爍）；固定在眼前 0.7 m、離視線中心 0.16 m（約 13°）的外圈，指向目標在視野平面上的方向（正後方預設往右），長 6 cm、深色外框、輕微脈動。
  - 材質用自訂 shader `Ace/Guide`（單色＋簡單明暗、可設定 ZTest）：URP Unlit 不能設 ZTest，方向箭頭要 ZTest Always 永遠在最前面；目標標記用 LEqual。
- 擦拭濕潤層 `Ace/Phase4/WetFilm_Water`、`WetFilm_Bleach`（`WetFilm`，平放 Quad，比擦拭區大 25%）：
  - 擦拭步驟上的 `WetFilmStep`（IStepLifecycle）開關「顯示中」，擦到哪一格那一格浮現（0.4 秒）；兩層共用 `clean_wipeZone`，只有顯示中的那層會出現。
  - 形狀：每格進度雙線性內插成團塊，Perlin 雜訊打亂邊界（約 1/3 格寬柔邊）、加淡擦拭紋（0.15；0.3 時是明顯橫紋）。材質 URP Lit 半透明、光滑度 0.92、保留高光（看起來濕）。
  - 清水：深灰微冷色、不透明度 0.20（地面稍暗＋反光＝濕地板；淺色半透明試看像白霧），擦完 3 秒開始乾、4 秒乾完。漂白水：比搖勻後漂白水更淡的黃（1, 0.97, 0.80）、0.24，保留到進入 P6_0（Phase6 `Step0_Timer`，`keepUntilStep`；原本到 Phase4 結束，2026-11-18 使用者改）之後 3 秒淡出。
  - WipeZone 重設（上一步、重來、重新進入擦拭步驟）清空；沒擦完就離開擦拭步驟（上一步）也清空，回來重擦再出現。
- 驗證（Play Mode，正常啟動無 error）：
  - 濕潤層：擦半區只出現在擦過的格子；清水擦完約 7 秒乾完；漂白水擦完後在丟抹布、等待去活性、完成步驟都在，進 Phase5 後 3 秒消失；擦一半按上一步清空、重進為 0。淺色地板截圖確認清水是較暗的濕痕、漂白水是很淡的黃。
  - 引導：20 個步驟的目標都正確；拿起抹布／漂白錠罐／看護墊／抹布丟棄時目標改成擦拭區／清水 2／看護墊放置區／袋口；看著目標時箭頭隱藏，轉開 102° 後 1 秒出現並指向左下。開課面板期間不顯示。
  - 實機待確認：標記顏色與大小、箭頭位置是否干擾、頭部鎖定箭頭的舒適度。

## 毒性廢棄物桶改腳踏式醫療桶（2026-11-18）

使用者要求 Phase6 的毒性廢棄物垃圾桶（`Phase6/trashCan`，原本是附輪子、約 1 m 寬的大型垃圾車）改成腳踏式醫療桶的樣子（參考 80 L 醫療桶，47.5×41.5×68.5 cm），顏色改紅色。`Tools/Ace/Install Cytotoxic Waste Bin`（`WasteBinInstaller`）安裝，可重複執行。

- 模型用程式建（`Models/prepare_waste_bin.py` → `Optimized/CytotoxicWasteBin.glb`，2,208 面、58 KB，無貼圖）：上寬下窄圓角方桶（底 39.7×34.7、頂 44×38.5 cm、壁厚 7 mm，有內壁內底，開蓋看得到桶內）、外翻桶唇、後方鉸鏈軸與鉸鏈座、前方下緣踏板（凸出 5 cm）、正面白色標籤底板；桶蓋是獨立節點、原點在鉸鏈軸上。整體 47.4×41.8×68.5 cm（踏板另凸 2.3 cm）。
- 材質換成 URP Lit（`WasteBin_Red／Pedal／Hinge／Label`）。場景兩盞主光都從南邊照，朝北的正面（學員看的那面）只有環境光、紅色變暗紅，加 0.35 倍底色的自發光補亮。注意：URP 的 `_EMISSION` 關鍵字依 GI 旗標重算（要有 `AnyEmissive`），直接 `EnableKeyword` 會被材質驗證蓋掉，所以旗標設 `RealtimeEmissive` 再呼叫 `BaseShaderGUI.SetMaterialKeywords`。
- 位置：原本收集區中心 (2.575, 0, -0.736)，桶底離地 2 mm；正面（踏板、標籤）朝北——學員從警戒區（西北方）走過來，步驟 8 確認面板也在桶子北側。舊外觀（`cap`、`trash_can_finish`、`wheel_1~4`）停用保留。
- 標籤文字用 TextMeshPro：「毒性廢棄物」（紅、粗體）＋「Cytotoxic Waste」，與步驟文字「毒性廢棄物垃圾桶」一致。TMP 的 RectTransform 掛在一般 Transform 底下時，存檔只留 anchoredPosition，設的 localPosition 重新載入後遺失（兩行字疊在中心）；改成外層一般 Transform 定位、TMP 在原點。
- 桶蓋 `HingedLid`（轉 `RuntimeVisual/LidHinge`，開 95°、開 0.35 秒／關 0.6 秒、蓋子無碰撞體）：學員沒辦法用腳踩踏板，改由 `OpenLidStep`（IStepLifecycle）在 `Step7_DisposeBag`、`Step8_RemoveN95`、`Step8b_RemoveGloves`（2026-11-26 前為合併的 `Step8_RemoveEquip`）進入時開蓋、離開時蓋回；兩步相連時離開與進入同一幀，不會闔上再打開。
- 判定配合新桶身：
  - 四面碰撞牆（`front/back/left/right`）內面貼齊內壁平均位置（半寬 0.202×0.176 m），高到桶口 0.636 m。
  - `BagDisposalVolume`（步驟 7 `disposalArea`）＝桶內空間往上延伸到桶口上方 25 cm。封好的袋子碰撞體是 34×29×48 cm 硬方塊，斜 45° 放下會架在桶口（中心停在桶口上 24 cm）；真的軟袋會塌進去，所以袋子在桶口正上方、袋底低於桶口就算。放在桶子旁地上不算。
  - `BagDisposalVolume` 原點放在桶口中心：它是觸發區，`StepGuide.TopOf` 找不到實體碰撞體時用它的位置當標記點；放在桶底時拿著袋子的標記會藏在桶裡。
  - `bagPosition`（步驟 7 `wasteBagTarget`，有判定區時只當參考點；其 PlacementZone 沒有 expectedItem，不作用）移到桶內 0.30 m。
- 驗證（Play Mode，正常啟動無 error）：步驟 7 進入時開蓋；袋子正放或斜 45° 從桶口上方 30 cm 放下 → 掉進桶裡、步驟前進到 8、蓋子維持開；放在桶旁不前進；進步驟 9 蓋子闔上。拿著袋子時引導標記在桶口上方 4 cm。（測試中模擬放手時 SDK `ThrowWhenUnselected` 會因假手沒有速度資料丟 NullReference，是測試方式造成，實際手部互動不會。）

## 場景確認面板好按度（2026-11-18）

使用者測試反映說明面板還算好按、場景確認面板（`UI_NextBtn`，Phase6 束內袋／束外袋／脫裝備／洗手，由 `UIHandler` 定位）不好按。比對兩者：觸控元件（Poke＋Ray、門檻）與觸控範圍相同，確認鈕 32×4 cm 比說明面板「下一步」10×4 cm 還大，差別在擺放：

- 說明面板固定不動、往後仰 40°、按鈕高 1.03 m；確認面板直立、按鈕 1.06～1.21 m，且**每幀轉向學員的頭**。
  - 直立面板在胸口以下時手指是往前下方按，按壓大多變成沿面板滑動；SDK `PokeInteractable` 按下途中橫移超過 3 cm（`_cancelSelectTangent`）就取消。
  - 伸手時頭一動面板就轉，按鈕在手指底下滑開，同樣被取消。
  - 洗手面板在洗手台正上方（要越過台面按）。
- 調整（`UIHandler` 新欄位，四個步驟共用預設值）：
  - `tiltBack` 35°：面板固定往後仰（同說明面板的斜面），不隨頭高低改變——2026-11-12「只轉 Y 軸」是避免面板跟著頭前後仰，這裡仍只依學員水平方向轉向。海報由 `UIStepController` 沿面板 up 擺放，跟著同一斜面。0＝回到直立。
  - `freezeDistance` 0.9 m：學員頭部水平距離小於此值，或面板的 Poke／Ray 互動元件處於 Hover／Select 時，不再轉向；較遠時以 `turnSpeed` 平滑轉向。剛顯示時直接轉到定位。
  - 定位點：四個面板中心都降到 1.12 m（按鈕約 1.05 m，同說明面板）；`step9_UI_position` 從洗手台正上方 (2.29, 1.29, 0.86) 移到台子前緣 (2.06, 1.12, 0.86)；`step8_UI_position` (2.56, 1.27, -0.53) → (2.56, 1.12, -0.50)；`step3/6_UI_position` 只降高度（原 1.14）。
- 驗證（Play Mode，正常啟動無 error）：頭在眼高 1.6 m 時，洗手／垃圾桶／束袋三處按鈕都在 1.05 m、離頭部水平 0.44～0.46 m；近處頭左右移 34 cm 面板不轉，走到約 1.8 m 外會轉回正對；面板下緣不碰洗手台、垃圾桶、袋子。實際按壓手感待實機確認。
- 未改：Phase2 影片面板 `ContentUIExample-VideoPlayer`（中心高 2.10 m、1.5 m 寬，在警戒區北側 z 2.82，控制列 1.66～1.78 m、按鈕 6 cm）離穿戴區約 3 m，只能用射線點；位置待使用者決定。

## 場景確認面板直接擺在場景、引導標記可逐步關閉（2026-11-18）

- 場景確認面板（使用者要求直接擺在場景裡、好調整；非該步驟時隱藏）：原本四個 `UIHandler` 步驟共用 `UI_NextBtn`，進入步驟才搬到 `stepN_UI_position` 並轉向學員。改成每步一個面板 `ContentRoot/SceneConfirmPanels/UI_P6_3_SealInnerBag`、`UI_P6_6_SealOuterBag`、`UI_P6_8_RemoveEquip`、`UI_P6_9_WashHands`（`Tools/Ace/Place Scene Confirm Panels`，`SceneConfirmPanelInstaller`）。
  - 第一次放在原定位點、固定朝向學員站的一側（束袋朝南、脫裝備朝北、洗手朝西）並往後仰 35°；`UIHandler.uiPosition` 清空、`faceUser` 關閉——場景裡擺的位置與角度就是學員看到的（`tiltBack`／`freezeDistance` 只在重新勾 `faceUser` 時才作用）。
  - `UIHandler.Start` 把自己的面板藏起來，進入步驟 `Show`、離開或重設 `Hide`。
  - 編輯器預覽：工具把 UIHandler 的 Tip 標題／內文寫進面板文字，洗手面板放上七步洗手海報並對齊。執行時仍由 UIHandler 的 Tip 欄位套文字——改文字要改步驟上的 UIHandler，再重跑工具更新預覽。
  - 重跑工具：已存在的面板只更新文字、海報與接線，不動位置角度（保留使用者調整）。原 `UI_NextBtn` 停用保留當複製來源；`stepN_UI_position` 已不再使用。`Install Overlay Canvas` 工具以名稱找 `UI_NextBtn`，四個面板是複製時就帶著合成層。
  - 束內袋、束外袋兩面板在同一位置（都在袋子上方），編輯器裡會疊在一起。
- 漂白水濕潤層保留到 P6_0：`WetFilm.keepUntilPhaseEnds`（Phase）改為 `keepUntilStep`（StepController），目前步驟是它或已走過它（`TutorialManager.HasPassed`）就開始乾。Phase 間不能按上一步回去，所以不用處理倒退。
- 引導逐步設定 `StepController.guideMode`（`StepGuideMode`：標記＋方向箭頭／只有方向箭頭／不提示）：使用者反映已有箭頭或標示清楚的步驟再加標記會重疊。改「只有方向箭頭」（目標偏離視線時仍提示方向，不在目標上方加標記）：P1_3 擺警示牌（擺放位置閃爍）、P3_1 擺放器材（方格＋文字）、P6_10 收警示牌（方格＋文字）。P3_4 吸附／清除溢灑改「不提示」（溢灑區已有 3D 箭頭 `*_spill_tip`，進入時顯示、離開才隱藏；使用者要求方向箭頭也不要）。清單在 `StepGuideInstaller.GuideModes`。
- 驗證（Play Mode，Console 無 error）：開課面板時四個面板都隱藏；P6_3 只出現束內袋面板、P6_4 沒有面板、P6_9 洗手面板在場景擺的位置與角度且不轉、海報顯示，按確認前進並隱藏。漂白水擦完後進 Phase5 4.5 秒仍在，進 P6_0 後約 3 秒乾掉。P3_1 有 7 個目標但都不加標記，P4_1 倒水仍有標記。

## 新版語音稿與警戒線改回丟棄（2026-11-20）

使用者提供新版逐字稿（`液灑逐字稿v1.csv`，19 段內文與結訓內文修改），確認差異後要求：警戒線改回丟入雙層袋、P5_0 補保留 N95／內層手套、P6_8／P6_9 與確認面板一致（按鈕寫「確認」），其餘照新稿。

- 語音稿：新版存成 `VoiceScript_2026-11-20.csv`（＋`.md`），11-12 版移到 `VoiceTools/archive/`（CSV 沒進 git，直接覆蓋會遺失舊版）。同步工具取檔名最新的一份。使用者的四處決定已寫進新版：P5_0「…請依照順序進行；N95 口罩與內層手套先保留。」；P6_2 改「步驟2：丟棄警戒線／將收好的警戒線丟入毒性廢棄物雙層垃圾袋中。」（步驟物件 `Step2_DisposeReel`）；P6_8 內文與確認面板同為「…完成裝備去除。按「確認」繼續。」；P6_9 同為「…完成後點擊「確認」。」（說明面板在 UIHandler 步驟不顯示「下一步」，要按場景面板的「確認」）。
- `VoiceScriptSync`（`Tools/Ace/Apply Voice Script Texts`）擴充：除內文外也同步「標題」欄（`titleText`／液體粉末標題）、「備註」欄的「場景確認面板另顯示：「標題」內文」（`UIHandler.tipTitle/tipContent`，原樣不斷行），以及「附錄」列之後的元件欄位（「階段」欄＝元件類別、「步驟物件」欄＝物件名稱、「標題」欄＝欄位名稱：警戒區三則警告、穿戴順序警告、結訓標題與內文）。附錄有編號清單時每點一行、點內不斷句，其餘句號後換行。比對都忽略換行。這次更新 30 項；同步後以新版 CSV 對場景 112 項（內文、標題、確認面板、附錄）逐項比對全部一致。改確認面板文字後要重跑 `Place Scene Confirm Panels` 更新編輯器預覽（不動位置）。
- 遊戲文字原本停在 11-18 同步的版本，使用者之後在 CSV 改的 P1_0、P2_0、P2_1、P2_2、P4_0、P5_2、P6_7 等也一併套上。P2_0 不再列出穿戴順序、改由 P2_1 內文列出（使用者定稿，取代 11-10「穿戴中不列順序」；件數仍由 `WearSequenceHandler` 寫入進度列）；`PpeDonningInstaller.IntroBody/WearBody` 同步改，重跑才不會蓋回。
- 面板溢出：52 個版面（含液體／粉末、進度列）都不溢出；P3_1 改成一行冒號接清單，含進度列字級 9.3（下限 9）。
- 警戒線改回丟棄（同 SOP）：`Phase6/Step2_ReturnReel` 改名 `Step2_DisposeReel`，`PlaceItemsHandler`（`reel_placeZone`）換成 `DisposeItemHandler`（item＝`reel`、袋口 `WasteOpening`、0.2 m，同其他丟入雙層袋的步驟）；引導改回「標記＋方向箭頭」（先標繩捲、拿起後標袋口）。此時雙層袋仍是開口狀態（Phase6 Step0–3）。撤線完成時 `CordonSystem` 已結束撤除模式並設 `restorePhysicsOnRelease`，放手恢復物理、落進袋裡。`reel_placeZone` 與桌上「警戒繩」方格保留（Phase1 開場繩捲在那裡）。
- 驗證（Play Mode，Console 無 error）：P6_2 繩捲在袋口上方放開 → 消失、前進到束內袋；上一步繩捲回來；重來繩捲回桌上原位。

## 旁白語音重新產生（2026-11-20）

使用者要求依新版語音稿產生語音並接回，舊語音先不刪。

- 聲音：Microsoft 台灣女聲「曉臻」（`zh-TW-HsiaoChenNeural`，用 `edge-tts` 呼叫 Edge 朗讀的線上服務，文字會送到 Microsoft）。舊旁白（24 kHz／64 kbps mp3）來源不明；拿舊檔 P4_1、P4_2、P6_11 同句比對，曉臻語速和舊檔幾乎相同（長度差 0.5 秒內），曉雨慢約兩成，男聲雲哲目前產生失敗。GPT-SoVITS 自訓舊音色 11-12 試聽因大陸口音被否定，不再使用。
- 讀音：產生前套 `VoiceTools/narration_replacements.txt`（只影響發音）。用音高輪廓確認：曉臻「垃圾」本來就唸 ㄌㄜˋ ㄙㄜˋ，舊規則「垃圾 => 樂色」會被唸成 ㄩㄝˋ 色，已拿掉；「N95」曉臻唸「N 九十五」，維持替換成「N 九五」（同舊旁白）。只唸內文、不唸標題（同舊旁白）。
- `VoiceTools/generate_tts.py`：讀專案根目錄最新的 `VoiceScript_*.csv`，產生 `Chemotherapy_MR/Assets/Ace/Audio/Narration/{建議檔名}.mp3`（49 段，3.7～17.2 秒，句尾約 0.85 秒靜音）。同名覆蓋，Unity 參照不變；只重產朗讀內容、聲音或語速有變的段落（`VoiceTools/tts_cache.json`），`--force` 全部重產，`--only` 指定段落，`--voice`／`--rate` 可換聲音、語速。語音稿已沒有的檔案只列出、不刪。需要 `python -m pip install --user edge-tts`。
- 接回：`Tools/Ace/Apply Voice Script Audio`（`VoiceScriptSync.ApplyAudio`），和文字同步共用 `ResolveRows`（建議檔名→Phase／Step，核對步驟物件名稱）。共用段落接 `StepController.stepAudio`；`_L`／`_P` 接 `ScenarioStepText.liquidAudio/powderAudio`，兩種都有時清掉該步驟的 `stepAudio`。`StepController` 進入步驟時有情境語音就播情境語音。匯入設定和舊檔相同（Decompress On Load、Vorbis 100%、不預載），不用另外調。
- 舊旁白 `Assets/Ace/Audio/P1～P6` 保留未刪；`NewLesson` 已不參照任何舊檔（只剩 `_Recovery` 當機備份場景參照），不會進建置。CSV「目前語音」欄改成新檔名，拿掉「目前無語音／目前誤接」備註。
- 影片音軌：`PPE_Donning`、`PPE_Doffing`、`InnerGloves_Change` 都有連續不停頓的音軌（多半是背景音樂）。2026-11-26 使用者決定播影片的步驟旁白靜音（`StepController`），不再重疊。
- 驗證（Play Mode）：52 個步驟的語音對應全對；粉末情境播 `_P`、`_L` 未載入，液體情境播 `_L`；各步驟進入時語音音源在播放；Console 無 error。

## 桌子拿掉、器材入箱（2026-11-26）

使用者要求的流程大調整（`Tools/Ace/Install No-Desk Flow (2026-11-26)`，`Assets/Editor/NoDeskFlowInstaller.cs`，可重複執行）：

- **沒有桌子**：`env/Desk`、桌上方格與標籤（`Phase1/DeskMarkers`、`Phase2/PPEItems/Labels`）、Phase3 桌上六個放置區連同文字刪除。`DeskLayoutInstaller` 刪除；`PpeDonningInstaller`、`RuntimeModelInstaller` 放物品一律呼叫 `SupplyBoxLayout.PlaceItem`。
- **器材箱放地上**（`SupplyBoxLayout`，`Tools/Ace/Arrange Floor Supply Box`）：東側箱口在警戒線西緣外 4.5 cm，蓋子轉到北側。2026-11-27 起改成物理自然堆放，見下一節〈器材箱改成物理堆放〉（11-26 版是箱內 0.83×1.02 m 的整齊格位）。警示牌歸還放置區、繩捲 `reel_placeZone`／`ReelRecoveryPoint` 由它對齊。
- **非本步驟物品拿不起來**（`StepItemGate`）：`TutorialManager.Start` 對所有步驟 Handler 會用到的可抓物品，把過濾器注入 ISDK `HandGrabInteractable` 的 interactor filter；`Filter` 回傳「目前步驟 `StepController.UsesItem`（Handler 的 `GetTrackedObjects`，不含 `snapshotObjects`）」。開課面板、結訓時都拿不起來。不碰 Grabbable／Interactable 的啟用狀態（鎖定、快照、地板回復會改它），已經拿在手上的不會被搶走。
- **還在箱子裡不算穿上**（`WearableItem` + `StorageBox`）：箱子在地上，蹲下拿鞋套時腳邊錨點、雙手伸進箱子拿手套時兩手都可能已在判定距離內；拿出箱子（箱口上方 5 cm 以上）才判定穿戴與順序錯誤。不用 Trigger Collider，避免倒水、吸附貼合的射線打到它。
- **倒水**：抹布、看護墊可以留在箱裡倒，也可以一手拿著、一手倒（射線命中手上目標的碰撞體即可，使用者確認位置不限）。
- **Phase3 擺放**只剩廢棄物袋（`PlaceItemsHandler.zones` 只有 `WasteBag_placeZone`，位置不變）。引導改回「標記＋方向箭頭」；`StepGuideInstaller.GuideModes` 成為唯一來源，未列出的步驟一律標記＋箭頭。
- **影片步驟旁白靜音**、**Phase5 一件一步**、**Phase6 新手套實際穿戴（`WearItemHandler`，複製內層手套、淺灰白 `PPE_NewGloves_Tint`）**、**脫 N95／脫手套拆兩步**（各自的場景確認面板 `UI_P6_8_RemoveN95`、`UI_P6_9_RemoveGloves`，洗手面板改名 `UI_P6_10_WashHands`）。影片片段：脫除影片 外層手套 0～12.4、護目鏡 12.4～15.4、髮帽 15.4～18.4、隔離衣 18.4～28.9、鞋套 28.9～結尾；換手套影片 脫內層 0～5.6、戴新手套 5.6～結尾（依畫面右側清單亮起與丟入袋子的時間切）。
- 文字與語音：新版語音稿 `VoiceScript_2026-11-26.csv`（54 列），新增／改動 17 段旁白已產生並接回。Phase5、Phase6 後段的建議檔名因插入步驟重新編號。
- 驗證（Play Mode，ISDK pointer 模擬手持）：正常啟動開課面板開著、18 件在箱內；開場物品靜止位移 0 mm；逐步檢查每一步可抓物品（說明／確認步驟 0 件，操作步驟只有該步要用的）；影片步驟旁白不播、說明步驟有播；護目鏡段播到 15.38 秒自動停、上一步回外層手套從 0 秒播到 12.38 秒停；鞋套步驟確認後才要求離開警戒線；新手套在箱內雙手靠近不算、拿出箱子才穿上並前進，上一步退回箱內；一手拿抹布一手倒水完成；擺放廢棄物袋前進；脫 N95／脫手套各自面板確認、桶蓋三步都開；重來 18 件回原位；看護墊掉在箱外地上自動回箱內；Console 無 error。

## 器材箱改成物理堆放（2026-11-27）

使用者反映箱子太大、物品穿模，問不整齊擺、開物理堆在箱子裡會不會更像——改成在編輯器用物理把物品放進箱子，停穩的位置存進場景（`SupplyBoxLayout.Repack`，PPE／模型安裝工具換外觀後也呼叫它）。

- **穿模原因**：收納箱上寬下窄（箱底比箱口每邊窄約 6 cm），原本的碰撞牆照箱口做成直牆，靠牆物品的下半部穿出箱壁。現在碰撞是底板（內底 0.7 cm 高）＋四塊依箱身網格量出斜度（東西 7.9°、南北 9.2°）的薄方塊，內面貼著箱壁內表面。試過直接用箱身網格當非凸 MeshCollider：箱壁是內外兩層薄面，靠著斜牆的物品一直抖、偶爾滑 2 cm，改回方塊。
- **箱子**：箱口 0.68×0.88 m、高 0.30 m（原 0.86×1.05×0.22）。
- **擺法**：全部從高處亂丟試過（手套卡成直立、髮帽架在警示牌上，高出箱口 15 cm），改成「鬆散的兩層」：每件有大概落點（箱底比例座標）＋2.5 cm 亂數偏移、亂數轉向（大件指定方向 ±15°）、±5° 傾斜，從正下方那堆的頂端上方 2 cm 放手，固定亂數種子。底層：警示牌靠北牆立著、東側靠線是看護墊／兩條抹布（平放）與三個瓶罐（立著，膠囊碰撞體躺著會滾到西側離線 44 cm）、廢棄物袋，中間是新手套與外層手套；上層是其餘 PPE、繩捲、N95（Phase2 結束就拿走，壓在 Phase3／4 器材上沒關係）。Phase3／4 器材都在離警戒線 27 cm 內。放完反覆喚醒再模擬，兩輪間位移都小於 3 mm 才存（每次喚醒本來就有 0.5～1.6 mm 微調）；檢查每件都停在箱內。堆疊最高 32.7 cm（髮帽，略高於箱口）。
- **手套碰撞體**：模型手指翹起外觀高 12 cm，碰撞體只取底部 5 cm（`PpeDonningInstaller.FlattenGloveCollider`，三雙手套），否則整堆被墊高、手套被擠得立起來。
- **執行時固定（`StorageBox`）**：執行時整堆一直被喚醒（強制睡眠後 1～30 幀內整堆一起醒，附近沒有任何物件移動，原因未查明），每醒一次就在斜靠處滑一點，90 秒累積近 6 cm；提高摩擦（1.0）與阻尼也止不住。所以箱內靜止 0.5 秒的物品改成 kinematic；拿著東西伸進箱子（離箱內空間 5 cm 內）時全部解除，手離開、停穩後再固定。固定中被拿起的物品放手時解除（ISDK 放手會還原成拿起前的 kinematic，不解除會停在半空）。只解除自己固定的：記下固定時的位置，被別的程式搬走（撤除時繩捲被搬到樁上、快照還原）或改回受重力、鎖定就交還，否則會把立在樁上的繩捲放掉（實測發生過）。
- **收警示牌**：`PlacementZone.storageArea`：放開時在器材箱內就算放回，不吸附、不鎖定，落在堆上；兩個放置區各收一面（兩區都收任一面時同一面會算兩次）。放置區移到箱口中央，拿著警示牌時標記在箱子上方。
- 驗證（Play Mode）：正常啟動 18 件在箱內並固定，開場與「重新練習」後 30 秒位移 0 mm；逐步可拿物品與前一版相同；從堆裡拿髮帽時其他物品解除固定、拿出箱子後重新固定、沒有物品掉出箱外，箱外放手會掉落並由落地回復送回箱內；撤除時繩捲立在樁上不動；往箱內抹布倒水完成步驟；收警示牌放回箱內完成步驟；Console 無 error。

## 器材箱可以搬（2026-11-30）

使用者要求學員自己決定箱子放哪裡：隨時都能搬、伸手抓、按「重新練習」回到預設起點；問到要不要能抬起、傾斜，決定可以抬起、只給小角度傾斜。

- **抓取**（`SupplyBoxLayout.InstallCarry`，`Configure` 也會執行）：器材箱底下的 `CarryHandles`（kinematic 剛體＋`HandGrabInteractable`，設定複製 N95：捏、握都可以）兩個觸發器抓取區，在箱子兩端 Latch 零件（視覺上的把手）的位置，從箱壁內 1 cm 到外側 5 cm：不擋箱內物品，伸手進箱拿東西（北牆內側立著警示牌）也不容易抓到箱子。手部抓取判定用 `Physics.ComputePenetration`，觸發器也算。`Grabbable` 移動的是器材箱根物件，不用自己的剛體、不丟擲。
- **移動方式**（`SupplyBoxCarry`，同時當單手與雙手 transformer）：單手跟著手移動與水平轉向、保持水平；雙手跟著兩手中點，轉向依兩手連線，兩手高低差讓箱子傾斜，最多 `maxTilt`（初版 15°，2026-12-01 改 45°）。箱底不低於地面。放手後往下找支撐面（地面或其他東西，不含箱子與箱內物品）落下並擺正，全程 kinematic 動畫、不用物理。器材箱根物件的軸心在箱子上方約 1 m（早期桌上擺位留下的），所以轉動一律繞抓握點、擺正繞箱子中心，不繞軸心。箱內物品搬運時固定在箱子上一起動，不會滑；搬運中改用物理會因手部追蹤抖動穿出薄箱壁。
- **箱內物品跟著箱子**（`StorageBox`）：`Awake` 把開場在箱內的物品掛到箱內空間 `StorageVolume`（器材箱的子物件，世界縮放 1；2026-11-30 版直接掛在器材箱根物件，拿出來會變大，見下一節）底下（必須早於 `TutorialManager.Start` 記初始快照）。快照與落地回復點記的是「父物件＋本地位置」，所以重新練習、上一步、掉地回復都放回箱子現在的位置。拿起時改回原本的父物件（Phase3 器材原本就掛在箱子底下，改掛到上一層）、在箱外放著也不跟箱子走；在箱內停穩固定時再掛回箱子。搬運中箱內物品不等停穩直接固定。固定的比對位置改成箱子座標，箱子移動時不會誤判成被別人搬走。
- 收警示牌放置區、繩捲掉落回復點掛到器材箱底下；器材箱加進 `TutorialManager.trackedItems`，重新練習時由初始快照回到預設起點（上一步不會動箱子）。
- 驗證（Play Mode，ISDK pointer 模擬）：開場 18 件掛在箱子上並固定；單手抓南側把手抬高 50 cm、往西南移並轉 30° 時保持水平；加北側第二隻手抬高 40 cm 傾斜停在 15.0°；放手 2 秒內落地擺正（箱底 0、傾斜 0）、18 件都在箱內、相對位移 0.4 mm；搬過後 N95 拿出丟在箱外地上會回到箱子新位置內；回到擺警示牌步驟時警示牌放回箱子新位置；重新練習箱子回到預設起點、18 件在箱內；把手隨時可抓、逐步可拿物品不變；Console 無 error。

## 器材箱雙層、拿出不變大、傾斜 45°（2026-12-01）

使用者回報三點：物品從箱子拿出來會變太大、傾斜 15° 太少、物品壓在下面拿不出來（建議改雙層、先拿的放上層）。

- **拿出來變大**：器材箱根物件縮放 0.07，2026-11-30 起箱內物品掛在它底下。ISDK 預設的 `GrabFreeTransformer`（場景物品都沒指定 transformer，`Grabbable.Start` 自動加）在 `Initialize` 記下當時的 `localScale` 當成固定縮放（`_scaleConstraints` 預設相對 1～1），`StorageBox.Awake` 已把物品掛到箱子底下，記到的是 1/0.07 倍；拿起後改回原父物件（縮放 1），下一次 `UpdateTransform` 就把它設回那個值，放大約 14 倍。改成掛在 `StorageVolume`（箱子的子物件、世界縮放 1，和所有物品原本的父物件相同），換父物件時 `localScale` 不變。`StorageBox.Awake` 檢查原父物件世界縮放不是 1 就報錯，之後新增物品放錯地方會直接看到。
- **傾斜**：`SupplyBoxCarry.maxTilt` 15° → 45°（場景值同步）。單手仍保持水平。
- **雙層**（`SupplyBoxLayout`）：非本步驟的物品拿不起來，壓在要用的東西上面就卡住。舊擺法 N95（第一件要拿的）被隔離衣邊緣蓋住。現在：
  - 北牆兩張警示牌立著；東側最靠線一排由南往北是水瓶 1、漂白錠、繩捲、水瓶 2，都立著，上面不放東西。
  - 下層（箱底）：東側看護墊、抹布、抹布 2（平放）與廢棄物袋，西側新手套。
  - 上層：PPE 後穿的先放（外層手套 → 內層手套 → 鞋套 → 隔離衣 → 護目鏡 → 髮帽），最後 N95，鋪在下層上面。Phase2 結束上層都拿走，下層整個露出來。
  - 沒有實體隔板：隔板會擋住下層，要多一步「拿出托盤」。
  - 檢查 `CheckNothingBuried`：用到的先後由教案步驟自動算（第一次出現在 Handler `GetTrackedObjects` 的步驟，同一步依回報順序，例如 PPE 穿戴順序），每件範圍內由上往下打 5×5 條射線，先打到比它晚用到的物品超過 10% 就報錯、擺位失敗。反向測試：把 N95 移到髮帽底下回報「壓住 100%」。
  - 瓶子只有膠囊碰撞體，底部半球站不住（重排時水瓶倒下撞歪警示牌、繩捲架在牌上）→ 立著放的膠囊物品加 `FlatBase` 薄方塊當平底（`SupplyBoxLayout.FlatBase`），躺著時方塊的角也讓它不會一路滾走。
  - 北牆兩張牌＋水瓶 2 只剩 1～2 cm 間隙：這一排的落點偏移 3 mm、轉向偏移跟著縮小（轉 6° 就寬 2 cm，後放的牌子會疊上前一張再倒下）。
  - 堆疊最高 34 cm（髮帽，箱口 30 cm）。
- **存場景時 UI 版面「歸零」是正常的**：場景確認面板（`SceneConfirmPanels/UI_P6_*`）的 Meta UI 對話框裡，由 Vertical／HorizontalLayoutGroup、ContentSizeFitter 控制的 RectTransform 屬性（錨點、位置、寬度）屬於「被驅動的屬性」，Unity 存檔時不寫算出來的值，寫驅動前的預設值（0）。場景裡原本存著算好的值（推測是安裝工具複製面板後、版面群組還沒接手前就存檔），所以之後每次存檔都出現這批差異。實測：換成歸零版重新開場景，230 個 UI 矩形算出來的版面和原本完全相同；存過一次歸零版後，再存檔（含進出 Play）不再產生差異。看到這類差異直接存檔即可，不要還原。
  - 2026-12-01 第一次處理時誤把這批差異還原，還原範圍把所有 prefab 實例的變更都算進去，兩張警示牌（prefab 實例，位置存在覆寫裡）因此留在舊擺位、和水瓶 2 重疊（開場被推開 7 mm），這個版本已推到 master（a5d60a6）。已改回重排後的位置（開場位移 0.7 mm）
- 驗證（Play Mode，ISDK pointer 模擬）：開場 18 件都在 `StorageVolume` 底下並固定、世界縮放不變；N95、水瓶 1、漂白錠罐、外層手套拿出箱外世界縮放不變（0.14／1／0.07／1），落地回復送回箱內後再拿一次也一樣；transformer 記下的縮放和原父物件下的 localScale 一致；雙手一邊抬高 1.2 m 傾斜停在 45.0°，放手落地擺正、18 件在箱內、相對位移 1.9 mm；單手抬高 1.2 m 放手三次，18 件全程固定；重新練習箱子回預設起點、18 件位移 ≤ 2 mm（警示牌 8 mm：當時警示牌誤留在舊擺位、和水瓶 2 重疊，見上一點；改回後 0.7 mm），Console 無 error。第一次測試時髮帽相對箱子移了 8 cm（當時模擬的手在把手上方 2.4 m，且剛把外層手套拿出又由落地回復放回髮帽底下），之後重測沒有再發生，原因未確定。
