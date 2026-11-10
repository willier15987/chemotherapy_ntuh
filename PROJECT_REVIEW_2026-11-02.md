# 專案、操作與課程流暢度檢查

檢查日期：2026-11-02。主場景：`Assets/Ace/Scene/NewLesson.unity`。

目前已有完整的六階段課程骨架，但仍有兩個明確的操作卡關點，以及影音、倒水判定等教學問題。建議先修正這些項目，再進行完整學員試教。

2026-11-02 使用者確認：10 分鐘採按「下一步」的教學快轉，屬刻意設計，不列為缺失；人物動畫因製作人力限制暫停顯示，保留影片教學。`VideoAnimStep.showAvatar` 預設關閉，同時隱藏人物並停止觸發人物動作，保留 Animator 與動畫設定供日後使用。

調整後 Play Mode 驗證：正式課程序列中的 11 個影片步驟均維持人物隱藏、影片面板啟用及正確片段指派；抽查影片已準備且正在播放。回退、推進及重來後人物仍隱藏，Phase4 等待步驟仍可按下一步進入 index 10。結束時已退出 Play Mode，場景未標為修改，Console 為 0 筆 error。

## 檢查範圍與方式

- 讀取主要流程、Handler、互動元件、UI、場景序列化設定、Animator、影音配置與版控規則。
- 核對六個 Phase 共 **54 個 Step**。每個 Step 都有且只有一個 Handler；場景物件檢查沒有找到 Missing Script。
- 在 Unity Editor 進入 Play Mode，以程式模擬放置物件、切換步驟與觸發事件，檢查鎖定、導覽、計時與重來狀態。這些檢查沒有模擬真實手部追蹤品質。
- 比對專案的原始設計及提供的影音逐字稿，辨識教案前後不一致之處。
- 初次檢查結束時已退出 Play Mode，主場景 `isDirty=false`，Console 查詢為 0 筆 error。後續依使用者決策調整 `VideoAnimStep`，讓人物動畫預設隱藏；未更改等待步驟或影片接線。
- 本機 Play Mode 出現 MetaXRFeature 初始化警告，提示檢查 Quest Link；因此本次不能代表 Quest 3 實機手勢、透視畫面或效能驗收。

## 優先修正項目

### 1. P1：擺好器材後，下一個倒水步驟拿不起水瓶【已重現】

**位置：** Phase3 `Step1_PlaceItems` → `Step3_WetLiquidPad`。

`PlacementZone.Snap()` 會把物件鎖成 `Grabbable.enabled=false`、`Rigidbody.isKinematic=true`。後續 `PourOnTargetHandler.OnStepEnter()` 只設定目標與事件，沒有解鎖水瓶。

Play Mode 模擬完成八個器材放置點後，進入液體看護墊沾濕步驟，兩支水瓶與漂白錠罐都仍是 `grabbable=False / kinematic=True`。學員依正常流程無法拿起水瓶繼續；漂白錠操作也有相同風險。

**建議：** 每個互動步驟明確開啟當下需要使用的器材。倒水步驟應解鎖來源瓶，並檢查它是否有效、啟用且可抓取。

來源：[PlacementZone.cs:142](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scripts/Interactables/PlacementZone.cs:142)、[PourOnTargetHandler.cs:38](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scripts/Handlers/PourOnTargetHandler.cs:38)。

### 2. P1：最後撤除警示牌時，兩個牌子仍然鎖住【已重現】

**位置：** Phase1 設置警告牌 → Phase6 `Step10_RemoveSign`。

Phase1 放好兩個不同的警示牌後，兩者都被鎖住。Phase6 使用另一組 `sign_placeZone` / `sign_placeZone2` 收回警示牌；這組 Zone 的 `currentZoneItme` 尚未設定，場景的 `grabbable` 引用也是空的，`ResetZone()` 無法解鎖先前由另一個 Zone 鎖住的牌子。

Play Mode 模擬設置兩張不同警告牌，再進入撤牌步驟，兩張牌均為 `grabbable=False / locked=True`，而此步驟沒有「下一步」可繞過。

