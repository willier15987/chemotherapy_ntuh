using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Ace.Tutorial;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 把語音稿（專案根目錄的 VoiceScript_*.csv）的文字套回場景各步驟的說明面板，讓畫面和語音一致。
/// 2026-11-12 起使用者直接編輯 CSV 調整台詞；CSV 是文字的來源。
///
/// 對應方式：「建議檔名」P{階段}_{步驟序號}[_L/_P] → TutorialManager 第幾個 Phase 的第幾個 Step（從 0 起算），
/// 並核對「步驟物件」欄的名稱，不符就略過（避免步驟順序變動後改錯；見 ResolveRows）。
/// _L／_P 寫到 ScenarioStepText 的液體／粉末內文，其餘寫到 StepController.bodyText。
/// 只更新內容真的不同的步驟（忽略換行）；新文字在句號、驚嘆號、問號後換行，維持面板一句一行的排版。
/// 2026-11-20 起也同步：「標題」欄（StepController.titleText／ScenarioStepText 液體粉末標題）、
/// 「備註」欄的「場景確認面板另顯示：「標題」內文」（UIHandler 的 Tip 標題／內文），
/// 以及「附錄」列之後的元件欄位（警戒區警告、穿戴順序警告、結訓標題與內文）。
///
/// Tools/Ace/Apply Voice Script Audio：把 VoiceTools/generate_tts.py 產生的 Assets/Ace/Audio/Narration/{建議檔名}.mp3
/// 接回各步驟（2026-11-20）。共用語音接 StepController.stepAudio；_L／_P 接 ScenarioStepText 的液體／粉末語音，
/// 兩種都有時清掉該步驟的 stepAudio（不再參照舊檔）。舊旁白檔案留在 Audio/P1～P6，不刪。
/// </summary>
public static class VoiceScriptSync
{
    private static readonly Regex FileName = new(@"^P(\d+)_(\d+)(?:_([LP]))?$");

    private const string NarrationFolder = "Assets/Ace/Audio/Narration";

    /// <summary>語音稿的一列和它對應的步驟。</summary>
    private struct ScriptRow
    {
        public string[] Row;
        public string Name, Variant;
        public StepController Step;
    }

    private static string[] LoadScript(out List<string[]> rows, out string csvName)
    {
        var root = Directory.GetParent(Application.dataPath).Parent;
        var csvFile = root.GetFiles("VoiceScript_*.csv").OrderByDescending(f => f.Name).FirstOrDefault();
        if (csvFile == null) throw new FileNotFoundException("找不到語音稿 VoiceScript_*.csv", root.FullName);
        rows = ParseCsv(File.ReadAllText(csvFile.FullName, Encoding.UTF8));
        csvName = csvFile.Name;
        return rows[0];
    }

    /// <summary>
    /// 「建議檔名」P{階段}_{步驟序號}[_L/_P] → TutorialManager 第幾個 Phase 的第幾個 Step，並核對「步驟物件」欄的名稱，
    /// 不符就略過（避免步驟順序變動後改錯）。
    /// </summary>
    private static List<ScriptRow> ResolveRows(List<string[]> rows, int colName, int colStep, int minLength,
        out TutorialManager manager, StringBuilder log, ref int skipped)
    {
        manager = UnityEngine.Object.FindAnyObjectByType<TutorialManager>(FindObjectsInactive.Include);
        var phases = new SerializedObject(manager).FindProperty("phases");
        var result = new List<ScriptRow>();
        foreach (var row in rows.Skip(1))
        {
            if (row.Length <= minLength) continue;
            var m = FileName.Match(row[colName].Trim());
            if (!m.Success) continue;
            int phaseIndex = int.Parse(m.Groups[1].Value) - 1, stepIndex = int.Parse(m.Groups[2].Value);
            if (phaseIndex >= phases.arraySize) { log.AppendLine($"略過 {row[colName]}：沒有第 {phaseIndex + 1} 個 Phase"); skipped++; continue; }
            var phase = phases.GetArrayElementAtIndex(phaseIndex).objectReferenceValue as TutorialPhase;
            var steps = new SerializedObject(phase).FindProperty("steps");
            var step = stepIndex < steps.arraySize ? steps.GetArrayElementAtIndex(stepIndex).objectReferenceValue as StepController : null;
            if (step == null || step.name != row[colStep].Trim())
            {
                log.AppendLine($"略過 {row[colName]}：場景中是 {(step != null ? step.name : "（無）")}，語音稿寫 {row[colStep]}");
                skipped++;
                continue;
            }
            result.Add(new ScriptRow { Row = row, Name = row[colName].Trim(), Variant = m.Groups[3].Value, Step = step });
        }
        return result;
    }

