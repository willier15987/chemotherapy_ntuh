using System;
using TMPro;
using UnityEngine;

public class UIStepController : MonoBehaviour
{
    [SerializeField] TextMeshProUGUI title;
    [SerializeField] TextMeshProUGUI content;

    private Action _onConfirm;

    public void Init(string _title, string _content, Action onConfirm)
    {
        title.text   = _title;
        content.text = _content;
        _onConfirm   = onConfirm;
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
}
