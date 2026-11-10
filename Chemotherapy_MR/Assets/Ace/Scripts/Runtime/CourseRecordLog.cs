using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 學員使用紀錄：每次開課、完成、中斷各追加一列到 CSV。
    /// 檔案在 Application.persistentDataPath/CourseRecords.csv
    /// （Quest：/sdcard/Android/data/&lt;套件名稱&gt;/files/CourseRecords.csv，可用 adb pull 或接電腦取出）。
    /// 同一次練習的各列以「學號 + 開始時間」對應；檔案為 UTF-8 BOM，Excel 直接開啟中文不會亂碼。
    /// </summary>
    public static class CourseRecordLog
    {
        public const string Started = "開始";
        public const string Completed = "完成";
        public const string Restarted = "中斷（重新開始）";
        public const string Quit = "中斷（關閉程式）";

        private const string FileName = "CourseRecords.csv";
        private const string Header = "學號,溢灑類型,事件,事件時間,開始時間,用時（秒）";

        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static void Append(string studentId, SpillScenario scenario, string evt, DateTime startTime, float elapsedSeconds)
        {
            string line = string.Join(",",
                studentId,
                scenario.ToChinese(),
                evt,
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                startTime.ToString("yyyy-MM-dd HH:mm:ss"),
                Mathf.RoundToInt(elapsedSeconds).ToString()) + "\n";

            try
            {
                string path = FilePath;
                if (!File.Exists(path))
                    File.WriteAllText(path, Header + "\n", new UTF8Encoding(true));
                File.AppendAllText(path, line, new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                // 寫檔失敗不能中斷教學流程
                Debug.LogWarning($"[CourseRecordLog] 無法寫入使用紀錄：{e.Message}");
            }
        }
    }
}
