"""比對語音稿（新文字）和舊旁白實際唸的內容，列出哪些舊語音可以沿用、哪些要重新製作。

舊旁白內容來自 prepare_narration.py 的 report.csv（語音辨識＋人工校正）。比對用無聲調拼音（同音字不算不同）。
用 ForkSound 的可攜 Python 執行（需要 pypinyin、rapidfuzz、OpenCC、cn2an）：
    "<ForkSound>/GPT-SoVITS/runtime/python.exe" -I VoiceTools/compare_old_narration.py --forksound <ForkSound> \
        --csv VoiceScript_2026-11-12.csv [--write]

--write：把結果寫回 CSV 的「處理」欄（放在「建議檔名」後面），並以 CSV 為準重新產生同名 .md。
--md-only：不比對、不改 CSV，只依 CSV 重新產生 .md（2026-11-16 使用者決定語音全部重製，CSV 已拿掉「處理」欄）。
語音稿以 CSV 為準（使用者會直接編輯 CSV），.md 只是方便閱讀的版本。
"""
import argparse
import csv
import re
import sys
from pathlib import Path

for _s in (sys.stdout, sys.stderr):
    try:
        _s.reconfigure(encoding="utf-8", errors="replace")
    except Exception:  # noqa: BLE001
        pass

COLUMNS = ["序", "階段", "步驟物件", "情境", "建議檔名", "處理", "目前語音", "標題", "面板文字（朗讀稿）", "備註"]
APPENDIX_LABELS = {"warningMessage": "離開警戒區（鞋套脫除前）", "entryWarningMessage": "PPE 未完成就進入",
                   "exitRequiredMessage": "鞋套脫除後仍在線內", "orderWarningMessage": "穿戴順序錯誤",
                   "completionTitle": "課程完成頁標題", "completionBody": "課程完成頁內文"}


def read_rows(path: Path):
    rows = list(csv.reader(path.open(encoding="utf-8-sig")))
    head = rows[0]
    col = {}
    for i, name in enumerate(head):
        col.setdefault(name, i)   # 欄名重複時取第一個
    steps, appendix = [], []
    in_appendix = False
    for r in rows[1:]:
        if r and r[0] == "附錄":
            in_appendix = True
            continue
        if not any(c.strip() for c in r):
            continue
        get = lambda name: r[col[name]] if name in col and col[name] < len(r) else ""  # noqa: E731
        if in_appendix:
            # 附錄列：類型、物件在「階段」「步驟物件」欄，欄位名稱在「標題」欄
            appendix.append(dict(kind=get("階段"), obj=get("步驟物件"), prop=get("標題"), text=get("面板文字（朗讀稿）")))
        else:
            steps.append({name: get(name) for name in COLUMNS})
    return steps, appendix


def status(best, score, name):
    # P4_5：只差在辨識把「西西」聽成「c西」，內容相同
    if score >= 99.5 or name == "P4_5" and score >= 95:
        return f"沿用舊檔 {best}"
    if score >= 85:
        return f"舊檔 {best} 只差幾個字（改畫面文字即可沿用，或重新製作）"
    return "重新製作"


def write_md(path: Path, steps, appendix):
    has_status = any(s["處理"] for s in steps)
    md = ["# 語音稿：各步驟 UI 提示文字", "",
          "- 以同名 CSV 為準（可直接用 Excel／編輯器修改），這份 .md 由 `VoiceTools/compare_old_narration.py` 從 CSV 產生，方便閱讀。",
          "- 改完 CSV 後在 Unity 執行 `Tools/Ace/Apply Voice Script Texts`，畫面上的步驟文字就會和語音稿一致。",
          "- 建議檔名依步驟順序編號：`P階段_步驟序號`，從 0 起算；液體／粉末兩種說法分別加 `_L`／`_P`。",
          ("- 處理標記（和舊語音實際唸的內容比對）：✅ 舊檔內容相同可沿用（接回時改檔名即可）、🟡 舊檔只差幾個字、🔴 需重新製作。"
           if has_status else "- 語音由 `VoiceTools/generate_tts.py` 以 Microsoft 台灣女聲「曉臻」產生到 `Assets/Ace/Audio/Narration/`，"
                              "再用 `Tools/Ace/Apply Voice Script Audio` 接回各步驟（2026-11-20）；「目前語音」欄是場景現在接的檔案。舊旁白留在 `Audio/P1～P6`。"),
          f"- 共 {len(steps)} 段：液體流程走「共用＋液體」，粉末流程走「共用＋粉末＋粉末限定」。", ""]
    current = None
    for s in steps:
        if s["階段"] != current:
            current = s["階段"]
            md += [f"## {current}", ""]
        scen = "" if s["情境"] == "共用" else f"〔{s['情境']}〕"
        sub = f"`{s['步驟物件']}`" + (f"，目前 {s['目前語音']}" if s["目前語音"] else "")
        md += [f"**{s['建議檔名']}**{scen}　{s['標題']}　<sub>{sub}</sub>", ""]
        if has_status:
            mark = "✅" if s["處理"].startswith("沿用") else ("🟡" if "只差" in s["處理"] else "🔴")
            md += [f"{mark} **{s['處理']}**", ""]
        md.append(f"> {s['面板文字（朗讀稿）']}")
        for note in [n for n in s["備註"].split("；") if n]:
            md.append(f"> ⚠ {note}")
        md.append("")
    md += ["## 附錄：其他會跳出的提示（目前搭配嗶聲，沒有語音）", ""]
    for a in appendix:
        if a["prop"] in APPENDIX_LABELS:
            md += [f"**{APPENDIX_LABELS[a['prop']]}**　<sub>`{a['kind']}.{a['prop']}`</sub>", "", f"> {a['text']}", ""]
    md += ["## 朗讀注意", "",
           "- 只唸內文、不唸標題。產生語音前會先套 `VoiceTools/narration_replacements.txt`（只影響發音、不改畫面文字）：",
           "  「→」唸成「、」，「500c.c」唸「五百西西」，「2%」唸「百分之二」，「N95」唸「N 九五」，「PPE」逐字母唸。",
           "- 改了 CSV 的面板文字後：重跑 `python VoiceTools/generate_tts.py`（只重產有改的段落），再執行 `Apply Voice Script Texts` 與 `Apply Voice Script Audio`。", ""]
    path.write_text("\n".join(md), encoding="utf-8")


