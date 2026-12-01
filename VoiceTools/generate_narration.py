"""依語音稿（VoiceScript_*.csv）用訓練好的旁白音色批次產生每一段語音，並用語音辨識自動檢查。

用 ForkSound 的可攜 Python 執行：
    "<ForkSound>/GPT-SoVITS/runtime/python.exe" -I VoiceTools/generate_narration.py --forksound <ForkSound> \
        --csv VoiceScript_2026-11-12.csv [--only P6_9,P1_0]

- 模型：GPT_weights_v2ProPlus／SoVITS_weights_v2ProPlus 裡最新的 narration 權重（train_narration.py 產生）
- 參考音：舊旁白裡語氣平穩、無英文的一段（預設 P4_1）＋兩段輔助參考音（v2Pro 系列會平均說話人特徵，音色較穩）
- 朗讀稿取 CSV 的「面板文字」欄（舊旁白也只唸內文、不唸標題），先套 narration_replacements.txt
- 每段產生後用 FunASR 聽寫，和朗讀稿比對（無聲調拼音相似度）；低於門檻就換隨機種子重產，保留最好的一版
輸出 <out>/<建議檔名>.mp3（32 kHz 單聲道）與 <out>/report.csv。
"""
import argparse
import csv
import os
import re
import subprocess
import sys
from difflib import SequenceMatcher
from pathlib import Path

for _s in (sys.stdout, sys.stderr):
    try:
        _s.reconfigure(encoding="utf-8", errors="replace")
    except Exception:  # noqa: BLE001
        pass

HERE = Path(__file__).resolve().parent


def latest(pattern_dir: Path, pattern: str) -> str:
    """輪數最大的權重（narration-e15.ckpt、narration_e8_s120.pth）；同一分鐘存的檔案不能靠修改時間排序。"""
    files = sorted(pattern_dir.glob(pattern), key=lambda p: int(re.search(r"e(\d+)", p.stem).group(1)))
    if not files:
        raise SystemExit(f"找不到模型：{pattern_dir}/{pattern}（先執行 train_narration.py）")
    return str(files[-1])


