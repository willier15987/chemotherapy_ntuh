"""用 prepare_narration.py 產生的清單訓練 GPT-SoVITS 音色（不開網頁介面，依序執行介面背後同樣的步驟）。

用 ForkSound 的可攜 Python 執行：
    "<ForkSound>/GPT-SoVITS/runtime/python.exe" -I VoiceTools/train_narration.py --forksound <ForkSound>

步驟與參數對照 GPT-SoVITS webui.py（ForkSound 使用步驟.md 的「訓練集格式化一鍵三連」＋「1B 微調訓練」預設值）：
  1A 文字→音素＋BERT 特徵（1-get-text.py）
  1B 音訊→HuBERT 特徵、32 kHz 音檔（2-get-hubert-wav32k.py），v2Pro 系列再加說話人特徵（2-get-sv.py）
  1C 語意 token（3-get-semantic.py）
  SoVITS 微調（s2_train.py，v2ProPlus 預設 8 輪、每 4 輪存）→ SoVITS_weights_v2ProPlus/
  GPT 微調（s1_train.py，預設 15 輪、每 5 輪存）→ GPT_weights_v2ProPlus/
"""
import argparse
import json
import os
import shutil
import subprocess
import sys
from pathlib import Path

import yaml

for _s in (sys.stdout, sys.stderr):
    try:
        _s.reconfigure(encoding="utf-8", errors="replace")
    except Exception:  # noqa: BLE001
        pass

PRETRAINED = {
    "bert": "GPT_SoVITS/pretrained_models/chinese-roberta-wwm-ext-large",
    "hubert": "GPT_SoVITS/pretrained_models/chinese-hubert-base",
    "sv": "GPT_SoVITS/pretrained_models/sv/pretrained_eres2netv2w24s4ep4.ckpt",
    "s2G": "GPT_SoVITS/pretrained_models/v2Pro/s2Gv2ProPlus.pth",
    "s2D": "GPT_SoVITS/pretrained_models/v2Pro/s2Dv2ProPlus.pth",
    "s1": "GPT_SoVITS/pretrained_models/s1v3.ckpt",
}