**建議：** 進入收回步驟時，解鎖所有允許收回的警示牌；不要只依賴目的 Zone 的歷史放置紀錄。

來源：[PlacementZone.cs:110](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scripts/Interactables/PlacementZone.cs:110)、[撤除警示牌場景設定](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scene/NewLesson.unity:98385)。

### 3. P1：所有倒水步驟都沒有真正限制倒到指定目標【場景與執行狀態確認】

五個 `PourOnTargetHandler` 指定的目標是 `pad_sim`、`pad2_sim`、`cloth_sim`、`clothe2_sim`、`water`。這些物件及其子物件都沒有 Collider，Collider 實際位於父物件。

Handler 只找自身與子物件的 Collider，結果傳入空目標。Play Mode 確認當前水瓶 `_requiredTarget == null`，而 `PourableBottle` 的空目標分支直接回傳 true。解決水瓶鎖定後，學員可能只要在任意位置傾斜，就能把指定看護墊或抹布變濕，不必對準。

此外，程式的有效目標射線是朝世界座標 **上方 `Vector3.up`**。即使補好 Collider 接線，瓶口位於目標上方的正常倒水姿勢仍不會向下命中。這是被目前空目標配置掩蓋的另一個錯誤。

**建議：** 將「要變材質的 Renderer」和「要命中的 Collider」分開指定；必填目標缺失時應顯示設定錯誤。接著修正射線方向，確認瓶口上方、側邊、過遠及倒錯物品都不會通過。若需表達「充分沾濕」，也應要求短暫持續命中，而非瞬間觸發即完成。

來源：[PourOnTargetHandler.cs:43](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scripts/Handlers/PourOnTargetHandler.cs:43)、[PourableBottle.cs:65](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scripts/Interactables/PourableBottle.cs:65)。

### 4. P1：PPE 穿脫示範的影片與語音接線待校對【人物動畫已暫停】

- Phase5 脫除裝備的五個步驟，沿用 Phase2 穿戴步驟的相同影片、語音及動畫 Trigger；開場與完成語音也沿用 Phase2。
- Phase6 `Step4_RemoveInnerGloves` 指到 Phase2 鞋套使用的 `03.mp4` 與 `step4`。
- 髮帽用的 `00.mp4` 和雙層手套用的 `04.mp4` 檔案 SHA256 完全相同，內容不是兩個獨立示範。
- 原 Avatar Controller 的 Trigger 對應為：`step1→pickup`、`step2→run`、`step3→jump-float`、`step4→walk`、`step5→wave`。依使用者決策，人物現已預設隱藏且不觸發動作，暫不安排人物動畫製作。
- 影片取樣顯示 `00.mp4` 開頭為一般人員走動、`03.mp4` 開頭為病房全景；尚未逐秒審核全部影片，但這些取樣及重複檔案足以要求重新核對教材。

**建議：** 先建立「步驟／文字／語音／影片」對照表，逐項驗證。本階段以影片示範與操作確認為主，人物動畫製作留待日後有人力時再安排。

來源：[Phase5 外層手套](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scene/NewLesson.unity:94266)、[Phase6 內層手套](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scene/NewLesson.unity:100841)、[Chracter.controller](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Anima/Chracter.controller)。

取樣圖片：[00.mp4 第 1 秒](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/ReviewCaptures/video00.jpg)、[03.mp4 第 1 秒](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/ReviewCaptures/video03.jpg)。

### 5. 已確認設計：10 分鐘採教學快轉【不列為缺失】

Phase4 `Step9_WaitDeactivate` 與 Phase6 `Step0_Timer` 都使用 `NextButtonHandler`；沒有步驟使用 `TimerHandler`。場景雖有設定 600 秒的 `CountdownTimer`，其 `timerText` 引用為空。

使用者確認不讓學員空等 10 分鐘，現有按「下一步」繼續的方式符合課程設計。保留 `NextButtonHandler` 與現行課程銜接，不要求真實倒數，也不新增計時門檻。

