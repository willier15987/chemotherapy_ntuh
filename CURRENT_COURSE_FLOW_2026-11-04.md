# 目前課程逐步明細（2026-11-04）

來源：主場景 `Assets/Ace/Scene/NewLesson.unity` 實際 `TutorialManager.phases → TutorialPhase.steps` 與 Handler、Condition、Lifecycle 設定。這份文件描述目前教材文字與程式判定，未將待確認教材當成已核定 SOP。

共 6 階段、51 個設定步驟；共用一張看護墊及擦拭／丟棄步驟，只有粉末需要沾濕。單次液體執行 50 步、粉末執行 51 步（含階段開場與完成頁），另有開課面板及結訓畫面。

## 本次進出規則與穿戴順序

| 時點 | 規則 |
| --- | --- |
| 警戒線尚未封閉 | 教材要求留在溢灑區外；尚未啟用封閉多邊形監控 |
| 封閉後、PPE 尚未完成 | 須在線外；誤入時顯示「PPE 尚未依序穿戴完成」並嗶聲 |
| Phase2 雙層手套完成確認後 | 可從線外走入，不要求立即進入 |
| 首次進入後、鞋套尚未脫除完成 | 須在線內；離開時顯示「脫除鞋套前不可離開」並嗶聲 |
| Phase5 鞋套脫除完成確認後 | 可離開，即使警戒線尚未撤除 |
| 上一步／重新開始 | 上一步依進度恢復限制；重來清除本輪進入紀錄 |

使用頭部水平位置判定，保留 0.3 公尺前傾／追蹤容錯，持續越界 0.5 秒才警告，約每 2 秒嗶聲一次。這是警告提示，不會移動或阻擋學員身體。

穿戴順序：Phase1 先戴 N95；Phase2 再依序髮帽→護目鏡→防水隔離衣→鞋套→雙層手套（先內層，再外層）。一般下一步按鈕依序推進；PPE 實際穿著及影片是否看完仍由學員確認。

脫除順序：Phase5 外層手套→護目鏡→髮帽→隔離衣→鞋套。內層手套與 N95 保留至 Phase6 指定步驟。

## 開課

1. 輸入學號（數字鍵盤）。
2. 選擇液體或粉末情境，本次只走選中的分支。
3. 開課面板關閉後開始第一階段；每次重新練習重新輸入。
4. 場景位置可透過左手選單開啟射線拖曳擺位，單手平移、雙手水平旋轉，關閉後鎖定。

## 第 1 階段：Phase1_InitialResponse（6 步）

| 編號／場景步驟 | 目前面板標題與完整文字 | 操作／完成條件 |
| --- | --- | --- |
| 1-0<br>`Step0_Intro` | **Phase 1：初始反應**<br>發現化療藥物溢灑，立即啟動緊急應變。<br>PPE 全部穿戴完成前，請留在溢灑區外。<br>按「下一步」開始。 | 按主面板「下一步」。 |
| 1-1<br>`Step1_WearMask` | **步驟1：佩戴 N95 口罩**<br>請拿起 N95 口罩並佩戴至臉部。 | 拿起N95 口罩靠近指定臉部錨點，穿戴事件觸發後自動推進。這是距離判定，不檢測密合性。 |
| 1-2<br>`Step2_MarkZone` | **步驟2：確認污染範圍**<br>請在污染區外觀察溢灑範圍，確認需處理的區域。<br>避免他人進入；PPE 穿戴完成前請勿入內。<br>確認後按「下一步」。 | 按主面板「下一步」。 |
| 1-3<br>`Step3_PlaceWarning` | **步驟3：設置警告標誌**<br>請將警告標誌放置到指定位置，標示化療藥物危險區域。 | 指定的 2 個放置區全部完成吸附後自動推進；持物時不吸附，放手靠近指定點才計算。 |
| 1-4<br>`Step4_PullCordon` | **步驟4：拉設警戒繩**<br>在線外依序繞四根樁，再回第一根封閉。<br>封閉後留在線外，PPE 全部完成才可進入。 | 手持捲盤依 P1→P2→P3→P4→P1 封閉；觸發距離 25 公分。放手／追蹤中斷保留進度，完成後推進。 |
| 1-5<br>`Step5_Complete` | **Phase 1 完成**<br>初始反應措施已完成！<br>警戒線已封閉，請留在線外，接著依序完成個人防護裝備穿戴。 | 按主面板「下一步」。 |

## 第 2 階段：Phase2_PPEDonning（7 步）

