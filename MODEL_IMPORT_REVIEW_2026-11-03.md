# 模型檢查與套用結果

日期：2026-11-03。主場景：`Chemotherapy_MR/Assets/Ace/Scene/NewLesson.unity`。
原始素材保留；場景使用 `Assets/Ace/Models/Optimized/` 的英文檔名版本。面數均為三角面。

## 新增的四個素材

| 原檔 | 辨識／原始規格 | 處理後 | 套用結果 |
| --- | --- | --- | --- |
| `3a4af5c67ca04b2986fc33b4d9c42809.glb` | 開蓋物資箱；3,226 面、5 個 Renderer、3 材質，2048×512 貼圖 | 保留 3,226 面；GLB 約 176 KiB | 已替換 `Container` 外觀，保留容器中的器材、物理與原有引用 |
| `6af7bc4f82244f8ca0c019c370d3b515.glb` | 三角警示框架與支架；2,592 面、18 個 Renderer、5 材質，無貼圖 | 合併為 1 個 MeshRenderer、5 個 submesh，約 87 KiB | 已替換兩張警示牌，補黃色實體面板與雙面「化療藥品溢灑／請勿靠近」文字；重配 BoxCollider，保留貼地定位 |
| `994ee7232fe64b838055ce6e5129e2e6.glb` | 綠色摺疊布；34,816 面、4096² 貼圖，原檔約 34 MiB | 4,000 面、1024²，約 432 KiB | 已套用 `cloth`、`cloth2`，保留原 Renderer 元件引用，重配乾布／清水濕布／漂白水濕布材質 |
| `gloves_-thicken.glb` | 厚手套；62,299 面、2048² 貼圖 | 6,000 面、1024²，約 187 KiB | 素材可用，已輸出並匯入 `Optimized/Gloves.glb`；沿用先前 PPE「影片示範＋確認」決策，未新增穿戴操作或人物動畫 |

警示牌的 1 個 Renderer 仍有 5 個材質區段，不等於只有 1 次 draw call；新增面板與兩面文字亦有渲染成本。

## 既有但未使用的素材

- **有印刷標籤的醫療廢棄袋：已套用。** 原始 224,768 面、12 個 Renderer、最高 4096×2048 貼圖；輸出 39,593 面的四款來源集合，貼圖上限 2048×1024，GLB 約 1.40 MiB。未採用另一個約 250,340 面、48 個 Renderer 的分離標籤版本。
  - 展開的雙層袋：13,197 面、4 個 Renderer。
  - 內袋已封、外袋開口：13,198 面、4 個 Renderer。
  - 最後封好的袋：6,599 面、2 個 Renderer。
  - 課程同時只顯示其中一種；未展開的 `Container/bag` 另外使用壓薄的單袋外觀，完成擺放時隱藏並顯示地上的雙層袋。
  - 薄膜原始內外表面十分接近，直接減面會交錯閃爍；已改為外表面減面、雙面渲染，保留印刷 UV。已檢視三種狀態，以及正反面預覽。
  - 封袋仍沿用確認步驟；確認束緊內袋後顯示內袋封口，確認外袋後切換封好外觀。沒有新增綁繩手勢要求。
- **`Medical_Kit.fbx/PillFlask`：已套用漂白錠罐。** 單件僅 654 面，無貼圖；比另一个藥罐來源更省。保留原 `bleach`、Collider、瓶口、粒子與倒液事件，補「漂白錠」文字。
- **另一個藥罐來源 `model/pill+bottle+3d+model.glb`：備用。** 原 37,204 面、4K 貼圖，已輸出 4,000 面／1K 版本 `Optimized/BleachBottle.glb`；因既有 PillFlask 只需 654 面，場景優先使用後者。
- **髮帽：備妥。** `1021_Model/Optimized/HairCap.glb` 已匯入同一 Optimized 資料夾，7,999 面、2 個 Renderer、5 張 1K 貼圖；PPE 繼續以影片呈現。
- **醫療用品組其餘部分：未硬套。** 整組 48,278 面、43 個 Renderer，其中 MetalBox 就有 35,834 面；只抽取適合的單件。`PadStack` 644 面、`Sheets` 7,200 面、`Towels` 2,400 面、`MedicalPackage` 44 面雖可匯入，但外觀分別更接近捲料、紗布、毛巾及簡單包裝，不能據此當成吸水看護墊。

## 場景與效能處理

- 保留互動根物件身分、既有 UnityEvent、抓取元件、步驟追蹤與快照引用，主要更換外觀子物件或原 Renderer 所用網格。
- 抹布可見尺寸約 17×17 公分、厚約 1.7 公分；漂白錠罐約高 14 公分。開口袋約 48×64×36 公分，封好後約 34×48×29 公分，袋底離地 2 mm。
- 開口袋使用四面薄壁碰撞，保留投入空間；封好時停用薄壁、啟用完整攜帶 BoxCollider。丟棄目標改為袋內開口附近並隨袋移動，避免必須對準地板上的根座標。
- `ModelStateController` 與 `StepModelState` 接管袋子外觀／碰撞切換，支援上一步及新一輪課程還原。
- `StepController` 的閃爍改為作用於原本可見的模型子 Renderer，跳過已停用的舊外觀、文字、粒子與繩線，避免代理方塊重新出現。
- 丟棄判定改到 `FixedUpdate`，與剛體同步；修正低幀率／更新停頓時物件先落過袋口、之後才執行判定的情形。
- Optimized GLB 開啟 mipmap、材質 instancing、Android 自動壓縮，編輯器實際匯入格式為 ASTC 6×6；停用 mesh Read/Write 與 texture Read/Write 選項。UnityGLTF 產生的部分 normal map 仍回報可讀，並未宣稱所有貼圖都沒有 CPU 副本。
- 手套、髮帽與備用藥罐只做素材準備，沒有放入課程渲染或新建 PPE 操作。

## 驗證

已完成 **65 項 Play Mode 檢查，全部通過**，紀錄：`Chemotherapy_MR/ReviewCaptures/ModelImport/runtime_validation.txt`。

包含正常開課與液體／粉末新一輪、8 件器材實際吸附擺放、兩條抹布網格／乾濕材質與上一步還原、三個倒液步驟的射線命中及未命中、警示牌放置後底部離地 2 mm、各封袋階段只顯示一種外觀、攜帶碰撞切換、SDK 抓取與放手後丟棄推進、抹布手持時不回復及實際掉落後回復可抓取位置。最後重新進入 Play 驗證時 Console 無 error，測試結束已停止 Play，場景保存為課程初始狀態。

面數、貼圖尺寸／格式及狀態統計：`Chemotherapy_MR/ReviewCaptures/ModelImport/runtime_asset_metrics.json`。外觀預覽：`Chemotherapy_MR/ReviewCaptures/ModelImport/Applied/`。

這些是編輯器模型與操作檢查，**尚未量測 Quest 實機 FPS、GPU 時間或雙眼畫質**。仍應在頭盔確認文字可讀距離、箱內器材辨識與取用手感。

## 仍待正確模型

吸水看護墊 `pad/pad2` 仍借用毛巾；設置用警戒帶捲盤、撤除收線器 `teardown.prefab`、收好的警告帶 `lineBall` 仍是原有暫代外觀。此次素材沒有適合的對應模型。警戒目標點與擦拭區域可繼續作教學標記；人物動畫維持隱藏。

重建工具：`Models/prepare_runtime_models.py`（Blender CLI），可在 `--` 後指定 `WasteBags` 等單一輸出名稱；Unity 場景安裝工具：`Tools/Ace/Install Reviewed Runtime Models`。原始檔案不會被重寫。
