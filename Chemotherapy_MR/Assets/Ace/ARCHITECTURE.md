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

**「要用就解鎖」原則**：物件完成操作會被鎖定（放好、穿好、丟棄）。下一個需要使用該物件的 Handler 必須在 `OnStepEnter` 自行 `RuntimeObjectState.UnlockInteraction()`，不依賴前一步或放置區的歷史紀錄（`WipeZoneHandler`、`DisposeItemHandler`、`PourOnTargetHandler`、`PlaceItemsHandler` 皆已如此）。

### StepController.Enter(mode)

1. 重新訂閱 `Handler.OnComplete`
2. 若已有快照（之前進過這一步）→ 用 `RuntimeObjectState.Restore` 還原追蹤物件的通用狀態
3. `Handler.ResetState(mode)` → 還原材質、WipeZone 格子、警戒線等 Handler 專屬狀態
4. 顯示 `showObjects`、更新說明面板、播 `stepAudio`、閃爍 `blinkObjects`
5. 第一次進入 → 捕捉 `Handler.GetTrackedObjects()` + `snapshotObjects` 的快照，並 `MarkLegalPose`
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
| `WearSequenceHandler` | `items[]` 依陣列順序全部戴上 | 所有穿戴物 | 全部解鎖可拿，只有輪到的一件 `CanWear`；還沒輪到的物品在穿戴位置（`WearableItem.IsAtWearPose`）停留 `warnDelay` 0.4 秒 → `orderWarning`（`TimedWarningPopup`）跳出「穿戴順序不正確」＋提示音，間隔至少 `warnCooldown` 2 秒；戴對一件收起提示、播成功音效；進度只顯示「已穿戴 n / 5」。除 Debug 跳步外進入時一律 `ResetWear()`（上一步回開場不會經過別的重置） |
| `PlaceItemsHandler` | 所有 `PlacementZone` 放好 | 各 zone 的 ExpectedItem | 每個 zone `ResetZone()`；進入時解鎖未放好的預期物品；逐幀驅動 `zone.Tick()`；顯示擺放進度 |
| `WipeZoneHandler` | `WipeZone.onWipeComplete`（擦拭物須被手持） | requiredWiper | `ResetZone()`、關閉擦拭、解鎖擦拭物；顯示擦拭 % |
| `PourOnTargetHandler` | 瓶口向下的射線路徑上命中目標 Collider | 瓶子、目標、目標本體（Collider 所屬剛體，如 cloth_sim → cloth） | Previous/Restart 時目標材質回 dryMaterial；進入時解鎖瓶子與目標本體（學員會拿起抹布/看護墊接水）。`targetCollider` 留空時往 target 子物件、再往父物件找，找不到報錯 |
| `ShakeItemHandler` | 手持物件來回搖晃達 `requiredShakes` 下（速度方向反轉計次，移動或手腕轉動皆可） | item | 進入時解鎖、停用該物件的 `PourableBottle`（蓋著瓶蓋搖不噴水），離開時恢復；顯示搖晃進度；停手超過 `resetAfter` 秒歸零；選填 `liquidRenderer`／`unmixedMaterial`／`mixedMaterial`：液體是未搖勻材質時，依進度把顏色漸變到搖勻色，完成換成 `mixedMaterial`，沒搖完離開或上一步回來恢復未搖勻 |
| `DisposeItemHandler` | 放開手時距離廢棄袋夠近 → 物件 SetActive(false) | item | `lockOnReset` 勾選時先鎖定 |
| `TimerHandler` | `CountdownTimer.OnTimerComplete` | — | `ResetTimer()` |
| `CordonHandler` | 拉線完成 / 撤除完成（`isTeardown`） | 設立用繩捲 | `Init()` 或 `ResetTeardown()`；顯示樁位進度 |

警戒線（`CordonSystem`）：`posts` 每根樁只放一次；`closeLoopAtStart` 勾選時繞完後須回到第一根才封閉。放手或手部追蹤中斷會保留已繞過的樁。撤除時收線器出現在第一根樁，依反序收回，第一根最後收。
| `UIHandler` | 彈出 `UIStepController` 面板按確認 | — | 隱藏面板 |