| 編號／場景步驟 | 目前面板標題與完整文字 | 操作／完成條件 |
| --- | --- | --- |
| 2-0<br>`Step0_Intro` | **Phase 2：個人防護裝備穿戴**<br>請在線外依序穿戴，不可跳步：<br>髮帽→護目鏡→防水隔離衣→鞋套→雙層手套。<br>每項完成才按「下一步」，全部完成才可進入。 | 按主面板「下一步」。 |
| 2-1<br>`Step1_HairCap` | **步驟 1：佩戴髮帽**<br>穿戴第 1/5 項：請依照示範戴上髮帽。<br>請留在警戒線外；完成本項後才按「下一步」，接著戴護目鏡。 | 觀看指定影片、依教材跟做後按主面板「下一步」。系統不辨識實際穿脫，也未強制播放完畢。 |
| 2-2<br>`Step2_Goggles` | **步驟 2：佩戴護目鏡**<br>穿戴第 2/5 項：確認髮帽已戴妥，再依照示範戴上護目鏡。<br>請留在警戒線外；完成本項後才按「下一步」，接著穿防水隔離衣。 | 觀看指定影片、依教材跟做後按主面板「下一步」。系統不辨識實際穿脫，也未強制播放完畢。 |
| 2-3<br>`Step3_Gown` | **步驟 3：穿著防水隔離衣**<br>穿戴第 3/5 項：確認髮帽與護目鏡已戴妥，再依照示範穿上防水隔離衣。<br>請留在警戒線外；完成本項後才按「下一步」，接著穿鞋套。 | 觀看指定影片、依教材跟做後按主面板「下一步」。系統不辨識實際穿脫，也未強制播放完畢。 |
| 2-4<br>`Step4_ShoeCovers` | **步驟 4：穿著鞋套**<br>穿戴第 4/5 項：確認前面的裝備已依序穿戴，再依照示範穿上鞋套。<br>請留在警戒線外；完成本項後才按「下一步」，接著戴雙層手套。 | 觀看指定影片、依教材跟做後按主面板「下一步」。系統不辨識實際穿脫，也未強制播放完畢。 |
| 2-5<br>`Step5_Gloves` | **步驟 5：戴上雙層手套**<br>第 5/5 項：依示範先戴內層、再戴外層手套。<br>內層在袖口內，外層包覆袖口。<br>在線外確認全部 PPE 戴妥後，才按「下一步」。 | 觀看指定影片、依教材跟做後按主面板「下一步」。系統不辨識實際穿脫，也未強制播放完畢。 |
| 2-6<br>`Step6_Complete` | **Phase2 PPE 穿戴完成**<br>PPE 已全部依序穿戴完成，現在可進入溢灑區。<br>進入後，鞋套脫除完成前不可離開。<br>按「下一步」繼續。 | 按主面板「下一步」。 |

## 第 3 階段：Phase3_MaterialPrep（7 個設定步驟；液體走 6 個，粉末走 7 個）

| 編號／場景步驟 | 目前面板標題與完整文字 | 操作／完成條件 |
| --- | --- | --- |
| 3-0<br>`Step0_Intro` | **Phase 3：溢灑處理準備**<br>確認 PPE 穿戴完成後再進入，鞋套脫完前不可離開。<br>液體與粉末擇一處理，共用一張看護墊。<br>請按「下一步」準備七件器材。 | 按主面板「下一步」。 |
| 3-1<br>`Step1_PlaceItems` | **步驟 1：擺放器材**<br>請將七件器材放到對應位置：<br>看護墊、兩條抹布、兩支水瓶、漂白錠罐、廢棄袋。 | 七個放置區全部完成吸附後自動推進；只需一張看護墊。 |
| 3-2<br>`Step2_IdentifySpill` | **液體：步驟 2：確認液體溢灑**<br>本次為液體溢灑，使用乾看護墊直接吸附，不需沾濕。<br>確認後按「下一步」。<br>**粉末：步驟 2：確認粉末溢灑**<br>本次為粉末溢灑，需先用清水沾濕看護墊，再清除粉末。<br>確認後按「下一步」。 | 依開課選定情境顯示說明，按「下一步」確認。 |
| 3-3<br>`Step3_WetPowderPad` | **步驟 3：沾濕看護墊**<br>請拿起清水瓶，倒在看護墊上，使其充分濕潤。<br>此步驟只用於粉末溢灑。<br>**僅限粉末情境** | 僅粉末執行：手持清水瓶倒準共用看護墊 Collider，切換濕潤材質後自動推進；液體跳過本步。 |
| 3-4<br>`Step4_AbsorbSpill` | **液體：步驟 3：吸附液體溢灑**<br>請拿起乾看護墊，直接吸附液體溢灑，不需先沾濕。<br>手持看護墊覆蓋污染區，直到吸附完成。<br>**粉末：步驟 4：清除粉末溢灑**<br>請拿起已沾濕的看護墊，覆蓋並清除粉末溢灑。<br>手持看護墊擦拭污染區，直到清除完成。 | 同一 Handler／同一張看護墊。液體：乾墊直接吸附，44/48 格，不要求濕潤材質；粉末：先沾濕，27/30 格，另檢查濕潤材質。兩者都要求手持指定看護墊。 |
| 3-5<br>`Step5_DisposePad` | **液體：步驟 4：丟棄看護墊**<br>將使用過的看護墊放入毒性廢棄物雙層袋。<br>**粉末：步驟 5：丟棄看護墊**<br>將使用過的看護墊放入毒性廢棄物雙層袋。 | 共用同一丟棄 Handler；看護墊放手且接近袋內目標 20 公分內即隱藏、推進。液體顯示步驟 4，粉末顯示步驟 5。 |
| 3-6<br>`Step6_Complete` | **Phase3 溢灑處理完成**<br>溢灑處理完成！<br>即將進入清潔消毒階段。 | 按主面板「下一步」。 |

