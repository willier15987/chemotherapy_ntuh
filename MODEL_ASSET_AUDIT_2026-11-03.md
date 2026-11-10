# 暫代模型盤點

> 後續更新：同日已完成新素材檢查、減面與場景套用，詳見 [模型套用結果](MODEL_IMPORT_REVIEW_2026-11-03.md)。以下保留套用前的盤點紀錄；漂白錠罐、廢棄袋、處理箱、警示牌及抹布的現況以新報告為準。

日期：2026-11-03。以主場景 `Assets/Ace/Scene/NewLesson.unity` 的實際 Mesh、Renderer 啟用狀態、模型資產來源及動態生成 Prefab 為準；包含課程開始時尚未顯示的物件。本次只盤點，未更換模型或修改場景。

## 仍使用暫代造型的教具

| 優先度 | 物件／場景名稱 | 目前實際使用 | 待補內容 |
| --- | --- | --- | --- |
| 高 | 吸水看護墊 `pad`、`pad2` | 與抹布共用 `Models/sim.fbx`，搭配 `Towel_diff.png`；預覽是藍紫色毛巾 | 應與毛巾區分，換成可辨識的吸水看護墊外觀，例如吸水面、背面及邊緣；保留乾／濕材質切換 |
| 高 | 漂白錠罐 `bleach`、瓶蓋 `top` | 兩個 Unity Cylinder，沒有正式藥罐外觀；未見獨立漂白錠模型 | 罐身、標籤、瓶蓋，以及需要呈現時的錠劑本體 |
| 高 | 未展開廢棄袋 `Container/bag` | Unity Cube | 未使用／收折狀態的廢棄袋 |
| 高 | 展開／束口／包裝完成的廢棄袋 | 目前用一般 `DeskTrashBin.fbx/TrashBag_low` 作開袋外觀；束口主要靠文字確認，未接多狀態袋子 | 內外袋、開口、束口及綁好等可切換狀態；既有多狀態 GLB 尚未使用 |
| 中 | 化療溢灑物資容器 `placeObjs/Container` | `FoodContainer4.fbx`；預覽為灰色盒身、藍色盒蓋的食品容器 | 換成處理包／收納箱外觀，或確認課程確實要以收納盒呈現；目前已有醫療用品素材可評估 |
| 中 | 設置警戒線用的繩捲 `Cordon/reel/TapeMedical` | `TapeMedical.fbx`；預覽為素色膠帶捲 | 雖有模型，但目前像醫療膠帶，尚非明確可辨識的警戒帶捲／捲盤 |
| 中 | 撤除收線器 `Prefabs/teardown.prefab` | Unity Cube，沒有模型子物件；執行時才生成 | 收線器／收捲警戒帶的外觀；這一項只看編輯器初始場景容易漏掉 |
| 中 | 收好的警告帶 `lineBall` | Unity Sphere | 成團或捲起的警戒帶外觀，供丟棄步驟使用 |

看護墊與抹布根物件上的 Cube Renderer 已停用，畫面上實際看到的是毛巾網格；因此問題是「看護墊借用毛巾」，不是四塊裸方塊。

## 可保留為操作標記的物件

- `P1`～`P4`：目前都是可見 Cube，作為警戒線的目標點。若希望畫面呈現實體警戒樁，需要換模型；若只是提示「繩捲靠近此處」，可繼續當操作標記，不必急著做真實樁。
- `*_placeZone`、`warningPosition*`、擦拭格子、污染範圍標記及射線擺位板：屬教學提示／互動區域，使用簡單幾何是合理做法。
- `PourTip`、`step*_UI_position`、垃圾桶周圍的碰撞代理、`bagPosition`：主要作定位或碰撞，相關代理 Renderer 已隱藏，不應列為缺少模型。
- `Placeholder`、`wraningObj`、`wraningObj2`、舊 `Spill`、舊 Plane／Floor：為未啟用的舊占位物件，不是目前需要優先補模型的可見教具。
- 警戒帶線段已有 `alertLine` 材質與 `waringAlert.png`，不是完全沒有外觀；主要待補的是捲盤、收線器與收回後的帶子。

## 已接入實際模型，可先保留