def load_replacements(path: Path):
    pairs = []
    for line in path.read_text(encoding="utf-8").splitlines():
        if line.strip() and not line.lstrip().startswith("#") and "=>" in line:
            a, b = line.split("=>", 1)
            pairs.append((a.strip(), b.strip()))
    return pairs


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--forksound", required=True)
    ap.add_argument("--csv", required=True)
    ap.add_argument("--out", default=None)
    ap.add_argument("--only", default="", help="只產生這些檔名（逗號分隔）")
    ap.add_argument("--ref", default="P4_1")
    ap.add_argument("--aux-refs", default="P6_11,P3_1")
    ap.add_argument("--temperature", type=float, default=0.7)
    ap.add_argument("--seed", type=int, default=1234)
    ap.add_argument("--tries", type=int, default=6)
    ap.add_argument("--accept", type=float, default=92.0, help="辨識相似度門檻（0-100）")
    ap.add_argument("--coverage", type=float, default=0.95, help="原稿音節被聽到的比例門檻（抓漏字）")
    ap.add_argument("--split", default="cut0", help="GPT-SoVITS 切句方式，cut0 = 不切")
    args = ap.parse_args()

    fork = Path(args.forksound).resolve()
    gsv = fork / "GPT-SoVITS"
    work = fork / "work_narration"
    out = Path(args.out).resolve() if args.out else fork / "outputs" / "narration"
    out.mkdir(parents=True, exist_ok=True)
    ffmpeg = str(gsv / "runtime" / "ffmpeg.exe")

    # 訓練清單裡的標註（簡體）就是參考音的逐字稿
    labels = {}
    for line in (work / "narration.list").read_text(encoding="utf-8").splitlines():
        parts = line.split("|")
        if len(parts) == 4:
            labels[Path(parts[0]).stem] = parts[3]
    ref_wav = str(work / "clips" / f"{args.ref}.wav")
    aux = [str(work / "clips" / f"{n}.wav") for n in args.aux_refs.split(",") if n]

    rows = []
    with open(args.csv, encoding="utf-8-sig") as f:
        for r in csv.DictReader(f):
            name = (r.get("建議檔名") or "").strip()
            text = (r.get("面板文字（朗讀稿）") or "").strip()
            if name and text and re.match(r"^P\d+_\d+", name):
                rows.append((name, text))
    if args.only:
        wanted = set(args.only.split(","))
        rows = [r for r in rows if r[0] in wanted]
    print(f"{len(rows)} 段要產生")

    sys.path.insert(0, str(gsv))
    sys.path.insert(0, str(fork / "forksound"))
    from tools.portable_runtime import activate
    activate(change_cwd=True)
    import numpy as np
    import soundfile as sf
    from opencc import OpenCC
    from rapidfuzz import fuzz
    from GPT_SoVITS.TTS_infer_pack.TTS import TTS, TTS_Config
    from prepare_dataset import make_normalizer
    from tools.asr.funasr_asr import create_model

    t2s = OpenCC("tw2s")
    norm, _ = make_normalizer()
    replacements = load_replacements(HERE / "narration_replacements.txt")
    gpt = latest(gsv / "GPT_weights_v2ProPlus", "narration-e*.ckpt")
    sovits = latest(gsv / "SoVITS_weights_v2ProPlus", "narration_e*.pth")
    print(f"GPT={gpt}\nSoVITS={sovits}\n參考音={args.ref}：{labels[args.ref]}")
    tts = TTS(TTS_Config({"custom": {
        "device": "cuda", "is_half": True, "version": "v2ProPlus",
        "t2s_weights_path": gpt, "vits_weights_path": sovits,
        "bert_base_path": "GPT_SoVITS/pretrained_models/chinese-roberta-wwm-ext-large",
        "cnhuhbert_base_path": "GPT_SoVITS/pretrained_models/chinese-hubert-base",
    }}))
    asr = create_model(language="zh", backend="paraformer")

    def speak(text, seed):
        req = {
            "text": text, "text_lang": "zh", "ref_audio_path": ref_wav, "prompt_text": labels[args.ref],
            "prompt_lang": "zh", "aux_ref_audio_paths": aux, "top_k": 15, "top_p": 1.0,
            # 整句一次合成（cut0）：預設 cut5 會在每個標點切段，「外層手套、」「以不滴水為原則」這類
            # 4～7 字的短片段容易被模型吞掉（2026-11-12 試產實測）；旁白每段都不長，不需要切
            "temperature": args.temperature, "text_split_method": args.split, "batch_size": 1,
            "split_bucket": False, "parallel_infer": True, "speed_factor": 1.0, "fragment_interval": 0.3,
            "seed": seed, "repetition_penalty": 1.35, "sample_steps": 32, "cfg_rate": 0.0,
        }
        chunks, sr = [], 32000
        for sr, audio in tts.run(req):
            chunks.append(audio)
        return sr, (np.concatenate(chunks) if len(chunks) > 1 else chunks[0])

    report = []
    for name, text in rows:
        spoken = text
        for a, b in replacements:
            spoken = spoken.replace(a, b)
        spoken_s = t2s.convert(spoken)
        # 比對時去掉英文字母（辨識對英文不可靠）
        target = norm(re.sub(r"[A-Za-z]", "", spoken_s))
        best = None
        for attempt in range(args.tries):
            seed = args.seed + attempt * 7919
            sr, audio = speak(spoken_s, seed)
            tmp_wav = out / f"_{name}_try.wav"
            sf.write(tmp_wav, audio, sr)
            heard = asr.generate(input=str(tmp_wav))[0]["text"]
            heard_key = norm(re.sub(r"[A-Za-z]", "", heard))
            score = fuzz.ratio(target, heard_key)
            # 漏字檢查：原稿音節有多少依序出現在聽寫結果裡（整體相似度對長句的漏字不敏感）
            matched = sum(b.size for b in SequenceMatcher(None, target, heard_key).get_matching_blocks())
            coverage = matched / max(1, len(target))
            good = score >= args.accept and coverage >= args.coverage
            rank = (good, coverage, score)
            if best is None or rank > best[0]:
                best = (rank, audio, sr, heard, seed)
            if good:
                break
        tmp_wav.unlink(missing_ok=True)
        (good, coverage, score), audio, sr, heard, seed = best
        wav = out / f"{name}.wav"
        sf.write(wav, audio, sr)
        mp3 = out / f"{name}.mp3"
        subprocess.run([ffmpeg, "-v", "error", "-y", "-i", str(wav), "-ac", "1", "-b:a", "96k", str(mp3)], check=True)
        wav.unlink()
        dur = len(audio) / sr
        flag = "" if good else "請試聽"
        print(f"{name:8s} {dur:5.1f}s 相似度 {score:5.1f} 涵蓋 {coverage:4.0%} 種子 {seed} {flag}\n"
              f"    稿：{spoken}\n    聽：{heard}", flush=True)
        report.append([name, f"{dur:.1f}", f"{score:.0f}", f"{coverage:.0%}", seed, flag, text, spoken, heard])

    with open(out / "report.csv", "w", encoding="utf-8-sig", newline="") as f:
        w = csv.writer(f)
        w.writerow(["檔名", "秒數", "辨識相似度", "音節涵蓋", "種子", "備註", "畫面文字", "朗讀稿（取代後）", "辨識結果"])
        w.writerows(report)
    print(f"\n輸出：{out}")


if __name__ == "__main__":
    main()