七件物資：看護墊、清水抹布、漂白水抹布、清水瓶 1、清水瓶 2、漂白錠罐、未展開廢棄袋。第二張看護墊及其放置標記已移除；袋子擺放完成後顯示地面雙層開口袋。

液體路徑：開場→七件器材→辨識→乾墊吸附→丟棄→完成。粉末路徑：開場→七件器材→辨識→沾濕同一張看護墊→清除粉末→丟棄→完成。

共用擦拭、丟棄步驟依情境顯示對應編號。粉末沾濕、共用擦拭及共用丟棄的舊語音暫停，待依新流程重錄。

化療藥品液體／粉末 tip 皆在 `Step4_AbsorbSpill` 擦拭完成、進入丟棄看護墊時立即隱藏，不再等丟棄結束。回到擦拭步驟重新操作會恢復對應 tip。

## 第 4 階段：Phase4_Decontamination（11 步）

| 編號／場景步驟 | 目前面板標題與完整文字 | 操作／完成條件 |
| --- | --- | --- |
| 4-0<br>`Step0_Intro` | **Phase 4：清潔處理**<br>進行清水清潔與化學去活性。<br>請留在警戒線內，完成後續 PPE 脫除流程中的鞋套脫除，才可離開。<br>請按「下一步」開始清潔處理。 | 按主面板「下一步」。 |
| 4-1<br>`Step1_WetCloth` | **步驟 1：沾濕抹布**<br>請拿起清水瓶，將水倒在抹布上，以不滴水為原則。 | 手持清水瓶 1並傾斜，瓶口向下射線命中清水抹布的 Collider 後切換材質並自動推進。沒有量測液量或錠劑劑量。 |
| 4-2<br>`Step2_WipeClean` | **步驟 2：清水擦拭**<br>請拿起清水抹布，由外向內擦拭。 | 必須手持清水抹布接觸判定格；需完成 16/16 格。外圈完成後才接受內圈。達門檻後自動推進。 |
| 4-3<br>`Step3_DisposeCloth1` | **步驟 3：丟棄抹布**<br>擦拭完畢後，丟入標有有毒性廢棄物雙層塑膠袋。 | 清水抹布已放手，根座標接近目標 20 公分內即隱藏物件並推進；目標為廢棄袋內 WasteOpening。 |
| 4-4<br>`Step4_AddBleach` | **步驟 4：加入漂白錠**<br>拿起漂白錠，全數倒入500c.c清水中。 | 手持漂白錠罐並傾斜，瓶口向下射線命中清水瓶 2 的內容物的 Collider 後切換材質並自動推進。沒有量測液量或錠劑劑量。 |
| 4-5<br>`Step5_ShakeMix` | **步驟 5：均勻搖晃**<br>搖晃均勻後，即可得到濃度2%漂白水。 | 按「下一步」確認；沒有搖晃動作或濃度計算。 |
| 4-6<br>`Step6_WetClothBleach` | **步驟 6：抹布沾濕漂白水**<br>請拿起2%漂白水，將抹布2沾漂白水，以不滴水為原則。 | 手持清水瓶 2／混合後的漂白水瓶並傾斜，瓶口向下射線命中漂白水抹布的 Collider 後切換材質並自動推進。沒有量測液量或錠劑劑量。 |
| 4-7<br>`Step7_WipeBleach` | **步驟 7：漂白水擦拭**<br>使用沾漂白水之抹布清潔現場，由外向內擦拭。 | 必須手持漂白水抹布接觸判定格；需完成 16/16 格。外圈完成後才接受內圈。達門檻後自動推進。 |
| 4-8<br>`Step8_DisposeCloth2` | **步驟 8：丟棄漂白水抹布**<br>擦拭完畢後，丟入標有有毒性廢棄物雙層塑膠袋。 | 漂白水抹布已放手，根座標接近目標 20 公分內即隱藏物件並推進；目標為廢棄袋內 WasteOpening。 |
| 4-9<br>`Step9_WaitDeactivate` | **步驟 9：去除活性**<br>確保表面有漂白水覆蓋保持濕潤，等待10分鐘去除活性。 | 按「下一步」教學快轉；不要求學員真的等待 10 分鐘。 |
| 4-10<br>`Step10_Complete` | **Phase4 清潔處理完成**<br>清潔處理完成！<br>即將裝備脫除階段。 | 按主面板「下一步」。 |

兩次清水／漂白水擦拭實際均使用 `clean_wipeZone`，各 16 格、由外向內且須全部完成；場景另有 `bleach_clean_wipeZone`，但未被本階段 Handler 使用。教材標示 500 c.c.、2% 為文字與外觀呈現，程式未模擬化學配比。

## 第 5 階段：Phase5_PPEDoffing（7 步）