def run(python, script, env, args=()):
    print(f"\n=== {script} {' '.join(args)}", flush=True)
    subprocess.run([python, "-s", script, *args], env=env, check=True)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--forksound", required=True)
    ap.add_argument("--exp", default="narration")
    ap.add_argument("--list", default=None, help="訓練清單（預設 <ForkSound>/work_narration/<exp>.list）")
    ap.add_argument("--sovits-epochs", type=int, default=8)
    ap.add_argument("--gpt-epochs", type=int, default=15)
    ap.add_argument("--batch", type=int, default=8, help="16 GB 顯卡的介面預設值")
    ap.add_argument("--skip-prepare", action="store_true")
    args = ap.parse_args()

    fork = Path(args.forksound).resolve()
    gsv = fork / "GPT-SoVITS"
    python = str(gsv / "runtime" / "python.exe")
    inp_text = str(Path(args.list).resolve() if args.list else fork / "work_narration" / f"{args.exp}.list")
    version = "v2ProPlus"
    os.chdir(gsv)
    opt_dir = f"logs/{args.exp}"
    tmp = gsv / "TEMP"
    tmp.mkdir(exist_ok=True)
    for d in (opt_dir, "SoVITS_weights_v2ProPlus", "GPT_weights_v2ProPlus"):
        os.makedirs(d, exist_ok=True)

    # 網頁介面啟動時會在 runtime 的 site-packages 寫 users.pth 讓子程序找到模組；這裡不改 runtime，改用 PYTHONPATH
    # 帶同樣的路徑（子程序用 -s 執行，PYTHONPATH 有效）。PATH／NLTK_DATA 同 tools/portable_runtime.activate()
    module_dirs = [gsv, gsv / "GPT_SoVITS" / "BigVGAN", gsv / "tools", gsv / "tools" / "asr", gsv / "GPT_SoVITS",
                   gsv / "tools" / "uvr5"]
    env = dict(os.environ, PYTHONPATH=os.pathsep.join(map(str, module_dirs)),
               PATH=str(gsv / "runtime") + os.pathsep + os.environ.get("PATH", ""),
               NLTK_DATA=str(gsv / "runtime" / "nltk_data"),
               version=version, is_half="True", _CUDA_VISIBLE_DEVICES="0", PYTHONIOENCODING="utf-8",
               TEMP=str(tmp), inp_text=inp_text, inp_wav_dir="", exp_name=args.exp, opt_dir=opt_dir,
               i_part="0", all_parts="1", bert_pretrained_dir=PRETRAINED["bert"],
               cnhubert_base_dir=PRETRAINED["hubert"], sv_path=PRETRAINED["sv"],
               pretrained_s2G=PRETRAINED["s2G"], s2config_path=f"GPT_SoVITS/configs/s2{version}.json")

    if not args.skip_prepare:
        # 重新整理：清掉上次的特徵，避免舊清單殘留
        for name in ("2-name2text.txt", "6-name2semantic.tsv", "3-bert", "4-cnhubert", "5-wav32k", "7-sv_cn"):
            p = Path(opt_dir) / name
            if p.is_dir():
                shutil.rmtree(p)
            elif p.exists():
                p.unlink()
        run(python, "GPT_SoVITS/prepare_datasets/1-get-text.py", env)
        part = Path(opt_dir) / "2-name2text-0.txt"
        lines = part.read_text(encoding="utf-8").strip("\n").split("\n")
        (Path(opt_dir) / "2-name2text.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
        part.unlink()
        print(f"1A done: {len(lines)} lines")
        run(python, "GPT_SoVITS/prepare_datasets/2-get-hubert-wav32k.py", env)
        run(python, "GPT_SoVITS/prepare_datasets/2-get-sv.py", env)
        run(python, "GPT_SoVITS/prepare_datasets/3-get-semantic.py", env)
        part = Path(opt_dir) / "6-name2semantic-0.tsv"
        rows = part.read_text(encoding="utf-8").strip("\n").split("\n")
        (Path(opt_dir) / "6-name2semantic.tsv").write_text("\n".join(["item_name\tsemantic_audio"] + rows) + "\n",
                                                           encoding="utf-8")
        part.unlink()
        print(f"1C done: {len(rows)} items")

    # SoVITS
    data = json.loads(Path(f"GPT_SoVITS/configs/s2{version}.json").read_text())
    data["train"].update(batch_size=args.batch, epochs=args.sovits_epochs, text_low_lr_rate=0.4,
                         pretrained_s2G=PRETRAINED["s2G"], pretrained_s2D=PRETRAINED["s2D"], if_save_latest=True,
                         if_save_every_weights=True, save_every_epoch=4, gpu_numbers="0", grad_ckpt=False,
                         lora_rank="32")
    data["model"]["version"] = version
    data["data"]["exp_dir"] = data["s2_ckpt_dir"] = opt_dir
    data["save_weight_dir"] = "SoVITS_weights_v2ProPlus"
    data["name"] = args.exp
    data["version"] = version
    os.makedirs(f"{opt_dir}/logs_s2_{version}", exist_ok=True)
    s2_config = tmp / "tmp_s2_narration.json"
    s2_config.write_text(json.dumps(data))
    run(python, "GPT_SoVITS/s2_train.py", env, ["--config", str(s2_config)])

    # GPT
    data = yaml.load(Path("GPT_SoVITS/configs/s1longer-v2.yaml").read_text(), Loader=yaml.FullLoader)
    data["train"].update(batch_size=args.batch, epochs=args.gpt_epochs, save_every_n_epoch=5,
                         if_save_every_weights=True, if_save_latest=True, if_dpo=False,
                         half_weights_save_dir="GPT_weights_v2ProPlus", exp_name=args.exp)
    data["pretrained_s1"] = PRETRAINED["s1"]
    data["train_semantic_path"] = f"{opt_dir}/6-name2semantic.tsv"
    data["train_phoneme_path"] = f"{opt_dir}/2-name2text.txt"
    data["output_dir"] = f"{opt_dir}/logs_s1_{version}"
    os.makedirs(f"{opt_dir}/logs_s1", exist_ok=True)
    s1_config = tmp / "tmp_s1_narration.yaml"
    s1_config.write_text(yaml.dump(data, default_flow_style=False))
    run(python, "GPT_SoVITS/s1_train.py", dict(env, hz="25hz"), ["--config_file", str(s1_config)])

    print("\n訓練完成：")
    for d in ("SoVITS_weights_v2ProPlus", "GPT_weights_v2ProPlus"):
        for f in sorted(Path(d).glob(f"{args.exp}*")):
            print(f"  {d}/{f.name}")


if __name__ == "__main__":
    main()