輔助元件：
- `ItemWetCondition`（Condition）：`targetRenderer.sharedMaterial == wetMaterial` 才算完成，用於「必須先沾濕才能擦」
- `VideoAnimStep`（Lifecycle）：進入時播影片，離開時停止影片；`showAvatar` 預設 false，人物暫時隱藏且不觸發動作，保留 Animator 引用供日後啟用（2026-11-02）
  - `continueAcrossSteps`（2026-11-10）：相鄰步驟共用一支完整影片時勾選。前一步已在播同一支（播放中，或時間 > 0：暫停、播到結尾）就接著播，學員拖曳／暫停的位置保留；離開時先不停，`LateUpdate` 檢查同一幀有沒有步驟接手這台播放器（換步驟時 Exit 與下一步 Enter 同步完成），沒有才 `Stop()`。所以上一步回到無影片的步驟、跨 Phase、重來都會停。依賴步驟物件保持啟用（LateUpdate 才會跑）

材質比對一律使用 `Renderer.sharedMaterial`，用 `.material` 會產生材質 instance，導致比對失敗。

## 物件狀態與保護機制

- `RuntimeObjectState`（static API）＋ `RuntimeObjectStateHolder`（自動掛在物件上）負責：
  - `Capture` / `Restore`：active、parent、local transform、Rigidbody、Grabbable、鎖定狀態
  - `LockInteraction` / `UnlockInteraction`：完成操作後鎖定（kinematic + 停用 Grabbable）
  - `MarkLegalPose` / `RecoverToLegalPose`：記錄與回復合法位置
- `MarkLegalPose` 的時機：教案開始、Step 第一次快照、`PlacementZone` 吸附完成；手持中不覆寫回復點，以免記成空中的手持位置
- `PlacementZone` 吸附後會從物件底部往下找最近的表面（`settleDistance`，預設 15 cm），貼合後才鎖定。吸附點普遍比桌面高 4~5 cm，鎖定為 kinematic 後原本會浮在空中，看起來像「沒有重力」
- `FallRecoveryZone`：掛在地板下方的 Trigger（場景中的 `fallDetecte`，y ≈ -0.8），物件掉進去就回到最後合法位置。只對有合法位置記錄的物件（也就是被追蹤的物件）有效。
- `FloorObjectRecovery`：Ground 上的落地回復；可抓教具接觸地板、未被手持／鎖定且速度 ≤ 0.08 m/s，停穩 0.75 秒後回到合法位置。回復後仍可抓取，清除掉落速度；睡眠剛體也可回復。動態收線器亦有桌上回復點（2026-11-03 使用者選擇）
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
- 共用沾濕／擦拭／丟棄三步的舊語音暫停等待重錄，避免與乾墊流程或情境編號矛盾
- `TutorialManager.liquidOnlyObjects` / `powderOnlyObjects`（目前為各自的 `*_wipeZone` 與 `*_spill_tip`）：選定後另一種隱藏、選中的回到開場狀態；Step 的 `showObjects` / `blinkObjects` 不會打開另一種的物件（`Step2_IdentifySpill` 同時列了兩個提示，靠這條規則過濾）
- 新增只屬於某一種溢灑的步驟或物件時：步驟掛 `ScenarioStep`，物件加進對應陣列

使用紀錄（`CourseRecordLog`）：

- `Application.persistentDataPath/CourseRecords.csv`，Quest 上是 `/sdcard/Android/data/<套件名稱>/files/CourseRecords.csv`（adb pull 或接電腦取出）
- 欄位：學號、溢灑類型、事件（開始 / 完成 / 中斷（重新開始）/ 中斷（關閉程式））、事件時間、開始時間、用時（秒）；同一次練習以「學號 + 開始時間」對應
- UTF-8 BOM，Excel 直接開啟中文不亂碼；寫檔失敗只記 Warning，不影響教學
- 「關閉程式」靠 `OnApplicationQuit`，Quest 上直接被系統結束時可能收不到，那一次只會有「開始」列

## 警戒範圍監控

`CordonBoundaryMonitor`（與 `CordonSystem` 同層）＋ `[BuildingBlock] Camera Rig/CordonWarningPanel`：