| 編號／場景步驟 | 目前面板標題與完整文字 | 操作／完成條件 |
| --- | --- | --- |
| 5-0<br>`Step0_Intro` | **Phase 5：個人防護裝備脫除**<br>依序脫除：外手套→護目鏡→髮帽→隔離衣→鞋套。<br>脫下物品放入雙層袋；鞋套脫完前不可離開。<br>保留 N95、內層手套；每項完成才按「下一步」。 | 按主面板「下一步」。 |
| 5-1<br>`Step1_OutterGloves` | **步驟 1：脫下外層手套**<br>脫除第 1/5 項：請依照示範脫下外層手套，放入毒性廢棄物雙層塑膠袋。<br>保留內層手套，請留在警戒線內；完成後按「下一步」。 | 觀看指定影片、依教材跟做後按主面板「下一步」。系統不辨識實際穿脫，也未強制播放完畢。 |
| 5-2<br>`Step2_Goggles` | **步驟 2：脫下護目鏡**<br>脫除第 2/5 項：外層手套脫除後，再依照示範脫下護目鏡，放入毒性廢棄物雙層塑膠袋。<br>請留在警戒線內；完成後按「下一步」。 | 觀看指定影片、依教材跟做後按主面板「下一步」。系統不辨識實際穿脫，也未強制播放完畢。 |
| 5-3<br>`Step3_HairCap` | **步驟 3：脫下髮帽**<br>脫除第 3/5 項：護目鏡脫除後，再依照示範脫下髮帽，放入毒性廢棄物雙層塑膠袋。<br>請留在警戒線內；完成後按「下一步」。 | 觀看指定影片、依教材跟做後按主面板「下一步」。系統不辨識實際穿脫，也未強制播放完畢。 |
| 5-4<br>`Step4_Gown` | **步驟 4：脫除防水隔離衣**<br>脫除第 4/5 項：髮帽脫除後，再依照示範脫除防水隔離衣，放入毒性廢棄物雙層塑膠袋。<br>鞋套尚未脫除，請留在警戒線內；完成後按「下一步」。 | 觀看指定影片、依教材跟做後按主面板「下一步」。系統不辨識實際穿脫，也未強制播放完畢。 |
| 5-5<br>`Step5_ShoeCovers` | **步驟 5：脫下鞋套**<br>第 5/5 項：脫下鞋套，放入毒性廢棄物雙層袋。<br>完成並按「下一步」確認後，才可離開警戒區。<br>N95、內層手套保留至後續步驟。 | 觀看指定影片、依教材跟做後按主面板「下一步」。系統不辨識實際穿脫，也未強制播放完畢。 |
| 5-6<br>`Step6_Complete` | **Phase5 外層裝備與鞋套脫除完成**<br>外層裝備與鞋套已依序脫除，現在可離開警戒區。<br>N95、內層手套保留至後續步驟。<br>按「下一步」繼續最終清理。 | 按主面板「下一步」。 |

## 第 6 階段：Phase6_FinalCleanup（13 步）

| 編號／場景步驟 | 目前面板標題與完整文字 | 操作／完成條件 |
| --- | --- | --- |
| 6-0<br>`Step0_Timer` | **Phase6：去活性完成**<br>10 分鐘已過，去活性程序完成，請繼續後續處理步驟。 | 按「下一步」教學快轉；不要求學員真的等待 10 分鐘。 |
| 6-1<br>`Step1_TeardownCordon` | **步驟1：撤除警戒線**<br>收起警戒帶，將警戒線收回。 | 拿起執行期生成的收線器，依 P4→P3→P2→P1 收回，全部完成後顯示收好的警戒帶並推進。 |
| 6-2<br>`Step2_DisposeTape` | **步驟2：丟棄警戒帶**<br>將收好的警戒帶放入毒性廢棄物袋中。 | 收好的警戒帶已放手，根座標接近目標 20 公分內即隱藏物件並推進；目標為廢棄袋內 WasteOpening。 |
| 6-3<br>`Step3_SealInnerBag` | **步驟3：內層塑膠袋束口**<br>將內層毒性廢棄物袋束口綁緊，確認無滲漏。<br>請操作袋旁的場景確認面板，按「確認」繼續。 | 在場景 UI 按「確認」，進入下一步時改為內袋封口外觀。束口時袋子固定且不可抓取；主面板「下一步」不能跳過。未偵測實際綁繩動作。 |
| 6-4<br>`Step4_RemoveInnerGloves` | **步驟4：脫去內層手套**<br>依照影片示範，小心脫去內層手套，避免污染手部，完成後點擊下一步。 | 觀看指定影片、依教材跟做後按主面板「下一步」。系統不辨識實際穿脫，也未強制播放完畢。 |
| 6-5<br>`Step5_WearNewGloves` | **步驟5：換上新手套**<br>戴上一雙全新的清潔手套，準備處理外層廢棄物袋。 | 按主面板「下一步」。 |
| 6-6<br>`Step6_SealOuterBag` | **步驟6：外層塑膠袋束口**<br>將外層毒性廢棄物袋束口綁緊，確認雙層包裝密封。<br>請操作袋旁的場景確認面板，按「確認」繼續。 | 在場景 UI 按「確認」，進入搬運步驟時改為整袋封口外觀並開放抓取。束口時袋子固定；主面板「下一步」不能跳過。未偵測實際綁繩動作。 |
| 6-7<br>`Step7_DisposeBag` | **步驟7：丟棄廢棄物袋**<br>將封好的雙層廢棄物袋放進指定的化療廢棄物收集桶。<br>袋身進入桶內後放手，系統會自動確認完成。 | 雙層廢棄袋放手後，實體碰撞範圍的中心進入桶內 `BagDisposalVolume` 即隱藏並推進。桶內偏側、傾斜、落至桶底也能判定；仍手持、桶外或桶口上方不通過。 |
| 6-8<br>`Step8_RemoveEquip` | **步驟8：脫去裝備**<br>脫去 N95 口罩，將 N95 口罩丟入毒性廢棄物垃圾桶，接著脫去手套，將手套放入毒性廢棄物垃圾桶。完成裝備去除。 | 在另開的操作提示面板按確認／下一步；主面板不以一般「下一步」直接完成。動作本身未偵測；洗手亦未實際計時 20 秒。 |
| 6-9<br>`Step9_WashHands` | **步驟9：正確洗手**<br>以七步洗手法徹底清洗雙手至少 20 秒，完成後點擊下一步。 | 在另開的操作提示面板按確認／下一步；主面板不以一般「下一步」直接完成。動作本身未偵測；洗手亦未實際計時 20 秒。 |
| 6-10<br>`Step10_RemoveSign` | **步驟10：撤除警示牌**<br>回到現場，將化療溢灑警示牌收起，放回原來的存放位置。 | 指定的 2 個放置區全部完成吸附後自動推進；持物時不吸附，放手靠近指定點才計算。 |
| 6-11<br>`Step11_ContactCleaner` | **步驟11：聯絡清潔人員**<br>聯絡清潔人員，通知進行污染區域的一般清潔作業。 | 按主面板「下一步」。 |
| 6-12<br>`Step12_Report` | **步驟12：完成通報**<br>向機關主管通報事件經過，並依規定填寫異常事件通報表，完成本次化療藥品溢灑處理。 | 按主面板「下一步」。 |