    [MenuItem("Tools/Ace/Apply Voice Script Texts")]
    public static void Apply()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Exit Play Mode before applying texts.");
        var head = LoadScript(out var rows, out var csvName);
        int Col(string name) => Array.IndexOf(head, name);
        int colName = Col("建議檔名"), colStep = Col("步驟物件"), colText = Col("面板文字（朗讀稿）");
        int colTitle = Col("標題"), colNote = Col("備註");
        if (colName < 0 || colStep < 0 || colText < 0) throw new InvalidDataException("語音稿缺少「建議檔名」「步驟物件」或「面板文字（朗讀稿）」欄");

        var log = new StringBuilder();
        int changed = 0, skipped = 0;
        var resolved = ResolveRows(rows, colName, colStep, Math.Max(colName, Math.Max(colStep, colText)), out var manager, log, ref skipped);
        foreach (var r in resolved)
        {
            var row = r.Row;
            var step = r.Step;
            string variant = r.Variant, text = row[colText].Trim();
            SerializedObject so;
            string field, titleField;
            if (variant != "")
            {
                var scenario = step.GetComponent<ScenarioStepText>();
                if (scenario == null) { log.AppendLine($"略過 {row[colName]}：{step.name} 沒有液體／粉末文字"); skipped++; continue; }
                so = new SerializedObject(scenario);
                field = variant == "L" ? "liquidBody" : "powderBody";
                titleField = variant == "L" ? "liquidTitle" : "powderTitle";
            }
            else
            {
                so = new SerializedObject(step);
                field = "bodyText";
                titleField = "titleText";
            }
            string label = $"{row[colName]} {step.name}";
            if (SetText(so, field, text, Format, label, log)) changed++;
            // 2026-11-20 起標題也同步
            if (colTitle >= 0 && row.Length > colTitle && row[colTitle].Trim() != "" &&
                SetText(so, titleField, row[colTitle].Trim(), null, label + " 標題", log)) changed++;
            // 場景確認面板（UIHandler）：備註寫「場景確認面板另顯示：「標題」內文」
            var tip = colNote >= 0 && row.Length > colNote ? TipNote.Match(row[colNote]) : Match.Empty;
            var handler = step.GetComponent<UIHandler>();
            if (tip.Success && handler != null)
            {
                var tipSo = new SerializedObject(handler);
                if (SetText(tipSo, "tipTitle", tip.Groups[1].Value, null, label + " 確認面板標題", log)) changed++;
                if (SetText(tipSo, "tipContent", tip.Groups[2].Value, null, label + " 確認面板內文", log)) changed++;
            }
        }
        changed += ApplyAppendix(rows, log, ref skipped);
        if (changed > 0) EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
        Debug.Log($"[VoiceScriptSync] {csvName}：更新 {changed} 個步驟、略過 {skipped} 個\n{log}");
    }

    [MenuItem("Tools/Ace/Apply Voice Script Audio")]
    public static void ApplyAudio()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Exit Play Mode before applying audio.");
        var head = LoadScript(out var rows, out var csvName);
        int colName = Array.IndexOf(head, "建議檔名"), colStep = Array.IndexOf(head, "步驟物件");
        if (colName < 0 || colStep < 0) throw new InvalidDataException("語音稿缺少「建議檔名」或「步驟物件」欄");

        var log = new StringBuilder();
        int changed = 0, skipped = 0;
        var resolved = ResolveRows(rows, colName, colStep, Math.Max(colName, colStep), out var manager, log, ref skipped);
        var variants = new Dictionary<StepController, HashSet<string>>();
        foreach (var r in resolved)
        {
            string path = $"{NarrationFolder}/{r.Name}.mp3", label = $"{r.Name} {r.Step.name}";
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null) { log.AppendLine($"略過 {label}：找不到 {path}（先執行 VoiceTools/generate_tts.py）"); skipped++; continue; }
            if (r.Variant == "")
            {
                if (SetClip(new SerializedObject(r.Step), "stepAudio", clip, label, log)) changed++;
                continue;
            }
            var scenario = r.Step.GetComponent<ScenarioStepText>();
            if (scenario == null) { log.AppendLine($"略過 {label}：沒有液體／粉末文字元件"); skipped++; continue; }
            if (SetClip(new SerializedObject(scenario), r.Variant == "L" ? "liquidAudio" : "powderAudio", clip, label, log)) changed++;
            if (!variants.TryGetValue(r.Step, out var set)) variants[r.Step] = set = new HashSet<string>();
            set.Add(r.Variant);
        }
        // 液體、粉末都有自己的語音時，共用的 stepAudio 用不到，清掉避免還參照舊檔
        foreach (var pair in variants.Where(p => p.Value.Count == 2))
            if (SetClip(new SerializedObject(pair.Key), "stepAudio", null, $"{pair.Key.name} 共用語音（改用液體／粉末語音）", log)) changed++;

        if (changed > 0) EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
        Debug.Log($"[VoiceScriptSync] {csvName}：接回語音 {changed} 處、略過 {skipped} 個\n{log}");
    }

    private static bool SetClip(SerializedObject so, string field, AudioClip clip, string label, StringBuilder log)
    {
        var property = so.FindProperty(field);
        if (property == null) { log.AppendLine($"略過 {label}：沒有欄位 {field}"); return false; }
        if (property.objectReferenceValue == clip) return false;
        string before = property.objectReferenceValue != null ? AssetDatabase.GetAssetPath(property.objectReferenceValue) : "（無）";
        log.AppendLine($"{label}.{field}：{before} → {(clip != null ? AssetDatabase.GetAssetPath(clip) : "（無）")}");
        property.objectReferenceValue = clip;
        so.ApplyModifiedProperties();
        return true;
    }

    private static readonly Regex TipNote = new(@"場景確認面板另顯示：「(.+?)」(.+)$");

    /// <summary>值不同（忽略換行）才寫入；format 為 null 時原樣寫入（標題、確認面板）。</summary>
    private static bool SetText(SerializedObject so, string field, string value, Func<string, string> format, string label, StringBuilder log)
    {
        var property = so.FindProperty(field);
        if (property == null) { log.AppendLine($"略過 {label}：沒有欄位 {field}"); return false; }
        if (Normalize(property.stringValue) == Normalize(value)) return false;
        string formatted = format != null ? format(value) : value.Trim();
        log.AppendLine($"{label}：\n  原：{property.stringValue.Replace("\n", "／")}\n  新：{formatted.Replace("\n", "／")}");
        property.stringValue = formatted;
        so.ApplyModifiedProperties();
        return true;
    }

    /// <summary>
    /// 附錄（「附錄」列之後）：每列「階段」欄是元件類別名稱、「步驟物件」欄是物件名稱、「標題」欄是欄位名稱、
    /// 「面板文字」欄是內容（2026-11-20 使用者在 CSV 加的警告訊息與結訓文字）。
    /// </summary>
    private static int ApplyAppendix(List<string[]> rows, StringBuilder log, ref int skipped)
    {
        int start = rows.FindIndex(r => r.Length > 0 && r[0].Trim() == "附錄");
        if (start < 0) return 0;
        int changed = 0;
        foreach (var row in rows.Skip(start + 1))
        {
            if (row.Length < 8 || row[1].Trim() == "" || row[6].Trim() == "") continue;
            string type = row[1].Trim(), objectName = row[2].Trim(), field = row[6].Trim();
            var target = Resources.FindObjectsOfTypeAll<MonoBehaviour>()
                .FirstOrDefault(c => c != null && c.gameObject.scene.IsValid() && c.GetType().Name == type && c.gameObject.name == objectName);
            if (target == null) { log.AppendLine($"略過附錄 {type}.{field}：場景沒有 {objectName} 上的 {type}"); skipped++; continue; }
            if (SetText(new SerializedObject(target), field, row[7], FormatList, $"附錄 {type}.{field}", log)) changed++;
        }
        return changed;
    }

    /// <summary>附錄文字：有編號清單（「1. 」）時每點一行、點內不再斷句（結訓重點回顧）；沒有清單時同 Format。</summary>
    private static readonly Regex ListItem = new(@"(?<=\S)(?=\d\. )");
    private static string FormatList(string text) =>
        ListItem.IsMatch(text) ? ListItem.Replace(text.Trim(), "\n") : Format(text);

    private static string Normalize(string s) => s.Replace("\r", "").Replace("\n", "").Trim();

    /// <summary>句號、驚嘆號、問號後換行（最後一句除外）。</summary>
    private static string Format(string text) => Regex.Replace(text.Trim(), @"([。！？])(?=.)", "$1\n");

    /// <summary>RFC 4180 CSV：支援引號、引號內的逗號與換行、"" 跳脫。</summary>
    private static List<string[]> ParseCsv(string content)
    {
        var rows = new List<string[]>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool quoted = false;
        content = content.TrimStart('﻿');
        for (int i = 0; i < content.Length; i++)
        {
            char c = content[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < content.Length && content[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else field.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { row.Add(field.ToString()); field.Clear(); }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < content.Length && content[i + 1] == '\n') i++;
                row.Add(field.ToString());
                field.Clear();
                rows.Add(row.ToArray());
                row.Clear();
            }
            else field.Append(c);
        }
        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row.ToArray());
        }
        return rows;
    }
}