10 分鐘仍保留於教材敘述，讓學員理解現場處理的等待時間；課程操作以快轉推進。

來源：[Phase4 等待步驟](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scene/NewLesson.unity:9104)、[Phase6 計時步驟](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scene/NewLesson.unity:9414)、[TimerHandler.cs:34](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scripts/Handlers/TimerHandler.cs:34)。

### 6. P1：液體吸附的課程要求與原始教案不同【內容比對】

`mr_tutorial_design.md` 把液體與粉末分開描述：液體直接用吸水看護墊吸附；粉末先沾濕。現行場景在液體段新增 `Step3_WetLiquidPad`，且下一步用 `ItemWetCondition` 強制檢查濕墊，文字也改成來回擦拭。

這已超過單純互動簡化，會改變學員記住的處理方式。應先依原始影片與核定教材確認液體段要求，再同步調整場景、條件、語音與逐字稿。粉末段則保留清楚的「先沾濕」差異提示。

來源：[原始課程設計](C:/Users/User/Desktop/Ace/ChemotherapyDrup/mr_tutorial_design.md)、[液體沾濕步驟](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scene/NewLesson.unity:45670)、[液體擦拭條件](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scene/NewLesson.unity:36447)。

## 操作與課程體驗問題

### 7. P2：「重新開始」不會完整清掉課程顯示物件【已重現】

從 Phase2 髮帽步驟呼叫 `RestartTutorial()` 後，課程回到 Phase1 開場，但影片面板與教練仍然是 active。

初始快照只自動收集 Handler 與 `snapshotObjects` 的追蹤物件，沒有收集 `showObjects` / `hideObjects` / `blinkObjects`；步驟 Exit 也不會自動隱藏所有顯示物件。此外，專案沒有將 `RestartTutorial()` 接到學員可用的 UI。

**建議：** 定義全課程的顯示狀態重置，並提供可找到的重來入口；重來後應回到一致的開場，沒有上個階段的影片、提示或器材狀態殘留。

來源：[TutorialManager.cs:62](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scripts/Core/TutorialManager.cs:62)、[StepController.cs:86](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scripts/Core/StepController.cs:86)。

### 8. P2：「上一步」的可用性與狀態還原不一致【部分已重現】

- `PreviousStep()` 不支援跨 Phase；Phase4 開場卻顯示上一步。Play Mode 按下後仍停在 index 0，沒有回饋。
- `RuntimeObjectState.Restore()` 先還原 `isKinematic` 與 `grabbableEnabled`，接著在 `interactionLocked=false` 時呼叫 `UnlockInteraction()`，覆蓋剛還原的設定。原本固定或不可抓取的物件，回退後可能改變行為。
- 快照不保存 Renderer 材質或顯示狀態；部分材質靠各 Handler 額外處理，須逐類驗證，不能只確認 Transform 有回到原位。

**建議：** 第一版可先明確限制「本階段上一步」，在無法回退時隱藏或停用；每個互動步驟完成後立刻回退重做，檢查外觀、可抓取性與完成條件均一致。

來源：[TutorialPhase.cs:39](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scripts/Core/TutorialPhase.cs:39)、[RuntimeObjectState.cs:39](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scripts/Runtime/RuntimeObjectState.cs:39)。

### 9. P2：擦拭判定沒有檢查手持；由外向內可能需要反覆離開再碰【程式確認】

`WipeBox.OnTriggerEnter()` 只比較 Collider 的 Transform，便呼叫 `Clean()`；目前沒有檢查是否被手持。直接呼叫擦拭入口的 Play Mode 測試，在手持點數為 0 時仍可完成清水擦拭。依事件程式，未拿著的抹布滑入格子也不會因未手持而被拒絕。

清水區雖有 outside-in 限制，但內圈若在外圈完成前已碰到，該次 `OnTriggerEnter` 會被拒絕；一直停留不會重新檢查，學員需移開再碰，容易覺得漏判。這一點仍需實際手部操作確認感受。