袋子外觀：Step0～3 為雙層開口；Step3 確認後進入 Step4 顯示內袋封口；Step6 確認後進入 Step7 顯示整袋封好。綁袋是確認步驟，沒有實際綁繩偵測。

場景確認面板為 `ContentRoot/UI_NextBtn`（`UIStepController`），由各 Step 的 `UIHandler` 控制。位置取自 `Ace/Phase6/step3_UI_position`、`step6_UI_position`、`step8_UI_position`、`step9_UI_position`；`faceUser` 啟用時自動朝向 `CenterEyeAnchor`，取消時採定位物件旋轉。只旋轉朝向，不移動定位點。主教學面板另由 `ContentRoot/TutorialMainMenu/ControlMenu` 的 `InstructionPanel` 控制。

## 結訓畫面

您已完成化療藥品溢灑處理的完整流程。重點回顧：
1. 立即戴上 N95，設立警示牌與警戒線，管制人員走動。
2. 在線外依序穿戴髮帽、護目鏡、防水隔離衣、鞋套、雙層手套（內層在袖口內，外層包覆袖口），全部完成後才可進入溢灑區。
3. 液體以乾看護墊直接吸附；粉末先沾濕看護墊再清除。用過的物品丟入毒性廢棄物雙層塑膠袋。
4. 先以清水、再以 2% 漂白水由外向內擦拭，保持濕潤靜置 10 分鐘去活性。
5. 依序脫除外層手套、護目鏡、髮帽、隔離衣、鞋套，之後才可跨出污染區。
6. 撤除警戒線、束緊雙層廢棄袋、洗手、撤除警示牌、聯絡清潔人員並完成異常事件通報；若有人員受傷，需另行完成職災通報。

最後通報步驟完成後，關閉固定主面板，開啟跟隨眼前的獨立回顧 UI。共七頁（開場＋六項重點），可用手指或射線按「下一頁」，最後一頁按「重新練習」重開學號／情境面板。顯示中心位於眼前約 55 公分、下方 8 公分，平滑跟隨頭部方向。

重新開始會取消手持、還原垃圾袋位置／父物件／開口外觀與掉落回復點；箱內未展開廢棄袋也會回原位。已放置或固定的教具不可再抓取，該步驟需使用時才解鎖；其餘可拿取物品維持物理與重力。物資箱放大至約寬 56 × 深 44 × 高 24 公分，七件物資分區放置。

## 影音現況與待確認項目

| 位置 | 現在指派的影片 | 狀態 |
| --- | --- | --- |
| 2-1 步驟 1：佩戴髮帽 | `Assets/Ace/video/00.mp4` | 穿戴來源，內容仍需教材校對 |
| 2-2 步驟 2：佩戴護目鏡 | `Assets/Ace/video/01.mp4` | 穿戴來源，內容仍需教材校對 |
| 2-3 步驟 3：穿著防水隔離衣 | `Assets/Ace/video/02.mp4` | 穿戴來源，內容仍需教材校對 |
| 2-4 步驟 4：穿著鞋套 | `Assets/Ace/video/03.mp4` | 穿戴來源，內容仍需教材校對 |
| 2-5 步驟 5：戴上雙層手套 | `Assets/Ace/video/04.mp4` | 穿戴來源，內容仍需教材校對 |
| 5-1 步驟 1：脫下外層手套 | `Assets/Ace/video/04.mp4` | 沿用穿戴素材，尚非對應脫除示範 |
| 5-2 步驟 2：脫下護目鏡 | `Assets/Ace/video/01.mp4` | 沿用穿戴素材，尚非對應脫除示範 |
| 5-3 步驟 3：脫下髮帽 | `Assets/Ace/video/00.mp4` | 沿用穿戴素材，尚非對應脫除示範 |
| 5-4 步驟 4：脫除防水隔離衣 | `Assets/Ace/video/02.mp4` | 沿用穿戴素材，尚非對應脫除示範 |
| 5-5 步驟 5：脫下鞋套 | `Assets/Ace/video/03.mp4` | 沿用穿戴素材，尚非對應脫除示範 |
| 6-4 步驟4：脫去內層手套 | `Assets/Ace/video/03.mp4` | 目前指到鞋套用 03.mp4，與內層手套不符 |

