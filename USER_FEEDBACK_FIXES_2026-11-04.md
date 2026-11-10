# 實測回饋修正（2026-11-04）

場景：`Chemotherapy_MR/Assets/Ace/Scene/NewLesson.unity`。五項修正已套用並儲存。

## 1. 結訓回顧跟隨眼前

- 最後通報完成後隱藏固定主面板，開啟獨立 `CourseCompletionPanel`。
- 使用既有 Meta UI 樣板，支援手指及射線操作；顯示中心在眼前約 55 公分、下方 8 公分，平滑跟隨頭部移動與轉向。
- 七頁回顧（開場＋六項重點），按「下一頁」翻閱，最後一頁按「重新練習」重開學號／情境選擇。關閉時清除確認回呼。
- 使用綠色完成圖示，確認所有頁面標題、內文及按鈕沒有文字溢出。

## 2. 垃圾袋狀態改用場景 UI 確認

- Phase6 Step3 內袋束口及 Step6 外袋束口，皆使用 `UIHandler`／共用 `UI_NextBtn`。Step6 改由新增 `step6_UI_position` 定位。
- 兩步的主面板文字都指引操作袋旁的場景確認面板；按主面板「下一步」不能跳過。
- 內袋確認後進入 Step4，顯示內袋封口；外袋確認後進入 Step7，顯示整袋封好並開放搬運。束口確認期間固定袋子，避免被誤拿。
- 既有 UI 朝向保留給使用者手動調整。最終場景與修改前備份比對 923 個既有 Transform／RectTransform 的序列化旋轉，唯一變更為物資箱 `RuntimeVisual` 的開蓋方向；其中 408 個直接序列化的 RectTransform 旋轉皆一致。先前編輯器檢查亦確認 4,092 個既有 UI／定位物件旋轉未變。

## 3. 重新開始還原垃圾袋

- 快照新增模型狀態與各抓取入口啟用值；重來時先取消手持，再還原位置、旋轉、父物件、開口外觀及啟用狀態。
- 同時刷新合法回復點，避免之後落地回復到前一輪的搬運位置。
- 地面展開袋與箱內未展開袋均已驗證；拿在手上、已移動、已丟棄後重來都可回復。
- 封袋落地回復仍保持目前封口外觀，避免只因回到舊放置點而重新開袋。

## 4. 固定物不可誤抓，其餘可拿物維持物理

- 原本只停用 `Grabbable`，部分 `HandGrabInteractable` 仍開啟，導致固定物可被選取但剛體仍是 kinematic。
- `RuntimeObjectState.LockInteraction` 現在一併停用物件所屬的 `IInteractable`／`Grabbable`，取消持物後再固定剛體；需要操作時一併解鎖。
- `WearableItem`、`PlacementZone` 與袋子束口採用相同規則。箱內七件可拿物保持重力；放置完成先鎖定，進入實際使用步驟才解鎖。
- 手持物跨入丟棄步驟時保留 SDK 手持鎖，放手後恢復物理；落地停穩回到合法位置的既有規則保留。

## 5. 加大物資箱

- 箱體約寬 56 × 深 44 × 高 24 公分；七件內容物保持原尺寸，改為單層分區排列。
- 箱體固定，底板與四面牆提供碰撞；教具保留重力及連續碰撞。蓋子朝桌前開，保留取物空間。
- 新增 `SupplyBoxLayout` 編輯器工具；重新執行模型安裝也會套用此配置，避免回到舊的小箱子。

## 驗證結果

- 本次 Play Mode 整合檢查 **83／83 通過**：正常開場、七件物資容納及物理、N95 穿戴鎖定、七件放置鎖定、當前物解鎖、非當前物放手落下與回復、兩次場景 UI 確認、袋子搬運／丟棄／上一步／重來、封袋落地回復、回顧跟隨與七頁實際 Toggle 回呼等。
- 單墊液體／粉末流程回歸 **72／72 通過**：乾墊吸附液體、粉末先沾濕、手持擦拭、實際 SDK 放手丟棄、上一步及重來、其他抹布流程、51 個設定步驟皆有單一 Handler。
- 新回顧 UI 已渲染確認第 1、4、7 頁；箱子排列亦已渲染檢查。
- Console 無執行／編譯錯誤，場景 Missing Script 為 0，已退出 Play Mode 並移除測試物件。Editor 中未連接 Quest Link 的既有警告與影片色彩提示不影響本次模擬。
- 尚需 Quest 實機確認頭部跟隨、手部／射線點擊及取物手感；編輯器模擬不等同實機驗收。

驗證檔位於 `Chemotherapy_MR/ReviewCaptures/UserFeedback/`：`validation_2026-11-04.txt`、`validation_runner.cs.txt`（正常開場 Play Mode 由 Unity execute_code 執行）、`scene_rotation_final.json`、`completion_page_1.png`／`completion_page_4.png`／`completion_page_7.png`、`supply_box_after.png`。單墊回歸結果位於 `ReviewCaptures/SinglePad/validation_2026-11-04.txt`。

目前完整課程文件同步更新於根目錄 `CURRENT_COURSE_FLOW_2026-11-04.md`。

## 後續實測：場景 UI 朝向與整袋丟桶

- 確認面板為 `ContentRoot/UI_NextBtn`，四個 `UIHandler` 位於 Phase6 Step3／6／8／9。原程式只套用定位物件位置，未套旋轉；現新增 `faceUser`／`viewer`，預設朝向 `CenterEyeAnchor`，保留定位點不移動。關閉 faceUser 後採定位物件旋轉。主教學文字面板為 `ContentRoot/TutorialMainMenu/ControlMenu` 的 `InstructionPanel`，其既有擺位保留。
- 整袋丟桶為 Phase6 `Step7_DisposeBag`。原根座標位於袋底，僅距 `bagPosition` 單點 20 cm 才接受，已重現袋身中心在桶內而根座標距離超過 20 cm 的漏判。
- 新增 `Ace/Phase6/trashCan/BagDisposalVolume`（Box Trigger），範圍依四面桶壁內側建立；放手後，物件所屬有效非 Trigger 碰撞範圍的合併中心進入區域即完成，支援傾斜、偏側與桶底。仍拿著、桶外、高於區域均不接受。未指定 disposalArea 的其他丟棄步驟維持原袋口模式。
- **33 項新整合檢查＋79 項單墊／tip 回歸全部通過**。結果為 `ReviewCaptures/UserFeedback/ui_disposal_validation_2026-11-04.txt` 與 `tip_validation_2026-11-04.txt`；新檢查程式保存為 `ui_disposal_validation_runner.cs.txt`。未在 Quest 實機複驗。
