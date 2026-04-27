import argparse
import sys
from pathlib import Path

try:
    from moviepy.editor import VideoFileClip
except ImportError:
    try:
        from moviepy import VideoFileClip
    except ImportError as e:
        print(f"錯誤：找不到必要的套件。詳細錯誤: {e}")
        print("請先執行安裝指令: pip install moviepy")
        sys.exit(1)

try:
    import whisper
    import torch
    import os
    try:
        import imageio_ffmpeg
        os.environ["PATH"] += os.pathsep + os.path.dirname(imageio_ffmpeg.get_ffmpeg_exe())
    except ImportError:
        pass
    WHISPER_AVAILABLE = True
except ImportError:
    WHISPER_AVAILABLE = False

def extract_audio(video_path: str, output_path: str = None, transcribe: bool = False) -> None:
    """
    從影片中擷取音訊並存檔，可選將音訊轉換為文字。
    
    :param video_path: 來源影片的路徑
    :param output_path: 輸出音訊的路徑 (可選)
    :param transcribe: 是否將音訊轉譯為文字
    """
    video_file = Path(video_path)
    
    if not video_file.exists():
        print(f"❌ 錯誤：找不到來源影片檔案 '{video_path}'")
        sys.exit(1)
        
    if output_path:
        out_file = Path(output_path)
    else:
        # 若未指定，預設儲存為 .mp3，檔名與原始影片相同
        out_file = video_file.with_suffix('.mp3')
        
    print(f"🎬 正在讀取影片：{video_file.name} ...")
    
    try:
        video = VideoFileClip(str(video_file))
        audio = video.audio
        
        if audio is None:
            print("⚠️ 警告：此影片沒有音訊軌道。")
            video.close()
            return
            
        print(f"🎵 正在將音訊匯出至：{out_file} ...")
        # 寫入音訊檔案
        audio.write_audiofile(str(out_file), logger=None)
        
        # 釋放資源以避免記憶體洩漏
        audio.close()
        video.close()
        
        print(f"✅ 語音擷取完成！檔案已儲存於：{out_file.absolute()}")
        
        if transcribe:
            if not WHISPER_AVAILABLE:
                print("❌ 錯誤：找不到 whisper 或 torch 套件以進行語音轉譯。")
                print("請先執行安裝指令: pip install -U openai-whisper")
                return
            
            txt_output = out_file.with_suffix('.txt')
            print(f"🔄 正在載入語音辨識模型 (這可能需要一點時間)...")
            
            # 避免在純 CPU 環境使用 fp16 造成警告
            use_fp16 = torch.cuda.is_available()
            model = whisper.load_model("base")
            
            print(f"📝 正在轉譯音訊至文字...")
            result = model.transcribe(str(out_file), fp16=use_fp16)
            
            with open(txt_output, "w", encoding="utf-8") as f:
                f.write(result["text"])
            
            print(f"✅ 轉譯完成！文字檔案已儲存於：{txt_output.absolute()}")
            
    except Exception as e:
        print(f"❌ 擷取過程中發生未知的錯誤：{e}")

def main():
    parser = argparse.ArgumentParser(
        description="影片語音擷取工具 - 可以輕鬆將影片 (MP4, MKV 等) 中的音訊抽出並儲存為 MP3。",
        formatter_class=argparse.RawTextHelpFormatter
    )
    parser.add_argument(
        "video_path", 
        help="要擷取的影片檔案路徑 (例如: input.mp4)"
    )
    parser.add_argument(
        "-o", "--output", 
        help="指定輸出的音訊檔案路徑。\n若不指定，預設會與原始影片同名並改為 .mp3 (例如: input.mp3)", 
        default=None
    )
    parser.add_argument(
        "-t", "--transcribe",
        help="是否將抽取的音訊轉為文字檔 (.txt)",
        action="store_true"
    )
    
    args = parser.parse_args()
    extract_audio(args.video_path, args.output, transcribe=args.transcribe)

if __name__ == "__main__":
    main()
