using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 器材箱可以伸手抓兩端把手搬走（2026-11-30 使用者要求：隨時都能搬、伸手抓、重新練習回到預設起點）。
    /// 掛在器材箱根物件上，當作把手 Grabbable（targetTransform＝器材箱）的單手／雙手移動方式。
    ///
    /// - 單手：箱子跟著手移動、跟著手的水平轉向轉，保持水平。
    /// - 雙手：跟著兩手中點移動，水平轉向跟著兩手連線；兩手一高一低時箱子跟著傾斜，最多 maxTilt
    ///   （2026-11-30 先給 15°，2026-12-01 使用者嫌太少改 45°。箱內物品搬運時固定在箱子上一起動，不會滑；
    ///   讓物品搬運中也用物理，手部追蹤一抖就會穿出薄箱壁、在箱裡亂跳）。
    /// - 箱底不會低於地面；放手後落到正下方的支撐面（地面或其他東西上）並擺正，全程 kinematic，不用物理，
    ///   箱內物品（StorageBox 固定成箱子的子物件）跟著一起動。
    /// - 器材箱根物件的軸心在箱子上方約 1 m（早期桌上擺位留下的），所以轉動一律繞抓握點（搬運）或箱子中心（放下擺正），
    ///   不繞根物件軸心，否則傾斜時箱子會大幅橫甩。
    /// 重新練習回到預設起點：TutorialManager.trackedItems 包含器材箱，由初始快照還原。
    /// </summary>
    public class SupplyBoxCarry : MonoBehaviour, ITransformer
    {
        [Tooltip("把手的 Grabbable（判斷是否還有手抓著）")]
        [SerializeField] private Grabbable handleGrabbable;
        [Tooltip("箱身外觀，用來算箱子的八個角（不能低於地面、落下時找支撐面）")]
        [SerializeField] private Renderer body;
        [SerializeField] private float maxTilt = 45f;
        [SerializeField] private float floorY = 0f;
        [SerializeField] private float gravity = 9.81f;

        private IGrabbable _grabbable;
        private Transform Target => _grabbable != null ? _grabbable.Transform : transform;

        // 開始抓時的姿態
        private Vector3 _startPosition;
        private Quaternion _startYaw;
        private Vector3 _localGrab;          // 單手：抓握點、雙手：兩手中點，在開始抓時箱子座標下的位置
        private Vector3 _startHands;         // 雙手：兩手連線（世界）
        private bool _transforming;

        // 箱身八個角（器材箱根物件的本地座標），水平時量
        private readonly Vector3[] _localCorners = new Vector3[8];
        private bool _cornersReady;

        // 放手後落下
        private bool _dropping;
        private float _dropSpeed, _dropTargetY;
        private Quaternion _dropStartRotation;
        private float _dropStartY;
        private Vector3 _lastSetPosition;
        private Quaternion _lastSetRotation;
        private int _lastHandCount;
        private readonly RaycastHit[] _hits = new RaycastHit[16];

        /// <summary>正被手抓著或放手後還在落下：StorageBox 據此把箱內物品固定在箱子上。</summary>
        public bool IsCarried => _dropping || HandCount > 0;

        private int HandCount =>
            handleGrabbable != null && handleGrabbable.isActiveAndEnabled ? handleGrabbable.SelectingPointsCount : 0;

        public void Initialize(IGrabbable grabbable) => _grabbable = grabbable;

        public void BeginTransform()
        {
            _dropping = false;
            CacheCorners();
            var points = _grabbable.GrabPoints;
            var target = Target;
            _startPosition = target.position;
            _startYaw = YawOnly(target.rotation);
            // 開始時若是斜的（雙手換成單手），以抓握點為中心擺正
            var inverse = Quaternion.Inverse(target.rotation);
            if (points.Count >= 2)
            {
                _startHands = points[1].position - points[0].position;
                _localGrab = inverse * ((points[0].position + points[1].position) * 0.5f - _startPosition);
            }
            else
            {
                _startHands = points[0].forward;
                _localGrab = inverse * (points[0].position - _startPosition);
            }
            _transforming = true;
        }

        public void UpdateTransform()
        {
            if (!_transforming) return;
            var points = _grabbable.GrabPoints;
            Quaternion rotation;
            Vector3 anchor;
            if (points.Count >= 2)
            {
                Vector3 hands = points[1].position - points[0].position;
                float yaw = SignedYaw(_startHands, hands);
                // 傾斜：兩手連線的仰角變化，繞水平、垂直於連線的軸轉，限制在 maxTilt
                float tilt = Mathf.Clamp(Elevation(hands) - Elevation(_startHands), -maxTilt, maxTilt);
                var yawRotation = Quaternion.AngleAxis(yaw, Vector3.up) * _startYaw;
                Vector3 flat = Vector3.ProjectOnPlane(hands, Vector3.up);
                Vector3 axis = flat.sqrMagnitude > 1e-6f ? Vector3.Cross(flat.normalized, Vector3.up) : Vector3.right;
                rotation = Quaternion.AngleAxis(-tilt, axis) * yawRotation;
                anchor = (points[0].position + points[1].position) * 0.5f;
            }
            else
            {
                rotation = Quaternion.AngleAxis(SignedYaw(_startHands, points[0].forward), Vector3.up) * _startYaw;
                anchor = points[0].position;
            }
            // 抓握點在箱子上的相對位置不變（像握著把手），轉動與傾斜都繞抓握點
            Vector3 position = anchor - rotation * _localGrab;
            position.y += Mathf.Max(0f, floorY - LowestCornerY(position, rotation));
            Apply(position, rotation);
        }

        public void EndTransform() => _transforming = false;

        private void Update()
        {
            int hands = HandCount;
            if (_lastHandCount > 0 && hands == 0) BeginDrop();
            _lastHandCount = hands;
            if (!_dropping) return;

            var target = Target;
            // 被別的程式搬走（重新練習還原到預設起點）：不再落下
            if ((target.position - _lastSetPosition).sqrMagnitude > 1e-8f || Quaternion.Angle(target.rotation, _lastSetRotation) > 0.01f)
            {
                _dropping = false;
                return;
            }
            _dropSpeed += gravity * Time.deltaTime;
            float lowestNow = LowestCornerY(target.position, target.rotation) - _dropSpeed * Time.deltaTime;
            float progress = _dropStartY > _dropTargetY
                ? Mathf.Clamp01((_dropStartY - lowestNow) / (_dropStartY - _dropTargetY))
                : 1f;
            var rotation = Quaternion.Slerp(_dropStartRotation, YawOnly(_dropStartRotation), progress);
            // 繞箱子中心擺正，再往下落
            var position = target.position + (CenterWorld(target.position, target.rotation) - CenterWorld(target.position, rotation));
            position.y -= _dropSpeed * Time.deltaTime;
            float lowest = LowestCornerY(position, rotation);
            if (lowest <= _dropTargetY)
            {
                rotation = YawOnly(_dropStartRotation);
                position.y += _dropTargetY - LowestCornerY(position, rotation);
                _dropping = false;
            }
            Apply(position, rotation);
        }

        /// <summary>放手：往下找支撐面（不含箱子自己和箱內物品），落到那裡並擺正。</summary>
        private void BeginDrop()
        {
            CacheCorners();
            var target = Target;
            _dropStartRotation = target.rotation;
            _dropStartY = LowestCornerY(target.position, target.rotation);
            _dropTargetY = Mathf.Max(floorY, SupportHeight(target.position, YawOnly(target.rotation)));
            _dropSpeed = 0f;
            _lastSetPosition = target.position;
            _lastSetRotation = target.rotation;
            _dropping = _dropStartY > _dropTargetY + 0.001f || Quaternion.Angle(target.rotation, YawOnly(target.rotation)) > 0.1f;
        }

        private float SupportHeight(Vector3 position, Quaternion level)
        {
            var target = Target;
            float bottom = LowestCornerY(position, level);
            float best = floorY;
            // 箱底四角與中心往下打
            var probes = new List<Vector3>();
            Vector3 center = CenterWorld(position, level);
            probes.Add(new Vector3(center.x, bottom, center.z));
            foreach (var c in _localCorners)
            {
                var w = WorldCorner(position, level, c);
                if (w.y < center.y) probes.Add(new Vector3(Mathf.Lerp(w.x, center.x, 0.1f), bottom, Mathf.Lerp(w.z, center.z, 0.1f)));
            }
            foreach (var probe in probes)
            {
                int count = Physics.RaycastNonAlloc(probe + Vector3.up * 0.01f, Vector3.down, _hits, 5f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    var hit = _hits[i];
                    if (hit.collider.transform.IsChildOf(target)) continue; // 箱子自己與箱內物品
                    if (hit.point.y > bottom + 0.01f) continue;
                    best = Mathf.Max(best, hit.point.y);
                }
            }
            return best;
        }

        private void Apply(Vector3 position, Quaternion rotation)
        {
            var target = Target;
            target.SetPositionAndRotation(position, rotation);
            _lastSetPosition = target.position;
            _lastSetRotation = target.rotation;
        }

        /// <summary>箱身外觀八個角換成器材箱根物件的本地座標（器材箱根物件有旋轉與 0.07 縮放）。</summary>
        private void CacheCorners()
        {
            if (_cornersReady || body == null) return;
            var target = Target;
            var mesh = body.GetComponent<MeshFilter>().sharedMesh.bounds;
            int k = 0;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                var local = mesh.center + Vector3.Scale(mesh.extents, new Vector3(x, y, z));
                _localCorners[k++] = target.InverseTransformPoint(body.transform.TransformPoint(local));
            }
            _cornersReady = true;
        }

        private Vector3 WorldCorner(Vector3 position, Quaternion rotation, Vector3 local) =>
            Matrix4x4.TRS(position, rotation, Target.lossyScale).MultiplyPoint3x4(local);

        private Vector3 CenterWorld(Vector3 position, Quaternion rotation)
        {
            CacheCorners();
            Vector3 sum = Vector3.zero;
            foreach (var c in _localCorners) sum += WorldCorner(position, rotation, c);
            return sum / _localCorners.Length;
        }

        private float LowestCornerY(Vector3 position, Quaternion rotation)
        {
            CacheCorners();
            float lowest = float.MaxValue;
            foreach (var c in _localCorners) lowest = Mathf.Min(lowest, WorldCorner(position, rotation, c).y);
            return lowest;
        }

        /// <summary>只保留繞垂直軸的轉向（器材箱根物件本身帶 X 轉 270°，以箱身外觀的方向為準）。</summary>
        private Quaternion YawOnly(Quaternion rotation)
        {
            if (body == null) return Quaternion.Euler(0f, rotation.eulerAngles.y, 0f);
            // 箱身在根物件座標下的「上」方向
            Vector3 localUp = Quaternion.Inverse(Target.rotation) * body.transform.up;
            Vector3 up = rotation * localUp;
            return Quaternion.FromToRotation(up, Vector3.up) * rotation;
        }

        private static float SignedYaw(Vector3 from, Vector3 to)
        {
            Vector3 a = Vector3.ProjectOnPlane(from, Vector3.up), b = Vector3.ProjectOnPlane(to, Vector3.up);
            if (a.sqrMagnitude < 1e-6f || b.sqrMagnitude < 1e-6f) return 0f;
            return Vector3.SignedAngle(a, b, Vector3.up);
        }

        private static float Elevation(Vector3 v)
        {
            float flat = new Vector2(v.x, v.z).magnitude;
            return Mathf.Atan2(v.y, flat) * Mathf.Rad2Deg;
        }
    }
}