- 已重新核對 00.mp4 與 04.mp4 的 SHA256，兩檔相同。
- 人物動畫依先前決策隱藏；沒有重錄既有語音／影片。本次單墊流程受影響的三段舊語音暫停，其餘維持原指派。
- 2026-11-04 使用者已確認：液體不沾濕，直接使用乾看護墊吸附；只有粉末需先沾濕。已套用並測試。
- 觀看影片後可直接確認下一步，未強制看完；不應把逐步確認當成實際穿戴辨識或能力評量。
- 快速跨階段跳步測試中另出現 Meta SDK `CanvasRenderTexture.OnDisable` 存取已銷毀 Camera 的例外，需另行處理影音面板生命週期；本次未修改 SDK 套件。

## 本次驗證

- 先前 44 項警戒規則／穿戴步序 Play Mode 檢查通過：`ReviewCaptures/FlowReview/boundary_validation_2026-11-04.txt`。測試注入獨立頭部座標，保留原相機追蹤；警戒封閉狀態由測試設定，未宣稱實機手勢驗收。
- 最新單墊流程 72 項整合檢查通過：`ReviewCaptures/SinglePad/validation_2026-11-04.txt`，含七件擺放、乾／濕墊條件、兩種情境、丟棄、上一步與換情境重來。修正手持物跨步驟時過早恢復重力。
- 最新主面板依實際情境檢查液體 50 頁、粉末 51 頁，共 101 個版面，均無溢出：`ReviewCaptures/SinglePad/text_layout_2026-11-04.json`。
- 仍須 Quest 實機確認頭部容錯、文字閱讀、進出警告與完整六階段操作。

## 技術接線附錄

### 1-0 Step0_Intro
- 語音：`Assets/Ace/Audio/P1/P1_0.mp3`
- NextButtonHandler：
- StepModelState：target=雙層廢棄袋；state=0

### 1-1 Step1_WearMask
- 語音：`Assets/Ace/Audio/P1/P1_1.mp3`
- WearItemHandler：wearableItem=N95 口罩

### 1-2 Step2_MarkZone
- 語音：`Assets/Ace/Audio/P1/P1_2.mp3`
- NextButtonHandler：

### 1-3 Step3_PlaceWarning
- 語音：`Assets/Ace/Audio/P1/P1_3.mp3`
- PlaceItemsHandler：zones=warningPosition、warningPosition2

### 1-4 Step4_PullCordon
- 語音：`Assets/Ace/Audio/P1/P1_4.mp3`
- CordonHandler：cordonSystem=CordonSystem；isTeardown=False

### 1-5 Step5_Complete
- 語音：`Assets/Ace/Audio/P1/P1_5.mp3`
- NextButtonHandler：

### 2-0 Step0_Intro
- 語音：`Assets/Ace/Audio/P2/P2_0.mp3`
- NextButtonHandler：
- StepModelState：target=雙層廢棄袋；state=0

### 2-1 Step1_HairCap
- 語音：`Assets/Ace/Audio/P2/P2_1.mp3`
- NextButtonHandler：

### 2-2 Step2_Goggles
- 語音：`Assets/Ace/Audio/P2/P2_2.mp3`
- NextButtonHandler：

### 2-3 Step3_Gown
- 語音：`Assets/Ace/Audio/P2/P2_3.mp3`
- NextButtonHandler：

### 2-4 Step4_ShoeCovers
- 語音：`Assets/Ace/Audio/P2/P2_4.mp3`
- NextButtonHandler：

### 2-5 Step5_Gloves
- 語音：`Assets/Ace/Audio/P2/P2_5.mp3`
- NextButtonHandler：

### 2-6 Step6_Complete
- 語音：`Assets/Ace/Audio/P2/P2_6.mp3`
- NextButtonHandler：

### 3-0 Step0_Intro
- 語音：`Assets/Ace/Audio/P3/P3_0.mp3`
- NextButtonHandler：
- StepModelState：target=DeskTrashBin；state=0

### 3-1 Step1_PlaceItems
- 語音：`Assets/Ace/Audio/P3/P3_1.mp3`
- PlaceItemsHandler：zones=AbsorbPad_placeZone、WipingCloth_placeZone、WipingCloth_placeZone 2、Water_placeZone、Water_placeZone 2、Bleach_placeZone、WasteBag_placeZone
- StepModelState：target=DeskTrashBin；state=0