- 規則（2026-11-04）：警戒線封閉後（`CordonSystem.IsEnclosing`），`entryStep`（Phase2 `Step1_DonPPE`，2026-11-10 前為 `Step5_Gloves`）尚未完成時須在線外；完成後才可進入。首次深入超過 margin 後記錄已進入，直到 `releaseStep`（Phase5 `Step1_DoffPPE`，2026-11-10 前為 `Step5_ShoeCovers`）完成確認前須在線內；之後可離開
- 「完成前」用 `TutorialManager.HasPassed(step)` 判斷：目前所在 Phase / Step 已在該步驟之後或已結訓。直接輪詢，不依賴步驟事件，上一步回到脫鞋套會重新限制，重來、跳步都自動正確
- 判定：頭部（CenterEyeAnchor）水平位置對 P1~P4 圍成的多邊形；違反當前進出規則、深入禁入側超過 `margin`（0.3 m）連續 `exitDelay`（0.5 s）才警告。穿完但還沒進入時不警告；重來／退回未穿完時清除首次進入紀錄，脫鞋套頁回退則恢復留在線內限制
- 警告：紅色面板跟著視線（0.6 m，含距離提示）＋ 每 `repeatInterval`（2 s）嗶聲；早入時退回線外、早出時回線內立即停止。`entryWarningMessage` 與 `warningMessage` 分別顯示未穿完／未脫鞋套提示，切換規則時重設計時與文字
- 當前共 51 個設定步驟，液體走 50 步、粉末 51 步；面板、操作判定、情境分支與影音接線見根目錄 `CURRENT_COURSE_FLOW_2026-11-04.md`。44 項規則／步序檢查通過，最新單墊流程另有 72 項整合檢查與 101 個情境版面檢查通過

場景配置配合此規則（2026-11-02）：

- 警戒線 P1 (-0.45, 0.10) → P2 (1.45, 0.10) → P3 (1.45, 2.45) → P4 (-0.45, 2.45)，約 1.9×2.35 m；西邊沿著桌子前緣，桌子本身在線外
- 線內伸手可及：桌上放置區最遠在線外 0.65 m、器材箱 0.3 m；兩種溢灑、兩個 Phase4 擦拭區、廢棄桶（`DeskTrashBin` 與 `WasteBag_placeZone` 一起移到西北角）都在線內（2026-11-09 起放置區在 z 2.77、袋子跟著放置區，前緣約在警戒線外 14 cm，線內伸手可丟）
- 南北兩個警示牌放置點都在線外；說明面板 `TutorialMainMenu` 在西南角外側、面向警戒區內（距離起點與線內西南角約 0.5 m，可直接按）
- 撤除警戒線後才用到的水槽、大垃圾桶（Phase6）維持在東側線外
- 調整樁位時，記得確認桌上放置區仍在伸手範圍、警示牌仍在線外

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
| `Phase2_PPEDonning` | 3 | 開場 → `Step1_DonPPE` 依序穿戴髮帽 → 護目鏡 → 隔離衣 → 鞋套 → 手套（一步，`WearSequenceHandler`；一支完整示範影片，人物動畫暫時隱藏）→ `Step2_Complete` |
| `Phase3_MaterialPrep` | 7 | 放置七件器材 → 辨識 → 粉末才沾濕 → 共用一張看護墊吸附／清除 → 共用丟棄；液體只走 6 步 |
| `Phase4_Decontamination` | 14 | 濕布 → 丟清水瓶 → 清水擦 → 丟布 → 加漂白錠 → 丟漂白錠罐 → 搖勻 → 沾漂白水 → 丟漂白水瓶 → 擦 → 丟布 → 等待去活性 |
| `Phase5_PPEDoffing` | 3 | 開場 → `Step1_DoffPPE` 依序脫除外層手套 → 護目鏡 → 髮帽 → 隔離衣 → 鞋套（一步，脫除整段影片＋下一步確認）→ `Step2_Complete` |
| `Phase6_FinalCleanup` | 13 | 去活性完成 → 撤除警戒線 → 丟警告帶 → 束內袋 → 脫內手套 → 換新手套 → 束外袋 → 丟袋 → 脫裝備 → 洗手 → 撤警示牌 → 聯絡清潔 → 通報 |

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

- 場景確認 UI：`ContentRoot/UI_NextBtn` 的位置由四個 `UIHandler.uiPosition` 決定（Phase6 Step3／6／8／9）。`faceUser=true` 時 LateUpdate 以 `viewer=CenterEyeAnchor` 位置轉向，關閉則套用定位物件旋轉。主教學文字面板為 `ContentRoot/TutorialMainMenu/ControlMenu`，由 `InstructionPanel` 控制。
- 場景 UI 都由 Meta UI Set 改出來。2026-11-10 已刪除停用的範例展示（`Patterns1~3`、`UI_Button`、`UI_Controls`、`UI_Slider`、`UI_InputField & Tooltip`、`UI_Dialog`、`ThemeMenu`、`MainMenu`），以及 `UI_NextBtn`／`CourseCompletionUI` 中沒用到的對話框版型、各對話框隱藏的 `Image_VideoPlayer`；場景只剩影片面板一個 VideoPlayer。需要其他版型時，從 `Packages/com.meta.xr.sdk.interaction/Runtime/Sample/Objects/UISet/Prefabs/` 拉 prefab（展示場景 `UISet.unity`、`UISetPatterns.unity` 在同層 `Scenes/`）。
- 整袋丟桶：`Step7_DisposeBag.disposalArea` 指向 `Ace/Phase6/trashCan/BagDisposalVolume`（Box Trigger，對齊四面桶壁內側）。放手後以物件所屬有效非 Trigger Collider 的合併 Bounds 中心進入區域判定，支援傾斜及偏側，不再用袋底 pivot 距單點 20 cm。未指定 disposalArea 的墊／抹布／警戒帶維持原袋口判定。

