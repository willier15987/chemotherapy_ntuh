"""依語音稿（VoiceScript_*.csv）用 Microsoft 台灣中文語音批次產生旁白，直接放進 Unity 專案。

    python -m pip install --user edge-tts
    python VoiceTools/generate_tts.py [--csv VoiceScript_2026-11-20.csv] [--only P6_9,P1_0] [--force]

產生後在 Unity 執行 Tools/Ace/Apply Voice Script Audio，把語音接回各步驟。

- 聲音：預設「曉臻」zh-TW-HsiaoChenNeural（2026-11-20 選定）。舊旁白來源不明；
  比對舊檔 P4_1、P4_2、P6_11，曉臻的語速和舊旁白幾乎一樣（曉雨慢約 2 成），「垃圾」本來就念台灣讀音 ㄌㄜˋ ㄙㄜˋ。
  GPT-SoVITS 自訓音色因大陸口音被否定（見 generate_narration.py）。
- 朗讀稿取 CSV「面板文字（朗讀稿）」欄（只唸內文、不唸標題，同舊旁白），先套 narration_replacements.txt（只影響發音）。
- 輸出 Chemotherapy_MR/Assets/Ace/Audio/Narration/<建議檔名>.mp3（24 kHz 單聲道）。同名覆蓋，Unity 裡的參照不變；
  舊旁白在 Audio/P1～P6，不動。
- 只重產朗讀內容、聲音或語速有變的段落（紀錄在 VoiceTools/tts_cache.json）；--force 全部重產。
- 文字會送到 Microsoft 的線上語音服務（Edge 朗讀）產生；內容只有教學步驟提示。
"""
import argparse
import asyncio
import csv
import json
import re
import sys
from pathlib import Path

import edge_tts

for _s in (sys.stdout, sys.stderr):
    try:
        _s.reconfigure(encoding="utf-8", errors="replace")
    except Exception:  # noqa: BLE001
        pass

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
OUT = ROOT / "Chemotherapy_MR" / "Assets" / "Ace" / "Audio" / "Narration"
CACHE = HERE / "tts_cache.json"
FILE_NAME = re.compile(r"^P\d+_\d+(?:_[LP])?$")
BITRATE = 48000  # edge-tts 輸出 audio-24khz-48kbitrate-mono-mp3，用檔案大小估長度


def load_replacements(path: Path):
    pairs = []
    for line in path.read_text(encoding="utf-8").splitlines():
        if line.strip() and not line.lstrip().startswith("#") and "=>" in line:
            a, b = line.split("=>", 1)
            pairs.append((a.strip(), b.strip()))
    return pairs


def read_script(path: Path):
    """[(建議檔名, 面板文字)]，到「附錄」列為止。"""
    rows = list(csv.reader(path.open(encoding="utf-8-sig")))
    head = rows[0]
    col_name, col_text = head.index("建議檔名"), head.index("面板文字（朗讀稿）")
    items = []
    for r in rows[1:]:
        if r and r[0].strip() == "附錄":
            break
        if len(r) > max(col_name, col_text) and FILE_NAME.match(r[col_name].strip()) and r[col_text].strip():
            items.append((r[col_name].strip(), r[col_text].strip()))
    return items


async def synthesize(text: str, voice: str, rate: str, target: Path, tries: int = 4):
    tmp = target.with_suffix(".tmp")
    for attempt in range(1, tries + 1):
        try:
            await edge_tts.Communicate(text, voice, rate=rate).save(str(tmp))
            if tmp.stat().st_size > 0:
                tmp.replace(target)  # 寫完才覆蓋，失敗時保留原檔
                return
        except Exception as e:  # noqa: BLE001  網路偶發失敗（NoAudioReceived、連線中斷）就重試
            if attempt == tries:
                tmp.unlink(missing_ok=True)
                raise RuntimeError(f"{target.name} 產生失敗：{e}") from e
        await asyncio.sleep(2 * attempt)


async def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--csv", default=None, help="預設：專案根目錄最新的 VoiceScript_*.csv")
    ap.add_argument("--voice", default="zh-TW-HsiaoChenNeural")
    ap.add_argument("--rate", default="+0%", help="語速，例如 -5%%、+10%%")
    ap.add_argument("--only", default="", help="只產生這些檔名（逗號分隔）")
    ap.add_argument("--force", action="store_true", help="內容沒變也重產")
    ap.add_argument("--out", default=str(OUT))
    args = ap.parse_args()

    csv_path = Path(args.csv) if args.csv else max(ROOT.glob("VoiceScript_*.csv"), key=lambda p: p.name)
    out = Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    replacements = load_replacements(HERE / "narration_replacements.txt")
    cache = json.loads(CACHE.read_text(encoding="utf-8")) if CACHE.exists() else {}
    only = {s.strip() for s in args.only.split(",") if s.strip()}

    items = read_script(csv_path)
    made, kept = [], []
    for name, text in items:
        if only and name not in only:
            continue
        spoken = text
        for a, b in replacements:
            spoken = spoken.replace(a, b)
        target = out / f"{name}.mp3"
        entry = {"voice": args.voice, "rate": args.rate, "text": spoken}
        if not args.force and target.exists() and cache.get(name) == entry:
            kept.append(name)
            continue
        await synthesize(spoken, args.voice, args.rate, target)
        cache[name] = entry
        CACHE.write_text(json.dumps(cache, ensure_ascii=False, indent=1), encoding="utf-8")
        made.append(name)
        print(f"{name}  {target.stat().st_size * 8 / BITRATE:4.1f} 秒  {spoken}")

    names = {n for n, _ in items}
    extra = sorted(p.stem for p in out.glob("*.mp3") if p.stem not in names)
    print(f"\n{csv_path.name}：產生 {len(made)} 段、沒變略過 {len(kept)} 段，聲音 {args.voice}，語速 {args.rate}")
    if extra:
        print("語音稿已沒有、但資料夾還在的檔案（未刪除）：" + "、".join(extra))
    print("接著在 Unity 執行 Tools/Ace/Apply Voice Script Audio 接回各步驟。")


if __name__ == "__main__":
    asyncio.run(main())