液體與粉末區 `requiredRatio=0.9`，完成後 `SpillVisual` 會把剩餘污染一起淡出，但文字要求完全吸附／清除。若保留容錯門檻，應確認視覺與完成回饋不會讓學員誤解覆蓋要求。

來源：[WipeBox.cs:23](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scripts/Interactables/WipeBox.cs:23)、[WipeZone.cs:152](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scripts/Interactables/WipeZone.cs:152)。

### 10. P2：警戒線操作對手部追蹤中斷過於敏感，撤除路徑另有接線風險【程式與場景確認】

設置時，只要 `IsHeld` 變 false，未完成的線段與進度便全部清除。MR 長距離繞行時，一次放手或追蹤中斷就得重做。

場景 posts 陣列實際為 `[P1,P2,P3,P4,P1]`，但提示文字是四個支柱。撤除從最後一項開始，第一個收掉的 P1 會被隱藏，最後又回到同一個已隱藏的 P1。這個組合有最後目標不可見的風險，尚未做完整手部繞行測試。

**建議：** 允許暫停與繼續拉線，明確顯示目前樁位與進度；封閉點和四個實體樁應分開表示，避免重複列入撤除清單。

來源：[CordonSystem.cs:171](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scripts/Interactables/CordonSystem.cs:171)、[posts 場景設定](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scene/NewLesson.unity:46729)。

### 11. P2：課程結束後按鈕仍停留，沒有明確的結訓狀態【已重現】

Phase6 最後通報步驟按下一步後，CurrentIndex 變成 13，Manager 只寫入 Console「教案全部完成」。面板上下一步仍可見，後續按下不會推進。

**建議：** 顯示「課程完成」，列出本次完成的重點，提供回顧與重新練習。若尚未設計評量，就不要把單純按完步驟包裝成能力認證。

來源：[TutorialManager.cs:130](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scripts/Core/TutorialManager.cs:130)。

### 12. P2：確認操作偏多，互動完成回饋與提示偏少【課程結構確認】

54 步中有 **30 步 NextButtonHandler、3 步 UIHandler**，約 61% 是按鈕確認。穿脫 PPE 以人工確認符合目前設計，但教材需要清楚區分「觀看示範」「實際跟做」「我已完成」。

目前五組 Phase 開場／完成頁形成多次連續點擊；器材擺放則一次要求八個 Zone，沒有統一列出剩餘清單。多數實作步驟的 `blinkObjects` 為空，成功音效與字幕 API 也沒有接入主要流程。學員可能不知道要找什麼、放哪裡、還差多少，或為什麼不算完成。

**建議：** 保留關鍵人工確認，合併重複過場；提供器材 `3/8`、擦拭百分比、樁位 `2/4` 等進度。每步只突出當下物品及目標，完成時給短促聲音、視覺回饋與簡短銜接。

### 13. P2：影片、語音與面板需要一致的播放與閱讀規則【程式與素材確認】

- 影片可在剛開始播放時立刻按下一步，沒有看完或「已觀看」狀態；作為自由練習可接受，但不能據此判定已學會。
- 語音步驟使用同一 AudioSource；切換會打斷上一段，字幕沒有和步驟語音自動銜接。
- 影片包含 1280×720 與 2160×1080 兩種比例，UI 固定建立 1920×1080 RenderTexture，應檢查 2:1 素材的呈現比例與畫面內容，避免拉伸或把全景影片當一般示範影片播放。
- 主說明面板與 Phase6 的空間確認面板使用不同入口；同時存在兩份說明時，需要明確告知要按哪一個。

**建議：** 先核對影片內容，再統一字幕、重播、暫停、完成確認與面板朝向。實機驗證文字是否在工作距離可讀、面板是否遮住手部操作。

來源：[VideoPlayerUIController.cs:73](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scripts/UI/VideoPlayerUIController.cs:73)、[VideoAnimStep.cs](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scripts/Lifecycles/VideoAnimStep.cs)。

### 14. P2：影音被 Git 排除，新環境無法直接還原相同課程【已確認】

