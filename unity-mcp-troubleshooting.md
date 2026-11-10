# Unity MCP 串接問題與解決方法

> 適用環境：Windows 11 + Unity 6.x + Claude Code（VSCode Extension）+ MCP For Unity

---

## 問題一：MCP 工具在 Claude Code 中完全無法使用

### 症狀
- Claude Code 沒有任何 `mcp__UnityMCP__*` 工具可呼叫
- 嘗試呼叫 MCP 工具時回傳 `InputValidationError` 或工具不存在

### 原因
MCP 工具只在 **session 啟動時** 載入一次。若 Unity 在 Claude Code 開啟後才啟動，伺服器尚未就緒，Claude 這一個 session 內就不會有任何 MCP 工具。

### 解決方法
1. **先開 Unity Editor**，等待專案完全載入（左下角不轉圈）
2. 確認 MCP For Unity 插件已安裝，Unity Console 無 MCP 相關錯誤
3. **之後再開啟 Claude Code**（或重新開啟一個新的 session）

---

## 問題二：Port 8080 未正常監聽

### 症狀
- MCP 工具存在，但呼叫後回傳連線失敗或 timeout
- `telemetry_ping` 回傳 `success: false`

### 診斷指令
```bash
netstat -ano | grep :8080
```
預期看到 **LISTENING** 和 **ESTABLISHED** 兩種狀態。若只有 LISTENING 或完全沒有，代表 Unity 端 MCP Server 未正確啟動。

### 解決方法
1. 在 Unity Editor 中確認 MCP For Unity 插件的視窗（Tools > MCP For Unity）已開啟且顯示 Connected
2. 若仍未 LISTENING，重啟 Unity Editor
3. 確認防火牆未封鎖 port 8080（Windows 防火牆 → 輸入規則 → 允許 8080）

---

## 問題三：MCP 工具 schema 未載入，呼叫失敗

### 症狀
- 工具名稱出現在 system-reminder 的 deferred tools 清單中
- 直接呼叫時回傳 `InputValidationError`

### 原因
Deferred tools 預設不載入 schema，必須先透過 `ToolSearch` 取得 schema 才能呼叫。

### 解決方法
在每個 session 的最一開始，先用 `ToolSearch` 載入需要的工具：
```
ToolSearch: select:mcp__UnityMCP__manage_editor,mcp__UnityMCP__read_console
```
載入後才可正常呼叫對應工具。

---

## 問題四：Unity 重新編譯後 MCP 工具失效

### 症狀
- 修改腳本後，MCP 工具呼叫卡住或回傳 busy / timeout

### 原因
Unity 編譯（domain reload）期間，MCP Server 暫時無法處理請求。

### 解決方法
1. 等待 Unity Console 不再顯示編譯中
2. 讀取 `mcpforunity://editor/state`，確認 `is_compiling == false` 且 `ready_for_tools == true`
3. 再執行後續操作

---

## 問題五：多個 Unity Instance 同時開啟導致路由錯誤

### 症狀
- MCP 工具回應的資料與預期場景不符
- 工具回傳 "multiple instances connected" 錯誤

### 解決方法
```
set_active_instance(instance="ProjectName@hash")
```
透過 `mcpforunity://instances` 資源列出所有 instance，選擇正確的那個 pin 住。

---

## 標準啟動 SOP（每次工作前確認）

```
1. 開啟 Unity Editor → 等待專案載入完成
2. 確認 MCP For Unity 插件顯示 Connected（port 8080 LISTENING）
3. 開啟 Claude Code session
4. 用 ToolSearch 載入需要的 MCP 工具 schema
5. 呼叫 telemetry_ping 確認連線正常
6. 開始工作
```

---

## MCP 設定（本專案）

| 項目 | 值 |
|---|---|
| 連線方式 | HTTP |
| Port | 8080 |
| 啟動指令 | `uvx mcpforunityserver` |
| 設定檔 | `.claude/settings.json`（專案根目錄） |

---

## 驗證連線正常的指令

```python
# 呼叫 telemetry_ping，成功回傳代表 MCP 正常串接
manage_editor(action="telemetry_ping")
# 預期: {"success": true, "message": "telemetry ping queued"}

# 讀取 Console 確認無錯誤
read_console(types=["error", "warning"], count=10)
```