### 3-2 Step2_IdentifySpill
- 語音：`Assets/Ace/Audio/P3/P3_2.mp3`
- NextButtonHandler：
- ScenarioStepText：liquidTitle=步驟 2：確認液體溢灑；liquidBody=本次為液體溢灑，使用乾看護墊直接吸附，不需沾濕。／確認後按「下一步」。；powderTitle=步驟 2：確認粉末溢灑；powderBody=本次為粉末溢灑，需先用清水沾濕看護墊，再清除粉末。／確認後按「下一步」。

### 3-3 Step3_WetPowderPad
- 語音：`未指派（待依新流程重錄）`
- PourOnTargetHandler：bottle=fiji water bottle；target=pad_sim；targetCollider=pad；dryMaterial=cloth_default [Assets/Ace/Mat/cloth_default.mat]；wetMaterial=cloth_wet [Assets/Ace/Mat/cloth_wet.mat]
- ScenarioStep：scenario=Powder

### 3-4 Step4_AbsorbSpill
- 語音：`未指派（待依新流程重錄）`
- WipeZoneHandler：wipeZone=liquid_wipeZone；powderWipeZone=powder_wipeZone；requiredWiper=pad
- ItemWetCondition：targetRenderer=pad_sim；wetMaterial=cloth_wet [Assets/Ace/Mat/cloth_wet.mat]；onlyForPowder=True
- ScenarioStepText：liquidTitle=步驟 3：吸附液體溢灑；liquidBody=請拿起乾看護墊，直接吸附液體溢灑，不需先沾濕。／手持看護墊覆蓋污染區，直到吸附完成。；powderTitle=步驟 4：清除粉末溢灑；powderBody=請拿起已沾濕的看護墊，覆蓋並清除粉末溢灑。／手持看護墊擦拭污染區，直到清除完成。

### 3-5 Step5_DisposePad
- 語音：`未指派（待依新流程重錄）`
- DisposeItemHandler：item=pad；wasteBagTarget=WasteOpening；snapDistance=0.2；lockOnReset=False
- ScenarioStepText：liquidTitle=步驟 4：丟棄看護墊；liquidBody=將使用過的看護墊放入毒性廢棄物雙層袋。；powderTitle=步驟 5：丟棄看護墊；powderBody=將使用過的看護墊放入毒性廢棄物雙層袋。

### 3-6 Step6_Complete
- 語音：`Assets/Ace/Audio/P3/P3_9.mp3`
- NextButtonHandler：

### 4-0 Step0_Intro
- 語音：`Assets/Ace/Audio/P4/P4_0.mp3`
- NextButtonHandler：
- StepModelState：target=雙層廢棄袋；state=0

### 4-1 Step1_WetCloth
- 語音：`Assets/Ace/Audio/P4/P4_1.mp3`
- PourOnTargetHandler：bottle=清水瓶 1；target=清水抹布；targetCollider=None；dryMaterial=ClothDry [Assets/Ace/Mat/RuntimeModels/ClothDry.mat]；wetMaterial=ClothWet [Assets/Ace/Mat/RuntimeModels/ClothWet.mat]

### 4-2 Step2_WipeClean
- 語音：`Assets/Ace/Audio/P4/P4_2.mp3`
- WipeZoneHandler：wipeZone=clean_wipeZone；requiredWiper=清水抹布

### 4-3 Step3_DisposeCloth1
- 語音：`Assets/Ace/Audio/P4/P4_3.mp3`
- DisposeItemHandler：item=清水抹布；wasteBagTarget=WasteOpening；snapDistance=0.2；lockOnReset=False

### 4-4 Step4_AddBleach
- 語音：`Assets/Ace/Audio/P4/P4_4.mp3`
- PourOnTargetHandler：bottle=漂白錠罐；target=清水瓶 2 的內容物；targetCollider=None；dryMaterial=liquid_shader [Assets/Ace/shader/liquid_shader.mat]；wetMaterial=liquid_shader 1 [Assets/Ace/shader/liquid_shader 1.mat]

### 4-5 Step5_ShakeMix
- 語音：`Assets/Ace/Audio/P4/P4_5.mp3`
- NextButtonHandler：

### 4-6 Step6_WetClothBleach
- 語音：`Assets/Ace/Audio/P4/P4_6.mp3`
- PourOnTargetHandler：bottle=清水瓶 2／混合後的漂白水瓶；target=漂白水抹布；targetCollider=None；dryMaterial=ClothDry [Assets/Ace/Mat/RuntimeModels/ClothDry.mat]；wetMaterial=ClothBleach [Assets/Ace/Mat/RuntimeModels/ClothBleach.mat]

### 4-7 Step7_WipeBleach
- 語音：`Assets/Ace/Audio/P4/P4_7.mp3`
- WipeZoneHandler：wipeZone=clean_wipeZone；requiredWiper=漂白水抹布

### 4-8 Step8_DisposeCloth2
- 語音：`Assets/Ace/Audio/P4/P4_8.mp3`
- DisposeItemHandler：item=漂白水抹布；wasteBagTarget=WasteOpening；snapDistance=0.2；lockOnReset=False

### 4-9 Step9_WaitDeactivate
- 語音：`Assets/Ace/Audio/P4/P4_9.mp3`
- NextButtonHandler：

### 4-10 Step10_Complete
- 語音：`Assets/Ace/Audio/P4/P4_10.mp3`
- NextButtonHandler：