根目錄 `.gitignore` 的 `*.mp3`、`*.mp4`、`*.wav`、`*.fbx` 套用到整個專案，不只根目錄。`git ls-files` 顯示課程的五個 mp4 只有 `.meta` 被追蹤，影音本體被忽略；目前 54 個課程 mp3 也沒有被追蹤。

另外，大量新架構程式、主場景與模型仍在未提交的工作樹，`.utmp` 建置快取卻已有追蹤檔案。

**建議：** 對正式課程資產建立明確的 Git/LFS 或外部素材還原流程；先確認必要影音都可還原，再做乾淨環境開啟驗證。排除產生的快取，保留目前未提交的工作內容。

來源：[.gitignore:36](C:/Users/User/Desktop/Ace/ChemotherapyDrup/.gitignore:36)。

## 六階段流暢度建議

| 階段 | 現況影響 | 建議銜接方式 |
| --- | --- | --- |
| 1 初始應變 | 缺少開始前的操作熟悉；拉線放手會重做 | 開課先做一次抓取、放置及按鈕練習；警戒線允許續作 |
| 2 PPE 穿戴 | 影音待校對；人物動畫已暫停 | 每步「影片示範 → 跟做 → 確認已完成」，強調雙層手套與袖口關係 |
| 3 物資與吸附 | 八件器材負荷集中；擺好後水瓶鎖住；液體／粉末差異不清 | 器材清單逐項打勾；標示正要使用的器材；進入粉末段時明講差異 |
| 4 清潔與去活性 | 倒水目標判定失效；10 分鐘採教學快轉 | 沾濕與擦拭提供有效回饋，保留按下一步推進 |
| 5 PPE 脫除 | 沿用穿戴影音；人物動畫已暫停 | 核對脫除影片，提示等待期間可依序脫裝備，明確說明離開污染區的時機 |
| 6 清理與通報 | 撤牌卡關；沒有結訓畫面 | 教學快轉後的收尾任務清單 → 通報重點 → 課程完成與回顧 |

原始逐字稿最後另有「有人員受傷時需完成職災通報」的條件提醒，目前最後一步只有主管與異常事件通報文字。建議在結尾用情境提問或條件提醒補上，並與原始影片校對用詞。

## 建議修正與驗收順序

1. **先修能否操作到底：** 器材解鎖、撤牌解鎖、倒水目標與射線方向。
2. **再修教材是否一致：** PPE 影片與語音、液體／粉末要求。人物動畫暫緩，10 分鐘保留教學快轉。
3. **補齊重做及收尾：** 上一步、重來、完成畫面、素材版控。
4. **改善學習節奏：** 統一確認方式、合併重複過場、增加進度與完成回饋。
5. **最後做 Quest 3 整段試教：** 正常跑完六階段；每種互動都測一次上一步；中途重來；故意拿錯、倒偏、放手、掉落及手部追蹤中斷。觀察學員是否需要口頭協助才能找到下一個操作。

本次是程式、場景與指定執行情境的檢查，尚未完成六階段真實手勢通關，也未執行 Android 建置或實機效能測試。

## 處理狀態（2026-11-02 更新）

驗證方式：Play Mode 以 ISDK pointer 事件模擬抓取（Hover/Select/Move），31 項自動檢查全數通過，Console 0 error。仍未做 Quest 3 實機手勢驗證。

