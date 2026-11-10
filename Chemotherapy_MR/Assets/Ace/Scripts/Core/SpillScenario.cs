namespace Ace.Tutorial
{
    /// <summary>學員開課前選擇的溢灑類型，決定 Phase3 只做液體或粉末的處理步驟。</summary>
    public enum SpillScenario
    {
        Liquid,
        Powder
    }

    public static class SpillScenarioText
    {
        public static string ToChinese(this SpillScenario s) => s == SpillScenario.Liquid ? "液體溢灑" : "粉末溢灑";
    }
}
