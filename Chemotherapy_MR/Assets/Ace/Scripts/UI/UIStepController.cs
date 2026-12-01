using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UIStepController : MonoBehaviour
{
    [SerializeField] TextMeshProUGUI title;
    [SerializeField] TextMeshProUGUI content;

    [Header("提示圖片（呼叫端有給圖才顯示）")]
    [Tooltip("浮在對話框上方的圖片（例：洗手步驟的七步洗手法海報）。不參與排版，對話框大小、確認按鈕位置與觸控範圍都不變")]
    [SerializeField] Image illustration;
    [Tooltip("要定位與顯示／隱藏的圖片根物件（pivot 在底邊中央）。2026-11-18 起海報有自己的 Canvas（合成層），指向那個 Canvas；留空＝圖片本身")]
    [SerializeField] RectTransform illustrationRoot;
    [Tooltip("對話框卡片：圖片底邊貼齊它的頂邊（文字行數改變時對話框高度會變，所以每幀對齊）")]
    [SerializeField] RectTransform illustrationAnchor;
    [Tooltip("圖片與對話框的間距（畫布像素）")]
    [SerializeField] float illustrationGap = 12f;

    private Action _onConfirm;
    private readonly Vector3[] _corners = new Vector3[4];

    private RectTransform IllustrationRoot =>
        illustrationRoot != null ? illustrationRoot : illustration != null ? illustration.rectTransform : null;

    public void Init(string _title, string _content, Action onConfirm, Sprite image = null)
    {
        title.text   = _title;
        content.text = _content;
        _onConfirm   = onConfirm;
        if (illustration != null)
        {
            illustration.sprite = image;
            IllustrationRoot.gameObject.SetActive(image != null);
        }
    }

    public void Show() => gameObject.SetActive(true);
    public void Hide()
    {
        _onConfirm = null;
        gameObject.SetActive(false);
    }

    public void SetPosition(Vector3 pos) => transform.position = pos;

    /// <summary>Confirm 按鈕的 onClick 接這個。</summary>
    public void OnClickConfirm() => _onConfirm?.Invoke();

    private void LateUpdate()
    {
        var root = IllustrationRoot;
        if (root == null || illustrationAnchor == null || !root.gameObject.activeSelf) return;
        illustrationAnchor.GetWorldCorners(_corners);
        // 圖片根物件的 pivot 在底邊中央；用世界座標對齊，圖片在對話框的 Canvas 裡或自己一個 Canvas 都適用。
        // 間距是畫布像素，乘上圖片 Canvas 的縮放換成公尺（兩個 Canvas 都是 1 像素 = 1 mm）
        Vector3 top = (_corners[1] + _corners[2]) * 0.5f;
        root.position = top + root.up * (illustrationGap * root.lossyScale.y);
    }
}
