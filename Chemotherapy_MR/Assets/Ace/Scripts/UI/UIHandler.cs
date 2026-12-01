using Ace.Tutorial;
using Oculus.Interaction;
using System;
using System.Collections.Generic;
using UnityEngine;

public class UIHandler : MonoBehaviour, IStepHandler, IStepGuide
{
    /// <summary>確認面板跳在房間別處（垃圾桶、洗手台旁）：方向箭頭指向它，不加標記。</summary>
    public void CollectGuideTargets(List<GuideTarget> targets)
    {
        if (_showing && uiTip != null && uiTip.gameObject.activeInHierarchy)
            targets.Add(new GuideTarget(uiTip.transform, marker: false));
    }

    [SerializeField] private UIStepController uiTip;

    [Header("Tip 文字（留空則沿用 StepController 面板文字）")]
    [SerializeField] private string tipTitle;
    [SerializeField, TextArea] private string tipContent;
    [Tooltip("顯示在面板上方的提示圖片（例：洗手步驟的七步洗手法海報）；留空則不顯示")]
    [SerializeField] private Sprite tipImage;
    [Header("場景面板定位")]
    [SerializeField] Transform uiPosition;
    [Tooltip("保持面板位於 uiPosition，朝向目前使用者；取消勾選則沿用定位物件的旋轉")]
    [SerializeField] private bool faceUser = true;
    [Tooltip("使用 CenterEyeAnchor；未指定時以 MainCamera 作為備援")]
    [SerializeField] private Transform viewer;
    [Header("好按（2026-11-18 實測場景面板不好按）")]
    [Tooltip("面板固定往後仰的角度（同說明面板的斜面）：面板在胸口以下時，手指是往前下方按，直立面板會讓按壓大多變成沿面板滑動而被取消。" +
             "固定角度、不隨頭的高低改變（2026-11-12「只轉 Y 軸」是為了不跟著頭前後仰）。0 = 直立")]
    [SerializeField, Range(0f, 60f)] private float tiltBack = 35f;
    [Tooltip("學員頭部水平距離面板小於此值（伸手可及）時停止轉向：面板在手指底下轉動，按到一半會被當成滑開而取消")]
    [SerializeField] private float freezeDistance = 0.9f;
    [Tooltip("遠處時轉向學員的速度（越大越快）")]
    [SerializeField] private float turnSpeed = 6f;
    [Tooltip("此確認步驟會改變的物件，納入上一步與重新開始快照")]
    [SerializeField] private GameObject[] trackedObjects = Array.Empty<GameObject>();

    public event Action OnComplete;
    private bool _showing;
    private IInteractableView[] _interactables;

    // 2026-11-18 起每個確認步驟有自己的面板、直接擺在場景裡（編輯器看得到、好調整），開始時先藏起來，進入步驟才出現
    private void Start()
    {
        if (!_showing && uiTip != null) uiTip.Hide();
    }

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
        uiTip.Init(tipTitle, tipContent, () => OnComplete?.Invoke(), tipImage);
        if (uiPosition != null)
            uiTip.transform.SetPositionAndRotation(uiPosition.position, uiPosition.rotation);
        if (viewer == null && Camera.main != null) viewer = Camera.main.transform;
        _interactables = uiTip.GetComponentsInChildren<IInteractableView>(true);
        _showing = true;
        UpdateFacing(true);
        uiTip.Show();
    }

    public void OnStepExit()
    {
        _showing = false;
        uiTip?.Hide();
    }

    private void LateUpdate()
    {
        if (_showing) UpdateFacing(false);
    }

    /// <param name="snap">剛顯示：直接轉到定位；之後只在學員離得遠、手沒有靠近面板時慢慢轉</param>
    private void UpdateFacing(bool snap)
    {
        if (!faceUser || viewer == null || uiTip == null) return;
        // Canvas 正面朝本地 -Z，因此 +Z 必須由使用者指向面板。
        // 水平方向跟著學員轉（2026-11-12 使用者要求只轉 Y 軸，不隨頭的高度前後仰）；往後仰的角度固定
        Vector3 forward = Vector3.ProjectOnPlane(uiTip.transform.position - viewer.position, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f) return;
        var target = Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(tiltBack, 0f, 0f);
        if (snap)
        {
            uiTip.transform.rotation = target;
            return;
        }
        // 伸手可及或手（指尖／射線）正停在面板上時不轉，避免按鈕在手指底下滑開
        if (forward.magnitude < freezeDistance || IsBeingTouched()) return;
        uiTip.transform.rotation = Quaternion.Slerp(uiTip.transform.rotation, target, 1f - Mathf.Exp(-turnSpeed * Time.deltaTime));
    }

    private bool IsBeingTouched()
    {
        if (_interactables == null) return false;
        foreach (var interactable in _interactables)
            if (interactable != null && (interactable.State == InteractableState.Hover || interactable.State == InteractableState.Select))
                return true;
        return false;
    }

    public void RequestComplete() { }
}