### 5-0 Step0_Intro
- 語音：`Assets/Ace/Audio/P2/P2_0.mp3`
- NextButtonHandler：
- StepModelState：target=雙層廢棄袋；state=0

### 5-1 Step1_OutterGloves
- 語音：`Assets/Ace/Audio/P2/P2_5.mp3`
- NextButtonHandler：

### 5-2 Step2_Goggles
- 語音：`Assets/Ace/Audio/P2/P2_2.mp3`
- NextButtonHandler：

### 5-3 Step3_HairCap
- 語音：`Assets/Ace/Audio/P2/P2_1.mp3`
- NextButtonHandler：

### 5-4 Step4_Gown
- 語音：`Assets/Ace/Audio/P2/P2_3.mp3`
- NextButtonHandler：

### 5-5 Step5_ShoeCovers
- 語音：`Assets/Ace/Audio/P2/P2_4.mp3`
- NextButtonHandler：

### 5-6 Step6_Complete
- 語音：`Assets/Ace/Audio/P2/P2_6.mp3`
- NextButtonHandler：

### 6-0 Step0_Timer
- 語音：`Assets/Ace/Audio/P6/P6_0.mp3`
- NextButtonHandler：
- StepModelState：target=雙層廢棄袋；state=0

### 6-1 Step1_TeardownCordon
- 語音：`Assets/Ace/Audio/P6/P6_1.mp3`
- CordonHandler：cordonSystem=CordonSystem；isTeardown=True
- StepModelState：target=雙層廢棄袋；state=0

### 6-2 Step2_DisposeTape
- 語音：`Assets/Ace/Audio/P6/P6_2.mp3`
- DisposeItemHandler：item=收好的警戒帶；wasteBagTarget=WasteOpening；snapDistance=0.2；lockOnReset=False
- StepModelState：target=雙層廢棄袋；state=0

### 6-3 Step3_SealInnerBag
- 語音：`Assets/Ace/Audio/P6/P6_3.mp3`
- UIHandler：uiTip=UI_NextBtn；tipTitle=內層廢棄物袋束口；tipContent=將內層毒性廢棄物袋束口綁緊，確認無滲漏後，按「確認」。；uiPosition=step3_UI_position；trackedObjects=雙層廢棄袋
- StepModelState：target=雙層廢棄袋；state=0；lockInteraction=True

### 6-4 Step4_RemoveInnerGloves
- 語音：`Assets/Ace/Audio/P6/P6_4.mp3`
- NextButtonHandler：
- StepModelState：target=雙層廢棄袋；state=1

### 6-5 Step5_WearNewGloves
- 語音：`Assets/Ace/Audio/P6/P6_5.mp3`
- NextButtonHandler：
- StepModelState：target=雙層廢棄袋；state=1

### 6-6 Step6_SealOuterBag
- 語音：`Assets/Ace/Audio/P6/P6_6.mp3`
- UIHandler：uiTip=UI_NextBtn；tipTitle=外層廢棄物袋束口；tipContent=將外層毒性廢棄物袋束口綁緊，確認雙層包裝密封後，按「確認」。；uiPosition=step6_UI_position；trackedObjects=雙層廢棄袋
- StepModelState：target=雙層廢棄袋；state=1；lockInteraction=True

### 6-7 Step7_DisposeBag
- 語音：`Assets/Ace/Audio/P6/P6_7.mp3`
- DisposeItemHandler：item=雙層廢棄袋；disposalArea=BagDisposalVolume；wasteBagTarget=bagPosition（指定 disposalArea 時不使用單點距離）；lockOnReset=False
- StepModelState：target=雙層廢棄袋；state=2

### 6-8 Step8_RemoveEquip
- 語音：`Assets/Ace/Audio/P6/P6_8.mp3`
- UIHandler：uiTip=UI_NextBtn；tipTitle=脫去裝備；tipContent=脫去 N95 口罩，將 N95 口罩丟入毒性廢棄物垃圾桶，接著脫去手套，將手套放入毒性廢棄物垃圾桶。完成裝備去除。；uiPosition=step8_UI_position
- StepModelState：target=雙層廢棄袋；state=2

### 6-9 Step9_WashHands
- 語音：`Assets/Ace/Audio/P6/P6_9.mp3`
- UIHandler：uiTip=UI_NextBtn；tipTitle=七步驟洗手；tipContent=以七步洗手法徹底清洗雙手至少 20 秒，完成後點擊下一步。；uiPosition=step9_UI_position
- StepModelState：target=雙層廢棄袋；state=2

### 6-10 Step10_RemoveSign
- 語音：`Assets/Ace/Audio/P6/P6_10.mp3`
- PlaceItemsHandler：zones=sign_placeZone、sign_placeZone2
- StepModelState：target=雙層廢棄袋；state=2

### 6-11 Step11_ContactCleaner
- 語音：`Assets/Ace/Audio/P6/P6_11.mp3`
- NextButtonHandler：
- StepModelState：target=雙層廢棄袋；state=2

### 6-12 Step12_Report
- 語音：`Assets/Ace/Audio/P6/P6_12.mp3`
- NextButtonHandler：
- StepModelState：target=雙層廢棄袋；state=2