def write_csv(path: Path, steps, appendix):
    with path.open("w", encoding="utf-8-sig", newline="") as f:
        w = csv.writer(f)
        w.writerow(COLUMNS)
        for s in steps:
            w.writerow([s[c] for c in COLUMNS])
        w.writerow([""] * len(COLUMNS))
        w.writerow(["附錄"] + [""] * (len(COLUMNS) - 1))
        for a in appendix:
            row = [""] * len(COLUMNS)
            row[COLUMNS.index("階段")] = a["kind"]
            row[COLUMNS.index("步驟物件")] = a["obj"]
            row[COLUMNS.index("標題")] = a["prop"]
            row[COLUMNS.index("面板文字（朗讀稿）")] = a["text"]
            w.writerow(row)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--forksound", required=True)
    ap.add_argument("--csv", required=True)
    ap.add_argument("--write", action="store_true")
    ap.add_argument("--md-only", action="store_true")
    args = ap.parse_args()
    if args.md_only:
        steps, appendix = read_rows(Path(args.csv))
        write_md(Path(args.csv).with_suffix(".md"), steps, appendix)
        print(f"已依 {Path(args.csv).name} 重新產生 .md（{len(steps)} 段）")
        return
    fork = Path(args.forksound).resolve()
    sys.path.insert(0, str(fork / "forksound"))
    from prepare_dataset import make_normalizer
    from rapidfuzz import fuzz

    norm, _ = make_normalizer()

    def key(text):
        text = text.replace("N95", "N九五").replace("n九五", "N九五").replace("500c.c", "五百西西").replace("2%", "百分之二")
        return norm(re.sub(r"[A-Za-z]", "", text))

    old = {}
    with open(fork / "work_narration" / "report.csv", encoding="utf-8-sig") as f:
        for r in csv.DictReader(f):
            # 有採用的用校正後的標註；排除的（含英文）用辨識結果
            old[r["段落"]] = r["標註"] if r["採用"] == "Y" else r["辨識結果"]

    csv_path = Path(args.csv)
    steps, appendix = read_rows(csv_path)
    print("建議檔名\t最像的舊檔\t相似度\t處理\t新文字\t舊語音內容")
    for s in steps:
        k = key(s["面板文字（朗讀稿）"])
        best, score = "", 0.0
        for clip, said in old.items():
            sc = fuzz.ratio(k, key(said))
            if sc > score:
                best, score = clip, sc
        s["處理"] = status(best, score, s["建議檔名"])
        print(f"{s['建議檔名']}\t{best}\t{score:.0f}\t{s['處理']}\t{s['面板文字（朗讀稿）']}\t{old.get(best, '')}")

    if args.write:
        write_csv(csv_path, steps, appendix)
        write_md(csv_path.with_suffix(".md"), steps, appendix)
        counts = {}
        for s in steps:
            tag = s["處理"].split(" ")[0] if not s["處理"].startswith("舊檔") else "只差幾字"
            counts[tag] = counts.get(tag, 0) + 1
        print(f"\n已寫回 {csv_path.name} 與 .md：{counts}")


if __name__ == "__main__":
    main()
