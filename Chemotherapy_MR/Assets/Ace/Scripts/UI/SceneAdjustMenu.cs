using System.Collections.Generic;
using Oculus.Interaction;
using TMPro;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 射線場景擺位：單手平移，雙手水平旋轉，關閉後鎖定。
    /// 看左手掌心並捏合（Quest 系統的左手選單手勢，等同控制器選單鍵 OVRInput.Button.Start）開關。
    ///
    /// 以反向位姿套用到 Camera Rig，不動場景物件、物理與課程快照。
    /// 面板掛在 Rig 底下，調整時面板相對使用者不動。
    /// 偏移量存在 PlayerPrefs，下次啟動自動套用；「重設」回到場景原始位置。
    /// </summary>
    public class SceneAdjustMenu : MonoBehaviour, ITransformer
    {
        [Header("參照")]
        [Tooltip("OVRCameraRig 根物件")]
        [SerializeField] private Transform cameraRig;
        [Tooltip("虛擬地板的實體碰撞面；FloorLevel 原點對齊其上表面")]
        [SerializeField] private Collider floorCollider;
        [Tooltip("CenterEyeAnchor")]
        [SerializeField] private Transform head;
        [SerializeField] private GameObject panel;
        [SerializeField] private TMP_Text offsetText;
        [Tooltip("地板擺位板，僅在選單開啟時允許射線抓取")]
        [SerializeField] private Grabbable placementHandle;
        [Tooltip("擺位期間暫時隱藏的面板，關閉後恢復原狀")]
        [SerializeField] private GameObject[] panelsToHide;

        [Header("面板位置")]
        [Tooltip("開啟時面板與眼睛的水平距離（公尺）")]
        [SerializeField] private float panelDistance = 0.45f;
        [Tooltip("開啟時面板低於眼睛的距離（公尺）")]
        [SerializeField] private float panelDrop = 0.12f;

        [Header("Editor 測試")]
        [SerializeField] private KeyCode editorToggleKey = KeyCode.M;

        private const string PrefKey = "Ace.SceneOffset.";
        private Vector3 _rigBasePosition;
        private Quaternion _rigBaseRotation;
        private Vector3 _offset;
        private float _yaw;
        private RayInteractable _handleRay;
        private Collider _handleCollider;
        private IGrabbable _grabbable;
        private bool _initialized;
        private bool _open;
        private bool _transforming;
        private int _grabCount;
        private Vector3 _startCenter;
        private Vector3 _startDirection;
        private Vector3 _startOffset;
        private float _startYaw;
        private readonly List<int> _pointerIds = new();
        private readonly List<Vector3> _trackingPoints = new();
        private readonly List<GameObject> _hiddenPanels = new();

        public bool IsOpen => _open && panel != null && panel.activeInHierarchy;
        public Vector3 Offset => _offset;
        public float Yaw => _yaw;

        private Vector3 TrackingOffset => Quaternion.Inverse(_rigBaseRotation) * _offset;

        private void Awake()
        {
            _rigBasePosition = cameraRig.position;
            if (floorCollider != null)
                _rigBasePosition.y = floorCollider.bounds.max.y;
            _rigBaseRotation = cameraRig.rotation;
            _offset = new Vector3(PlayerPrefs.GetFloat(PrefKey + "x", 0f),
                                  0f, // 舊版上下位移不可再把 FloorLevel 地板推到實體地板下。
                                  PlayerPrefs.GetFloat(PrefKey + "z", 0f));
            _yaw = PlayerPrefs.GetFloat(PrefKey + "yaw", 0f);
            if (placementHandle != null)
            {
                _handleRay = placementHandle.GetComponent<RayInteractable>();
                _handleCollider = placementHandle.GetComponent<Collider>();
                placementHandle.MaxGrabPoints = 2;
                placementHandle.InjectOptionalOneGrabTransformer(this);
                placementHandle.InjectOptionalTwoGrabTransformer(this);
                placementHandle.WhenPointerEventRaised += OnHandlePointer;
            }
            _initialized = true;
            Apply();
            SetHandleEnabled(false);
            panel.SetActive(false);
            RefreshTexts();
        }

        private void Update()
        {
            // 面板被其他流程或父物件關閉時，同步撤銷拖曳權限。
            if (_open && !IsOpen) Close();
            if (OVRInput.GetDown(OVRInput.Button.Start) || (Application.isEditor && Input.GetKeyDown(editorToggleKey)))
                Toggle();
        }

        private void OnDisable()
        {
            if (_initialized) Close();
        }

        private void OnDestroy()
        {
            if (placementHandle != null)
                placementHandle.WhenPointerEventRaised -= OnHandlePointer;
        }

        // ── 開關 ──────────────────────────────────────────────

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public void Open()
        {
            if (!_initialized || !isActiveAndEnabled || IsOpen) return;
            Vector3 forward = FlatForward();
            panel.transform.SetPositionAndRotation(
                head.position + forward * panelDistance + Vector3.down * panelDrop,
                Quaternion.LookRotation(forward, Vector3.up));
            panel.SetActive(true);
            _open = true;
            if (panelsToHide != null)
                foreach (var otherPanel in panelsToHide)
                    if (otherPanel != null && otherPanel != panel && otherPanel.activeSelf)
                    {
                        _hiddenPanels.Add(otherPanel);
                        otherPanel.SetActive(false);
                    }
            SetHandleEnabled(true);
            RefreshTexts();
        }

        public void Close()
        {
            // 先撤銷權限，避免取消選取時最後一筆 Move 改到位置。
            _open = false;
            _transforming = false;
            SetHandleEnabled(false);
            if (panel != null) panel.SetActive(false);
            foreach (var otherPanel in _hiddenPanels)
                if (otherPanel != null) otherPanel.SetActive(true);
            _hiddenPanels.Clear();
            if (_initialized) Save();
        }

        public void ResetOffset()
        {
            bool reopen = IsOpen;
            _transforming = false;
            SetHandleEnabled(false);
            _offset = Vector3.zero;
            _yaw = 0f;
            Apply();
            Save();
            RefreshTexts();
            SetHandleEnabled(reopen);
        }

        // ── ISDK 射線拖曳 ─────────────────────────────────────

        public void Initialize(IGrabbable grabbable) => _grabbable = grabbable;

        public void BeginTransform()
        {
            _transforming = false;
            if (!IsOpen || !TryGetGrab(out _startCenter, out _startDirection)) return;
            _grabCount = _trackingPoints.Count;
            _startOffset = TrackingOffset;
            _startYaw = _yaw;
            _transforming = true;
        }

        public void UpdateTransform()
        {
            if (!IsOpen || !_transforming) return;
            if (_grabCount != _trackingPoints.Count)
            {
                BeginTransform();
                return;
            }
            if (!TryGetGrab(out Vector3 center, out Vector3 direction)) return;

            float angle = _grabCount > 1 && _startDirection.sqrMagnitude > 0.0001f
                && direction.sqrMagnitude > 0.0001f
                ? Vector3.SignedAngle(_startDirection, direction, Vector3.up) : 0f;
            // 旋轉繞雙手中點，不繞世界原點；不允許傾斜、縮放或變更高度。
            Vector3 position = center - Quaternion.Euler(0f, angle, 0f) * (_startCenter - _startOffset);
            position.y = _startOffset.y;
            _offset = _rigBaseRotation * position;
            _yaw = Mathf.DeltaAngle(0f, _startYaw + angle);
            Apply();
            RefreshTexts();
        }

        public void EndTransform()
        {
            if (!_transforming) return;
            _transforming = false;
            Save();
        }

        private bool TryGetGrab(out Vector3 center, out Vector3 direction)
        {
            center = direction = Vector3.zero;
            if (_grabbable == null || _trackingPoints.Count == 0) return false;
            center = _trackingPoints[0];
            if (_trackingPoints.Count > 1)
            {
                Vector3 other = _trackingPoints[1];
                direction = Vector3.ProjectOnPlane(other - center, Vector3.up);
                center = (center + other) * 0.5f;
            }
            return true;
        }

        private void OnHandlePointer(PointerEvent evt)
        {
            int index = _pointerIds.IndexOf(evt.Identifier);
            if (evt.Type == PointerEventType.Unselect || evt.Type == PointerEventType.Cancel)
            {
                if (index >= 0)
                {
                    _pointerIds.RemoveAt(index);
                    _trackingPoints.RemoveAt(index);
                }
                return;
            }
            if (!IsOpen || evt.Pose.Equals(Pose.identity)) return;
            // 每筆射線事件到達時就換算座標，不能重算另一隻手上幀的世界座標：
            // 那時 Rig 可能已移動，會把舊資料誤算成新的手部動作。
            Vector3 point = cameraRig.InverseTransformPoint(evt.Pose.position);
            if (evt.Type == PointerEventType.Select && index < 0 && _pointerIds.Count < 2)
            {
                _pointerIds.Add(evt.Identifier);
                _trackingPoints.Add(point);
            }
            else if (evt.Type == PointerEventType.Move && index >= 0)
                _trackingPoints[index] = point;
        }

        private void SetHandleEnabled(bool enabled)
        {
            if (placementHandle == null) return;
            if (!enabled)
            {
                if (_handleRay != null) _handleRay.enabled = false;
                placementHandle.enabled = false;
                if (_handleCollider != null) _handleCollider.enabled = false;
                placementHandle.gameObject.SetActive(false);
                _pointerIds.Clear();
                _trackingPoints.Clear();
            }
            else
            {
                placementHandle.enabled = true;
                if (_handleCollider != null) _handleCollider.enabled = true;
                if (_handleRay != null) _handleRay.enabled = true;
                placementHandle.gameObject.SetActive(true);
            }
        }

        // 世界場景維持原位；Rig 套用場景位姿的反矩陣，課程快照與物理不受影響。
        private void Apply()
        {
            Quaternion rotation = _rigBaseRotation * Quaternion.Euler(0f, -_yaw, 0f);
            cameraRig.SetPositionAndRotation(_rigBasePosition - rotation * TrackingOffset, rotation);
        }

        private void Save()
        {
            PlayerPrefs.SetFloat(PrefKey + "x", _offset.x);
            PlayerPrefs.SetFloat(PrefKey + "y", _offset.y);
            PlayerPrefs.SetFloat(PrefKey + "z", _offset.z);
            PlayerPrefs.SetFloat(PrefKey + "yaw", _yaw);
            PlayerPrefs.Save();
        }

        private Vector3 FlatForward()
        {
            Vector3 f = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            return f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.ProjectOnPlane(head.up, Vector3.up).normalized;
        }

        private void RefreshTexts()
        {
            if (offsetText != null)
            {
                float horizontal = new Vector2(_offset.x, _offset.z).magnitude;
                offsetText.text = $"射線捏住地板擺位板拖動\n雙手一起捏可水平旋轉\n水平位移 {horizontal * 100f:0} 公分　旋轉 {_yaw:0}°\n完成後關閉，即鎖定場景位置";
            }
        }
    }
}