| 物件 | 實際來源 | 補充 |
| --- | --- | --- |
| N95 | `Models/PPE/N95Mask.glb` | 根物件仍有 Cube MeshFilter，但 Renderer 已關閉，不能因此判成暫代方塊 |
| 兩支水瓶 | `Models/Bottle/WaterBottle.glb` | 已使用 Body／Cap／Label；場景名稱仍叫 `fiji water bottle`，但幾何來源已換新 |
| 液體、粉末溢灑 | `Models/Spill/ChemoLiquid.glb`、`ChemoPowder.glb` | 已有模型與擦除材質 |
| 警告牌兩張 | `Ghost Zone/.../3D_cartoon_road_signs.fbx` 的 `banner sign toxic` | 有實際模型；目前是通用毒性警示牌，若需專案專用文字／圖案，再調整標示即可 |
| 水槽 | `Models/sink.glb` | 已有實際模型 |
| 最終廢棄物收集桶 | `Models/trashCan/source/trash_can_finish.fbx` | 已有桶體、蓋子與輪子 |
| 現場垃圾桶 | `Models/DeskTrashBin.fbx` | 有桶體及袋子幾何；多狀態毒性廢棄袋仍需另外接入 |
| 吸水抹布 `cloth`、`cloth2` | `Models/sim.fbx` + 毛巾貼圖 | 已有布料模型。若毛巾外觀符合課程需求，可以保留，優先更換看護墊以區分用途 |

「已有實際模型」指已接入對應幾何，不代表已完成所有貼圖、標示或院內教材外觀校對。

## 已有素材，但尚未接入主場景

1. **多狀態廢棄袋**：
   - [不透明版本](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Models/生物醫療廢棄物%284袋子%29_不透明.glb)
   - [標籤印在袋上版本](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Models/生物醫療廢棄物%284袋子%29_不透明_標籤印在袋上.glb)
   - 兩個資產 GUID 在主場景均為 0 次引用。標籤版本包含 `Bag_Open`、`Bag_Closed`、內外袋及繩結等節點，可作為多狀態袋的候選來源；尚未串接步驟切換。
2. **醫療用品組**：[Medical_Kit.fbx](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/Assets/Ace/Models/Medical_Kit.fbx)。包含 `MedicalPackage`、`PadStack`、`PillFlask`、`Towels` 等網格；主場景 GUID 為 0 次引用。可先評估可重用部分，不能直接假定整組就是本課程需要的化療處理包。
3. **藥罐候選素材**：[pill+bottle+3d+model.glb](C:/Users/User/Desktop/Ace/ChemotherapyDrup/model/pill+bottle+3d+model.glb)，位於 Unity 的 Assets 外，尚未接入漂白錠罐。另有蒸餾水瓶候選素材，但目前兩支水瓶已使用另一套模型。
4. **髮帽、手套**：[HairCap.glb](C:/Users/User/Desktop/Ace/ChemotherapyDrup/1021_Model/Optimized/HairCap.glb)、[Gloves.glb](C:/Users/User/Desktop/Ace/ChemotherapyDrup/1021_Model/Optimized/Gloves.glb)，位於 Assets 外，已減面但未放進課程。依先前決策，PPE 先維持影片示範，這部分暫不改動。
5. **人物教練**：仍是 `animal_people_wolf_1_SimpleMovement` 樣例角色，已依使用者決定隱藏並停止人物動畫，不列入近期必補項目。護目鏡、隔離衣、鞋套目前亦以影片呈現，沒有接入對應互動模型。

## 建議補模型順序

先處理 **看護墊 → 漂白錠罐／錠劑 → 廢棄袋狀態 → 處理包 → 警戒帶器材**。這些物件會直接影響學員辨識「現在要拿哪一件」與「操作後應變成什麼樣子」。四個警戒目標點與已暫緩的人物／PPE 模型可放在後面。

本次模型預覽：[毛巾](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/ReviewCaptures/ModelAudit/sim.png)、[食品容器](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/ReviewCaptures/ModelAudit/FoodContainer4.png)、[膠帶捲](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/ReviewCaptures/ModelAudit/TapeMedical.png)、[廢棄袋候選素材](C:/Users/User/Desktop/Ace/ChemotherapyDrup/Chemotherapy_MR/ReviewCaptures/ModelAudit/WasteBagCandidate.png)。
