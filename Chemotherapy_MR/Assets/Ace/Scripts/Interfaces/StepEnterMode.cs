namespace Ace.Tutorial
{
    public enum StepEnterMode
    {
        Normal   = 0, // 正常往下一步進入
        Previous = 1, // 按上一個步驟回來
        Restart  = 2, // 整個教案重來後進入
        Jump     = 3, // Debug 或指定跳步驟
        Restored = 1  // 舊版相容（= Previous）
    }
}