- 2026-11-04 實測修正：`CourseCompletionPanel` 使用獨立 Meta Poke／Ray UI，顯示七頁回顧，距視線約 55 cm 並平滑跟隨；最後一頁重開開課面板。既有場景 UI 方向由使用者手動調整。
- Phase6 內／外袋束口都用 `UIHandler` 場景確認，透過 `trackedObjects` 納入袋子快照；`StepModelState.lockInteraction` 在束口時鎖住袋子，到搬運步驟才解鎖。`UIStepController.Hide` 清除確認回呼，避免隱藏 UI 留下操作。
- `StepObjectState` 記錄袋子模型狀態與各互動入口啟用值；`RuntimeObjectState` 鎖定時先取消手持並停用所屬 `IInteractable`／`Grabbable`，再設為 kinematic。解鎖一起恢復，避免 HandGrab 仍能選取無物理的固定物。`WearableItem` 與 `PlacementZone` 使用同一套 API。
- Restart 完整還原袋子位置、父物件、開口外觀並重設合法回復點；落地回復只還原姿態，保留目前已封口的模型狀態。
- `SupplyBoxLayout` 將 Container 外觀設為寬 56 × 深 44 × 高 24 cm，七件原尺寸物資單層分區放置，箱體固定並用底板＋四壁碰撞，物資保留重力與連續碰撞。模型安裝工具會再次套用此配置。驗證見根目錄 `USER_FEEDBACK_FIXES_2026-11-04.md`。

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
- 影片面板 `ContentRoot/Phase2_UI/ContentUIExample-VideoPlayer/CanvasRoot` 掛 `CanvasRenderTextureGuard`（2026-11-10）：Meta ISDK `CanvasRenderTexture` 在 OnDisable 用 `Destroy` 排程刪渲染攝影機，面板同一幀隱藏又顯示（開場步驟離開時 hideObjects、下一步 showObjects；例如 Phase5 在步驟 1 按上一步再按下一步，或 Debug 跨 Phase 跳步）時 OnEnable 沿用即將被刪的攝影機，幀尾刪掉後面板畫面停止更新，下次隱藏丟 `MissingReferenceException`。Guard 每幀檢查，攝影機已被刪就用反射清掉 `_camera`、呼叫 `UpdateCamera()` 重建，並把現有貼圖接回新攝影機（SDK 只在貼圖重建時設 targetTexture）。反射欄位找不到時停用並警告，升級 SDK 後要確認原 bug 是否已修。Play Mode：上一步／下一步與跨 Phase 跳步後攝影機皆存活、只有一台、貼圖正確，Console 無 error
- 尚未在實機上完整跑過 6 個 Phase

## PPE 穿戴、說明面板移動、邊界（2026-11-05）

- （2026-11-10 起五項合併為一步，見下方「PPE 穿戴合併為一步」）Phase2 五項穿戴改為實際拿取：`Ace/Phase2/PPEItems` 五件物品放桌子左側器材箱旁（學員從桌子南側、警戒線外拿取），各步驟 `WearItemHandler` 取代 `NextButtonHandler`，`VideoAnimStep` 照常播放示範。脫除（Phase5）仍是影片＋下一步。
  - 判定錨點：髮帽 `CenterEyeAnchor/HeadTopPosition`、護目鏡 `EyesPosition`、隔離衣 `Camera Rig/ChestPosition`、鞋套 `FeetPosition`（`BodyAnchor` 跟頭部水平位置與朝向，不隨低頭擺動；腳邊以地板 y＝0 為準）、手套 `LeftHandAnchor`＋`RightHandAnchor`。
  - `WearableItem` 新選項：`extraAnchors`、`requireAllAnchors`（手套：一手拿著、另一手靠近才算）、`requireHeld`（放桌上不會被路過的頭或手觸發）、`hideWhenWorn`（戴上後隱藏，護目鏡貼在眼前會擋視線）。
  - 髮帽、手套用 `Optimized/HairCap.glb`、`Gloves.glb`；護目鏡、隔離衣、鞋套暫為方塊替代，放入 `Optimized/Goggles.glb`／`Gown.glb`／`ShoeCovers.glb` 後執行 `Tools/Ace/Install PPE Donning Items` 即替換（同時重建物品與步驟接線，可重複執行）。
  - 尺寸（2026-11-06 使用者反映太小）：`PpeDonningInstaller` 的 `Spec.Size` 是模型水平最長邊。髮帽 22 cm（立放，約 20 cm 高）、手套一雙並排 28 cm（單隻約 25 cm 長），其餘 14 cm。判定點是物品底部中心，物品變大後離手／頭頂較遠，髮帽距離 0.18→0.20 m、手套 0.18→0.22 m。桌面重新排成三排：前排手套、中排護目鏡＋鞋套、後排隔離衣＋髮帽（最遠 z 0.81，比原本遠約 17 cm）。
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

