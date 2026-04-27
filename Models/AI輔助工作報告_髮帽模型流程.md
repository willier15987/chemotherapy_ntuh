# AI 輔助 3D 建模工作報告

---

## 標題

**AI 驅動的 3D 角色資產製作流程 — 模型高轉低暨法線貼圖烘焙**

---

## 用途

本次工作的目的在於將高多邊形（High-Poly）3D 模型，透過 AI 自動化流程轉換為適合遊戲引擎使用的低多邊形（Low-Poly）版本，並同步完成法線貼圖（Normal Map）的烘焙，使低模在視覺上仍能呈現高模的細節表現。

---

## 工具

| 工具 | 說明 |
|------|------|
| **Claude Code (claude-sonnet-4-6)** | AI 主體，負責規劃流程、撰寫 Python 指令、分析錯誤並修正 |
| **Blender 5.1** | 3D 建模軟體，執行模型操作、減面、UV 展開、烘焙 |
| **blender-mcp** | Model Context Protocol 伺服器，透過 Socket (localhost:9876) 讓 AI 直接操控 Blender |
| **uvx / uv** | Python 套件執行環境，用於啟動 MCP 伺服器 |

---

## 內容說明

本次工作的核心在於透過 MCP（Model Context Protocol）技術，將 Claude AI 與 Blender 3D 軟體進行雙向串接，使 AI 能夠在不需要人工手動操作 Blender 的情況下，直接下達建模指令、查詢場景資訊、執行 Python 腳本，全程由 AI 驅動完成整個資產製作流程。

**串接架構**方面，blender-mcp 在 Blender 內部啟動一個 Socket 伺服器（Port 9876），Claude AI 透過 JSON 格式的指令與其通訊。指令類型包含 `get_scene_info`（查詢場景）、`get_object_info`（查詢物件面數與屬性）、`execute_code`（執行任意 Blender Python 腳本）等，讓 AI 能夠完整掌控 Blender 的操作。

**實際執行流程**分為六個階段：

1. **場景確認**：AI 自動查詢場景中的所有物件，確認模型已成功匯入，並取得原始面數。

2. **高模保留與複製**：為保留高模以供後續烘焙使用，AI 指示 Blender 將高模複製一份，並分別整理至 HIGH 與 LOW 兩個 Collection，確保場景結構清晰。

3. **低模減面**：對低模套用 Decimate Modifier，以 25% 的保留比例進行中度減面，達到遊戲資產的效能要求。

4. **UV 展開**：由於匯入的低模缺少 UV 資料（烘焙的必要條件），AI 即時診斷錯誤，自動執行 Smart UV Project 進行自動展 UV，並確認 UV 圖層建立成功。

5. **法線貼圖烘焙**：建立專用烘焙材質與的目標影像，設定 Cycles 渲染引擎，啟用 Selected to Active 模式（高模傳低模），成功將高模的幾何細節烘焙為 Normal Map。

6. **輸出儲存**：將烘焙完成的法線貼圖自動儲存至本地磁碟。

整個流程中，AI 不僅執行既定步驟，還能即時處理錯誤（如缺少 UV、路徑無效等），自行診斷原因並調整指令，展現出高度的自主性與問題解決能力。

---