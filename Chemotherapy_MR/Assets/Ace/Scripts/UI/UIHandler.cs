using Ace.Tutorial;
using System;
using System.Collections.Generic;
using UnityEngine;

public class UIHandler : MonoBehaviour, IStepHandler
{
    [SerializeField] private UIStepController uiTip;

    [Header("Tip 文字（留空則沿用 StepController 面板文字）")]
    [SerializeField] private string tipTitle;
    [SerializeField, TextArea] private string tipContent;
    [Header("場景面板定位")]
    [SerializeField] Transform uiPosition;
    [Tooltip("保持面板位於 uiPosition，朝向目前使用者；取消勾選則沿用定位物件的旋轉")]
    [SerializeField] private bool faceUser = true;
    [Tooltip("使用 CenterEyeAnchor；未指定時以 MainCamera 作為備援")]
    [SerializeField] private Transform viewer;
    [Tooltip("此確認步驟會改變的物件，納入上一步與重新開始快照")]
    [SerializeField] private GameObject[] trackedObjects = Array.Empty<GameObject>();

    public event Action OnComplete;
    private bool _showing;

    public IEnumerable<GameObject> GetTrackedObjects()
    {
        foreach (var item in trackedObjects)
            if (item != null) yield return item;
    }

    public void ResetState(StepEnterMode mode)
    {
        _showing = false;
        uiTip?.Hide();
    }

    public void OnStepEnter(StepEnterMode mode)
    {
        if (uiTip == null) return;
        uiTip.Init(tipTitle, tipContent, () => OnComplete?.Invoke());
        if (uiPosition != null)
            uiTip.transform.SetPositionAndRotation(uiPosition.position, uiPosition.rotation);
        if (viewer == null && Camera.main != null) viewer = Camera.main.transform;
        _showing = true;
        UpdateFacing();
        uiTip.Show();
    }

    public void OnStepExit()
    {
        _showing = false;
        uiTip?.Hide();
    }

    private void LateUpdate()
    {
        if (_showing) UpdateFacing();
    }

    private void UpdateFacing()
    {
        if (!faceUser || viewer == null || uiTip == null) return;
        // Canvas 正面朝本地 -Z，因此 +Z 必須由使用者指向面板。
        Vector3 forward = uiTip.transform.position - viewer.position;
        if (forward.sqrMagnitude < 0.0001f) return;
        Vector3 up = Mathf.Abs(Vector3.Dot(forward.normalized, Vector3.up)) > 0.99f
            ? Vector3.forward : Vector3.up;
        uiTip.transform.rotation = Quaternion.LookRotation(forward, up);
    }

    public void RequestComplete() { }
}
