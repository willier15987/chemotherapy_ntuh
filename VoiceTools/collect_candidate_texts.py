"""收集「舊語音可能唸的文字」當候選逐字稿：Unity 場景裡所有中文字串＋設計文件／SOP 的句子。

舊語音（Assets/Ace/Audio/P1～P6）是照較早版本的步驟文字錄的，和現在的文字不完全一樣；
prepare_narration.py 會把語音辨識結果對到這些候選句，對上就用原文當訓練標註（避免辨識錯字）。

用法：python VoiceTools/collect_candidate_texts.py 輸出檔.txt 場景或文字檔...
"""
import codecs
import re
import sys
from pathlib import Path

CJK = re.compile(r"[一-鿿]")
KEY = re.compile(r"^(\s*)([A-Za-z_][\w]*): (.*)$")


def unity_strings(text: str):
    lines = text.splitlines()
    i = 0
    while i < len(lines):
        m = KEY.match(lines[i])
        i += 1
        if not m:
            continue
        value = m.group(3)
        if value.startswith('"'):
            body = value[1:]
            # 多行的雙引號字串：直到出現未跳脫的結尾引號
            while not re.search(r'(?<!\\)(\\\\)*"$', body) and i < len(lines):
                nxt = lines[i].strip()
                i += 1
                body += ("\\n" if nxt == "" else " " + nxt)
            body = body[:-1] if body.endswith('"') else body
            try:
                value = codecs.decode(body.replace("\\\n", ""), "unicode_escape")
            except Exception:  # noqa: BLE001
                continue
        if CJK.search(value):
            yield value


def sentences(text: str):
    for part in re.split(r"[\n。！？!?]+", text):
        part = re.sub(r"\s+", " ", part).strip(" -*#>|：:")
        if len(CJK.findall(part)) >= 3:
            yield part


def main():
    out = Path(sys.argv[1])
    seen, result = set(), []
    for src in sys.argv[2:]:
        p = Path(src)
        text = p.read_text(encoding="utf-8", errors="replace")
        chunks = unity_strings(text) if p.suffix == ".unity" else [text]
        for chunk in chunks:
            for s in sentences(chunk):
                if s not in seen:
                    seen.add(s)
                    result.append(s)
    out.write_text("\n".join(result) + "\n", encoding="utf-8")
    print(f"{len(result)} candidate sentences -> {out}")


if __name__ == "__main__":
    main()
