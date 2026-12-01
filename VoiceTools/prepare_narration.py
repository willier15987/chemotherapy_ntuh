"""把專案現有的旁白語音整理成 GPT-SoVITS 訓練集（2026-11-12 使用者要求：用目前語音的聲音產生新語音）。

用 ForkSound 的可攜 Python 執行（它有 FunASR、OpenCC、pypinyin、rapidfuzz）：
    "<ForkSound>/GPT-SoVITS/runtime/python.exe" -I VoiceTools/prepare_narration.py --forksound <ForkSound> \
        --clips Chemotherapy_MR/Assets/Ace/Audio --candidates candidates.txt

流程：
  1. 每段 mp3 轉成 wav，放到 <ForkSound>/work_narration/clips（原檔不動）
  2. FunASR paraformer 語音辨識（含標點）
  3. 對到候選原文（collect_candidate_texts.py 從舊場景、設計文件收集）：發音完全一致才用原文當標註，
     否則用辨識結果（相似度 90～95 的「原文」實測常和語音差幾個字，例如多了「吸水」「皆已」）
  4. 套用人工校正表（narration_label_fixes.tsv）：修辨識錯字，特別是聲調不同的（法帽→髮帽、一撒→溢灑）
  5. 含英文字母的段落排除：中文標註轉音素時英文字母會被丟掉，音檔和音素對不上（ForkSound 的既有決策）
輸出 <work>/narration.list（路徑相對 GPT-SoVITS 目錄）與 <work>/report.csv（人工校對用）。
"""
import argparse
import csv
import os
import re
import subprocess
import sys
from pathlib import Path

for _s in (sys.stdout, sys.stderr):
    try:
        _s.reconfigure(encoding="utf-8", errors="replace")
    except Exception:  # noqa: BLE001
        pass

PUNCT = "，。？！、；：,.?!;:…—「」『』（）()\"' \t"
LATIN = re.compile(r"[A-Za-z]")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--forksound", required=True)
    ap.add_argument("--clips", required=True)
    ap.add_argument("--candidates", required=True)
    ap.add_argument("--work", default=None)
    ap.add_argument("--speaker", default="narration")
    ap.add_argument("--accept", type=float, default=100.0)
    ap.add_argument("--fixes", default=str(Path(__file__).with_name("narration_label_fixes.tsv")))
    args = ap.parse_args()
    fixes = {}
    if args.fixes and Path(args.fixes).exists():
        for line in Path(args.fixes).read_text(encoding="utf-8").splitlines():
            if line.strip() and not line.startswith("#") and "\t" in line:
                name, text = line.split("\t", 1)
                fixes[name.strip()] = text.strip()

    fork = Path(args.forksound).resolve()
    gsv = fork / "GPT-SoVITS"
    work = Path(args.work).resolve() if args.work else fork / "work_narration"
    clips_out = work / "clips"
    clips_out.mkdir(parents=True, exist_ok=True)
    ffmpeg = gsv / "runtime" / "ffmpeg.exe"

    sources = sorted(Path(args.clips).glob("P*/P*_*.mp3"), key=lambda p: [int(x) for x in re.findall(r"\d+", p.stem)])
    wavs = []
    for src in sources:
        dst = clips_out / f"{src.stem}.wav"
        if not dst.exists():
            subprocess.run([str(ffmpeg), "-v", "error", "-y", "-i", str(src), "-ac", "1", str(dst)], check=True)
        wavs.append(dst)
    print(f"{len(wavs)} clips -> {clips_out}")

    sys.path.insert(0, str(gsv))
    sys.path.insert(0, str(fork / "forksound"))
    os.chdir(gsv)  # FunASR 用相對路徑找模型
    from prepare_dataset import build_spans, make_normalizer  # ForkSound 的對稿工具
    from rapidfuzz import fuzz
    import soundfile as sf
    from tools.asr.funasr_asr import create_model

    norm, t2s = make_normalizer()
    candidates = [l.strip() for l in Path(args.candidates).read_text(encoding="utf-8").splitlines() if l.strip()]
    spans = build_spans(candidates, norm, max_sentences=4)
    print(f"{len(candidates)} candidate sentences, {len(spans)} spans")

    model = create_model(language="zh", backend="paraformer")
    rows = []
    for w in wavs:
        asr = model.generate(input=str(w))[0]["text"]
        key = norm(asr)
        best, score = None, 0.0
        for sp in spans:
            if abs(len(sp.key) - len(key)) > max(3, 0.25 * len(key)):
                continue
            r = fuzz.ratio(key, sp.key)
            if r > score:
                best, score = sp, r
        label = best.text if best is not None and score >= args.accept else asr
        source = "原文" if label is not asr else "辨識"
        if w.stem in fixes:
            label, source = fixes[w.stem], "校正"
        english = bool(LATIN.search(label)) or bool(LATIN.search(asr))
        dur = sf.info(str(w)).duration
        rows.append(dict(name=w.stem, wav=w, dur=dur, asr=asr, match=best.text if best else "", score=score,
                         label=label, source=source, use=not english, note="含英文，排除" if english else ""))
        print(f"{w.stem:7s} {dur:5.1f}s {score:5.1f} [{source}] {label}{'  (排除：含英文)' if english else ''}")

    list_path = work / f"{args.speaker}.list"
    with open(list_path, "w", encoding="utf-8") as f:
        for r in rows:
            if r["use"]:
                rel = os.path.relpath(r["wav"], gsv).replace("\\", "/")
                f.write(f"{rel}|{args.speaker}|ZH|{t2s.convert(r['label'])}\n")
    with open(work / "report.csv", "w", encoding="utf-8-sig", newline="") as f:
        wr = csv.writer(f)
        wr.writerow(["段落", "秒數", "採用", "相似度", "標註來源", "標註", "辨識結果", "最接近的原文", "備註"])
        for r in rows:
            wr.writerow([r["name"], f"{r['dur']:.1f}", "Y" if r["use"] else "", f"{r['score']:.0f}", r["source"],
                         r["label"], r["asr"], r["match"], r["note"]])
    used = [r for r in rows if r["use"]]
    print(f"\n採用 {len(used)}/{len(rows)} 段，共 {sum(r['dur'] for r in used) / 60:.1f} 分鐘")
    print(f"訓練清單：{list_path}")


if __name__ == "__main__":
    main()
