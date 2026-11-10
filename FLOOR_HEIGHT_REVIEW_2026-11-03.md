# 地板高度與操作區檢查

日期：2026-11-03。場景：`Assets/Ace/Scene/NewLesson.unity`。

## 結果

已確認原本的掉落地板比追蹤系統的實體地板低約 **12.9 公分**。已修正地板基準，並依使用者選擇加入「放手落穩後自動回復」。擦拭改為貼地外觀搭配向上延伸的判定，警戒樁保留小幅離地，沒有把所有物件壓到同一個高度。

## 原因

- `OVRManager.trackingOriginType = FloorLevel`，TrackingSpace 的 local Y 為 0，但 Camera Rig 的場景 Y 為 0.10。
- Ground 的 Transform Y 為 −0.054，實際碰撞面上緣為 **−0.0289**；應看 Collider 的上表面，不能只看 Transform。
- 因此物件停在地板時，相對實體地板約低 0.1289 公尺。
- 原有 `fallDetecte` 的回復區上緣約 −0.564，只有穿過地板後才會碰到。物件正常停在 Ground 上時，不會啟動回復。
- 擦拭區／溢灑曾同時加上 Ace 根物件約 0.186 公尺與自身 0.25 公尺的位移，造成外觀約在世界 Y＝0.437；相對原本實體地板約高 33.7 公分。

## 調整後的高度

目前地板碰撞面與 FloorLevel 原點均為世界 Y＝0，以下高度亦可視為離實體地板的高度。

| 項目 | 原本 | 調整後 |
| --- | --- | --- |
| 地板碰撞面 | 比實體地板低約 12.9 cm | 與 FloorLevel 原點對齊 |
| 液體／粉末外觀底部 | 約高於實體地板 33.7 cm | 離地約 1.3 cm，粉堆保留自身厚度 |
| 清水／漂白水擦拭格子外觀 | 區域高度不一致，原點 Y＝0.436／0.186 | 統一區域原點離地 1.2 cm；格子外觀底部約 0.2 cm |
| 擦拭判定 | 約 2 cm 薄 Trigger，與外觀共用位置 | 自格子表面向上延伸 16 cm，實際範圍約 1.2～17.2 cm |
| 四個警戒樁目標中心 | 高於原本實體地板約 21.1 cm | 離地 8 cm；沿用 25 cm 靠近判定半徑 |
| 警示牌放置提示 | Y＝0.284，吸附後牌子無法在原搜尋距離內貼地 | 提示離地 1.2 cm，新增獨立吸附錨點，使牌子底部落在地板上 |
| 水槽／兩個垃圾桶底部 | 部分低於世界 Y＝0 | 外觀底部離地 0.2 cm；袋子放置點隨所屬垃圾桶同步調整 |
| 射線擺位板 | Y＝0.005 | 保留離地 0.5 cm，拖曳時不改變地板高度 |
| 桌面物資與器材定位點 | 約世界 Y＝1.0 附近 | 保留原桌面配置，未跟著地面操作區一起降低 |

未啟用的舊地板、警示牌替代物件不作為物理地板使用。未接入流程的 `bleach_clean_wipeZone` 也同步統一高度，但沒有改動現行清潔步驟接線。

## 掉落回復

Ground 新增 `FloorObjectRecovery`：

- 物件必須與地板接觸、可抓取、未被手持、未被鎖定，且已有合法回復位置。
- 移動速度降至 0.08 m/s 以下，連續約 **0.75 秒**後，回到桌上或最近合法放置點。
- 睡眠剛體也能完成計時，不依賴持續收到 CollisionStay。
- 回復後清除掉落速度，維持物件可抓取，避免把舊吸附點的鎖定狀態一起還原。
- 手持中不覆寫合法回復點，避免自動切換步驟時把手上的空中位置記成回復位置。
- 正確放置並鎖定的警示牌、手持擦拭的抹布，以及已丟棄並隱藏的物件不會被自動拉回。
- 動態生成的撤除收線器也有桌上回復點。
- 原有地板下方 `FallRecoveryZone` 保留，作為穿透或離開地板範圍時的備援。

## 地板校正

`SceneAdjustMenu.floorCollider` 指向 Ground。啟動時會把 FloorLevel 的原點對齊該 Collider 上表面；不再套用舊版儲存的 Y 偏移。水平平移與旋轉仍正常保存與載入。

這樣可避免之前按鈕版的上下調整紀錄，或之後重新擺位／重設場景，再把碰撞地板移到實體地板下。

## 驗證

- 15 項高度與碰撞範圍檢查通過；確認 TrackingSpace local Y＝0、FloorLevel 與碰撞面對齊。
- 設定舊版 Y 偏移 −25 cm 後重新進入 Play Mode，地板仍保持對齊。
- 用實際 Unity 物理讓看護墊、水瓶落地，確認會返回桌面。
- 模擬 ISDK 手持事件：抹布離地 30 cm 時沒有擦拭進度，離地 10 cm 時能擦到格子；拿著時不被回復，放手落地後回到桌面。
- 兩張警示牌吸附後底部貼地，維持鎖定，不被掉落回復機制移走。
- 撤除收線器落地後能回到桌面。
- 水瓶先吸附鎖定、再解鎖使用並掉落，回復後仍可重新 Select 抓取。
- 射線拖曳與重設場景後，FloorLevel 地板高度保持不變。
- 檢查結束已退出 Play Mode，場景 `isDirty=false`，Console 為 0 筆 error；測試用 PlayerPrefs 已還原。

上述為場景量測、物理模擬及手部事件模擬。8 cm 樁位及 16 cm 擦拭判定是本次調整的起始值，尚需在 Quest 3 上確認不同身高學員蹲下、伸手與雙手追蹤時的實際手感。

主要設定：[SceneAdjustMenu.cs](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scripts/UI/SceneAdjustMenu.cs:22)、[WipeZone.cs](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scripts/Interactables/WipeZone.cs:28)、[FloorObjectRecovery.cs](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Scripts/Runtime/FloorObjectRecovery.cs:9)。