## 水瓶／漂白錠材質與搖晃偵測（2026-11-06）

- 實機破圖原因與修正（`Tools/Ace/Fix Bottle And Cloth Materials`，`RuntimeModelInstaller.InstallBottleMaterials`，完整安裝也會執行）：
  - 兩個水瓶的瓶身、瓶蓋、液體 Renderer 都只有一個 submesh，卻掛三個材質（舊 fiji／waterbottle 模型留下的），同一面畫三次：透明瓶身疊成半白並和標籤打架，瓶蓋三色互蓋；液體只有第一層會被 `PourOnTargetHandler` 換掉，加漂白錠後看不出顏色變化。現在各一個材質：`Mat/RuntimeModels/BottleGlass`（URP Lit 透明）、`BottleCap`、液體 `liquid_shader`。
  - 標籤半徑和瓶身只差 0.2 mm → `Label` 的 x/z 縮放 1.02，往外推約 0.8 mm。
  - `shader/liquid.shadergraph` 由透明改為不透明＋Alpha Clip（alpha 原本就只有 0／1）：寫入深度後不會和瓶身玻璃、器材箱壁隨視角互換前後。不要再改回透明，或用佇列排序取代——液體排在其他透明物之前畫時，後面的箱壁會蓋過液體。
  - 漂白錠罐 PillFlask 原檔材質為透明且不寫深度，瓶蓋內側透出來像缺口 → 改不透明 `BleachFlask`。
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
- 上一步：穿戴中按上一步回開場，`Step0_Intro.snapshotObjects` 含五件 PPE，已戴的回到桌上；再進穿戴步驟全部重新開始。從完成頁按上一步也是五件全部重來（不做單件撤回）。
- 順序錯誤提示：`[BuildingBlock] Camera Rig/WearOrderWarningPanel`（複製警戒區警告面板版型，橘色），`TimedWarningPopup` 顯示 2.5 秒、在視線前 0.55 m 略低 0.12 m 處跟隨，避免和警戒區紅色面板重疊。提示音由 `WarningTone` 程式產生低音雙響（330→247 Hz），和警戒區高音嗶聲（988→740 Hz）區分；欄位 `clip` 可換音檔。
- 誤報防護：只看手上拿著的物品，且要停在穿戴位置 0.4 秒；拿起或路過手套等短暫經過不提示（Play Mode：手套經過雙手 0.1 秒無提示，停 0.5 秒才提示）。
- 穿戴步驟面板內文兩行＋進度列已是上限（自動字級 9.3），多一行會溢出。
- 由 `Tools/Ace/Install PPE Donning Items`（`PpeDonningInstaller.InstallSteps`／`InstallOrderWarning`）建立，可重複執行；之後放入護目鏡／隔離衣／鞋套模型重跑也會維持合併後的步驟。
- Play Mode（ISDK pointer 模擬，正常啟動後 Debug 進 Phase2）：先拿護目鏡到眼前 → 跳出提示＋提示音、戴不上；依序戴髮帽／護目鏡／隔離衣／鞋套／手套逐件前進（進度 1～4 / 5），戴對一件即收起提示；戴完進完成頁、可進警戒區；穿戴中上一步回開場五件回到桌上、再進入 0 / 5；完成頁上一步五件重來；重來後全部歸位。過程只出現既有的 Meta SDK `CanvasRenderTexture.OnDisable` 例外（隱藏影片面板時；同日以 `CanvasRenderTextureGuard` 修補，見「影片」段）。