| 項目 | 狀態 | 處理內容 |
| --- | --- | --- |
| 1 擺好後拿不起水瓶 | ✅ 已修 | `PourOnTargetHandler` 進入步驟時解鎖來源瓶 |
| 2 撤牌時牌子鎖住 | ✅ 已修 | `PlaceItemsHandler` 進入步驟時解鎖各放置區預期的物品，不依賴放置區歷史紀錄 |
| 3 倒水沒限制目標 | ✅ 已修 | 新增 `targetCollider` 欄位，留空時往子物件再往父物件找，找不到報錯；射線改向下，並檢查路徑上所有命中（實測第一個命中是桌面 `DeskSurface`，只看第一個會漏判）。倒偏 45 cm 不通過、正上方通過 |
| 4 PPE 影音接線 | ⏸ 待補素材 | 使用者將補齊影片：`00.mp4` 與 `04.mp4` 內容相同、Phase5 脫除沿用穿戴影音、Phase6 內層手套指到 `03.mp4` |
| 5 10 分鐘教學快轉 | — | 已確認設計，不修改 |
| 6 液體吸附要求 | ✅ 2026-11-04 已修 | 使用者確認液體用乾墊直接吸附、粉末才沾濕；共用單張看護墊與擦拭／丟棄步驟，物資減為七件；72 項整合檢查通過 |
| 7 重來殘留顯示物件 | ✅ 已修 | 開場快照記錄所有 Step 顯示/隱藏/閃爍物件的初始狀態，重來時還原；閃爍停止時恢復 Renderer 原狀。另修正 `Capture()` 讀未初始化 Grabbable 造成啟動例外的問題 |
| 8 上一步不一致 | ✅ 已修 | 每個 Phase 第一步不顯示上一步；`RuntimeObjectState.Restore()` 依快照還原，不再強制解鎖；手持中擷取快照時不把 ISDK 的暫時 kinematic 記入 |
| 9 擦拭不檢查手持 | ✅ 已修 | `WipeBox` 改 `OnTriggerStay` 並要求擦拭物被手持；由外向內不必移開再碰。面板顯示擦拭進度 % |
| 10 警戒線 | ✅ 已修 | 放手/追蹤中斷保留已繞過的樁；`posts` 去重為 4 根，以 `closeLoopAtStart` 要求回到第一根封閉；完成線段完整封閉（原本 `positionCount = 4` 少畫 P4→P1）；撤除依 P4→P1 收回，最後目標可見；移除每幀 Debug.Log |
| 11 結訓狀態 | ✅ 已修 | 顯示「課程完成」與六點重點回顧（含職災通報提醒），按鈕改為「重新練習」並可重來；不做評量或認證 |
| 12 回饋偏少 | 🟡 部分 | 已加：器材 `已擺放 x/8`、擦拭 %、樁位進度；實際操作完成時播放成功音效（改用獨立音源，不被下一段語音切斷）。未做：合併開場/完成過場、標示當下物品（涉及課程內容調整） |
| 13 影音播放規則 | ⏸ 未處理 | 等新影片後一併處理比例、觀看狀態、字幕與語音銜接 |
| 14 影音版控 | — | 使用者決定影音目前不需版控 |

其他：`TutorialManager.DebugGoToStep` 跨 Phase 時先離開目前步驟；Debug 模式新增 R 鍵重來。

## 2026-11-04 流程核對更新

警戒線封閉後，改為 PPE 尚未穿完不得進入；完成 Phase2 雙層手套確認後才開放入內，進入後直到 Phase5 鞋套脫除確認完成前不得離開。面板明列必須依序穿戴及脫除，保留 N95／內層手套至 Phase6。44 項進出規則與步序檢查通過，54 步主面板含進度版面檢查通過；影片／語音尚未更新。完整現況與完成判定以 `CURRENT_COURSE_FLOW_2026-11-04.md` 為準。

測試快速跨階段跳步時，另重現 Meta SDK `CanvasRenderTexture.OnDisable` 對已銷毀 Camera 的例外，尚待處理；後續單獨進行文字版面測試的新一輪 Play Mode Console 為 0 error。實機完整驗收仍待進行。

同日後續：已依使用者確認改為單張看護墊；液體跳過沾濕、粉末才沾濕，兩種情境共用擦拭與丟棄。Phase3 改為 7 個設定步驟，整體液體走 50 步／粉末 51 步。修正手持物跨進丟棄步驟時提前恢復重力。最新 72 項整合測試與 101 個情境主面板版面通過，Console 0 error，詳見 `SINGLE_PAD_FLOW_REVIEW_2026-11-04.md`。
