using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>步驟目前要學員看／操作的位置。marker = 在物件上方顯示浮動標記（面板按鈕等 UI 只需要方向箭頭）。</summary>
    /// <summary>每個步驟的引導方式（StepController.guideMode）。</summary>
    public enum StepGuideMode
    {
        [InspectorName("標記＋方向箭頭")] MarkerAndArrow,
        [InspectorName("只有方向箭頭（目標偏離視線時）")] ArrowOnly,
        [InspectorName("不提示")] None,
    }

    public readonly struct GuideTarget
    {
        public readonly Transform Target;
        public readonly bool Marker;

        public GuideTarget(Transform target, bool marker = true)
        {
            Target = target;
            Marker = marker;
        }
    }

    /// <summary>
    /// Handler 實作此介面，回報「現在」該操作的目標（每幀呼叫，可隨手持狀態改變：
    /// 例如先標水瓶，拿起後改標要倒的抹布）。不需要逐步手動設定。
    /// </summary>
    public interface IStepGuide
    {
        void CollectGuideTargets(List<GuideTarget> targets);
    }

    public static class GuideUtil
    {
        /// <summary>物件是否正被手持。未初始化的 Grabbable 讀 SelectingPointsCount 會拋例外，先檢查 isActiveAndEnabled。</summary>
        public static bool IsHeld(GameObject go)
        {
            if (go == null) return false;
            var grabbable = go.GetComponent<Grabbable>();
            return grabbable != null && grabbable.isActiveAndEnabled && grabbable.SelectingPointsCount > 0;
        }

        public static void Add(List<GuideTarget> targets, Component target, bool marker = true)
        {
            if (target != null && target.gameObject.activeInHierarchy) targets.Add(new GuideTarget(target.transform, marker));
        }

        public static void Add(List<GuideTarget> targets, GameObject target, bool marker = true)
        {
            if (target != null && target.activeInHierarchy) targets.Add(new GuideTarget(target.transform, marker));
        }

        /// <summary>「拿起工具 → 對目標操作」兩段式：工具沒拿著就標工具，拿著就標目標。</summary>
        public static void ToolThenTarget(List<GuideTarget> targets, GameObject tool, Component target)
        {
            if (tool == null) return;
            if (IsHeld(tool)) Add(targets, target);
            else Add(targets, tool);
        }
    }

    /// <summary>
    /// 步驟引導（2026-11-18 使用者要求：學員常分不清當下該實作還是按下一步）。
    ///   1. 目標標記：目前要拿的物件／要放到的位置上方，一個上下浮動的向下箭頭（一直顯示）。
    ///   2. 方向箭頭：目標不在視線內（偏離視線超過 showAngle 且持續 showDelay 秒）時，視野邊緣出現箭頭指向它，
    ///      轉回視線內（hideAngle 內）就消失。只要按下一步的步驟，目標是說明面板的「下一步」按鈕；
    ///      跳在別處的確認面板（束袋、洗手等）也會被指到。
    /// 目標由各 Handler 實作 IStepGuide 回報。guidesEnabled 為總開關（之後可能有考核模式要關掉提示）。
    /// </summary>
    public class StepGuide : MonoBehaviour
    {
        public static StepGuide Instance { get; private set; }

        [Tooltip("提示總開關（目標標記＋方向箭頭）")]
        [SerializeField] private bool guidesEnabled = true;
        [Tooltip("CenterEyeAnchor")]
        [SerializeField] private Transform head;
        [SerializeField] private Material markerMaterial;
        [SerializeField] private Material arrowMaterial;

        [Header("目標標記")]
        [Tooltip("標記尖端離物件頂部的高度（公尺）")]
        [SerializeField] private float markerGap = 0.04f;
        [Tooltip("標記大小（公尺，約為箭頭寬度）")]
        [SerializeField] private float markerSize = 0.05f;
        [SerializeField] private float bobAmplitude = 0.015f;
        [Tooltip("上下浮動一次的秒數")]
        [SerializeField] private float bobPeriod = 1.2f;

        [Header("方向箭頭")]
        [Tooltip("目標偏離視線超過此角度才出現（度）")]
        [SerializeField] private float showAngle = 40f;
        [Tooltip("回到此角度內就消失（度），比出現角度小，避免在邊界閃爍")]
        [SerializeField] private float hideAngle = 30f;
        [Tooltip("目標持續不在視線內多久才出現（秒），學員隨意轉頭時不打擾")]
        [SerializeField] private float showDelay = 1f;
        [Tooltip("箭頭離眼睛的距離（公尺）")]
        [SerializeField] private float arrowDistance = 0.7f;
        [Tooltip("箭頭離視線中心的距離（公尺；0.16 m／0.7 m ≈ 13°）")]
        [SerializeField] private float arrowRadius = 0.16f;
        [Tooltip("箭頭長度（公尺）")]
        [SerializeField] private float arrowLength = 0.06f;
        [SerializeField] private Color arrowOutlineColor = new(0.05f, 0.1f, 0.15f, 0.7f);

        public bool GuidesEnabled
        {
            get => guidesEnabled;
            set => guidesEnabled = value;
        }

        private readonly List<GuideTarget> _targets = new();
        private readonly List<Transform> _markers = new();
        private Mesh _markerMesh;
        private Transform _arrow;
        private bool _arrowVisible;
        private float _outOfViewSince = -1f;
        private Vector2 _arrowDir = Vector2.right;

        private void Awake()
        {
            Instance = this;
            _markerMesh = BuildMarkerMesh();
            _arrow = BuildArrow();
            _arrow.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void LateUpdate()
        {
            _targets.Clear();
            var manager = TutorialManager.Instance;
            if (guidesEnabled && head != null && manager != null && !manager.IsAwaitingStart && !manager.IsCompleted)
                manager.CurrentPhase?.CurrentStep?.CollectGuideTargets(_targets);
            UpdateMarkers();
            UpdateArrow();
        }

        // ── 目標標記 ─────────────────────────────────────────

        private void UpdateMarkers()
        {
            int used = 0;
            float bob = bobAmplitude * (0.5f + 0.5f * Mathf.Sin(Time.time * 2f * Mathf.PI / Mathf.Max(0.1f, bobPeriod)));
            foreach (var target in _targets)
            {
                if (!target.Marker || target.Target == null) continue;
                if (used == _markers.Count) _markers.Add(BuildMarker());
                var marker = _markers[used++];
                marker.gameObject.SetActive(true);
                marker.position = TopOf(target.Target) + Vector3.up * (markerGap + bob);
                marker.rotation = Quaternion.Euler(0f, Time.time * 60f, 0f);
                marker.localScale = Vector3.one * markerSize;
            }
            for (int i = used; i < _markers.Count; i++) _markers[i].gameObject.SetActive(false);
        }

        /// <summary>物件頂部中心：優先用實體碰撞體（倒水目標是瓶內液體時取瓶子），沒有再用外觀，都沒有用位置。</summary>
        private static Vector3 TopOf(Transform target)
        {
            if (TryBounds(target.GetComponentsInChildren<Collider>(), out var b) ||
                TryParentColliderBounds(target, out b) ||
                TryRendererBounds(target, out b))
                return new Vector3(b.center.x, b.max.y, b.center.z);
            return target.position;
        }

        private static bool TryBounds(Collider[] colliders, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (var c in colliders)
            {
                if (c == null || !c.enabled || c.isTrigger) continue;
                if (!any) { bounds = c.bounds; any = true; }
                else bounds.Encapsulate(c.bounds);
            }
            return any;
        }

        /// <summary>往上找最近一層有實體碰撞體的父物件（例：瓶內液體 → 瓶子），不再往上（避免取到器材箱等整組）。</summary>
        private static bool TryParentColliderBounds(Transform target, out Bounds bounds)
        {
            for (var t = target.parent; t != null; t = t.parent)
                if (TryBounds(t.GetComponents<Collider>(), out bounds)) return true;
            bounds = default;
            return false;
        }

        private static bool TryRendererBounds(Transform target, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (var r in target.GetComponentsInChildren<Renderer>())
            {
                // 放置區旁的說明文字不算（文字在格子東側 11 cm，會把標記拉偏）
                if (!r.enabled || r is ParticleSystemRenderer || r.GetComponent<TMPro.TMP_Text>() != null) continue;
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return any;
        }

        private Transform BuildMarker()
        {
            var go = new GameObject("GuideMarker");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = _markerMesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = markerMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go.transform;
        }

        /// <summary>向下的立體箭頭：圓錐（尖端在原點朝下）＋短柄，單位大小，乘上 markerSize。</summary>
        private static Mesh BuildMarkerMesh()
        {
            const int segments = 16;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            void Ring(float y, float r, List<int> indices)
            {
                for (int s = 0; s < segments; s++)
                {
                    float t = 2f * Mathf.PI * s / segments;
                    indices.Add(vertices.Count);
                    vertices.Add(new Vector3(Mathf.Cos(t) * r, y, Mathf.Sin(t) * r));
                }
            }
            // 圓錐側面（各面獨立頂點，平滑法線由 RecalculateNormals 依共用頂點算，這裡用扇形共用尖端）
            int apex = vertices.Count;
            vertices.Add(Vector3.zero);
            var coneRing = new List<int>();
            Ring(0.7f, 0.5f, coneRing);
            for (int s = 0; s < segments; s++)
                triangles.AddRange(new[] { apex, coneRing[(s + 1) % segments], coneRing[s] });
            // 圓錐底面
            int coneCenter = vertices.Count;
            vertices.Add(new Vector3(0f, 0.7f, 0f));
            var coneBase = new List<int>();
            Ring(0.7f, 0.5f, coneBase);
            for (int s = 0; s < segments; s++)
                triangles.AddRange(new[] { coneCenter, coneBase[s], coneBase[(s + 1) % segments] });
            // 柄（圓柱側面＋頂蓋）
            var shaftLow = new List<int>();
            var shaftHigh = new List<int>();
            Ring(0.7f, 0.2f, shaftLow);
            Ring(1.3f, 0.2f, shaftHigh);
            for (int s = 0; s < segments; s++)
            {
                int a = shaftLow[s], b = shaftLow[(s + 1) % segments], c = shaftHigh[s], d = shaftHigh[(s + 1) % segments];
                triangles.AddRange(new[] { a, d, b, a, c, d });
            }
            int capCenter = vertices.Count;
            vertices.Add(new Vector3(0f, 1.3f, 0f));
            var cap = new List<int>();
            Ring(1.3f, 0.2f, cap);
            for (int s = 0; s < segments; s++)
                triangles.AddRange(new[] { capCenter, cap[(s + 1) % segments], cap[s] });

            var mesh = new Mesh { name = "GuideMarker" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // ── 方向箭頭 ─────────────────────────────────────────

        private void UpdateArrow()
        {
            Transform best = null;
            float bestAngle = float.MaxValue;
            Vector3 bestDir = Vector3.zero;
            if (head != null)
                foreach (var target in _targets)
                {
                    if (target.Target == null) continue;
                    Vector3 point = target.Marker ? TopOf(target.Target) : target.Target.position;
                    Vector3 dir = point - head.position;
                    float angle = Vector3.Angle(head.forward, dir);
                    if (angle < bestAngle) { bestAngle = angle; best = target.Target; bestDir = dir; }
                }

            if (best == null)
            {
                _outOfViewSince = -1f;
                SetArrowVisible(false);
                return;
            }

            if (_arrowVisible)
            {
                if (bestAngle < hideAngle) { SetArrowVisible(false); _outOfViewSince = -1f; }
            }
            else if (bestAngle > showAngle)
            {
                if (_outOfViewSince < 0f) _outOfViewSince = Time.time;
                if (Time.time - _outOfViewSince >= showDelay) SetArrowVisible(true);
            }
            else _outOfViewSince = -1f;

            if (!_arrowVisible) return;
            // 目標方向投影到視野平面（頭部本地 XY），在視線中心外圈畫箭頭指過去；目標在正後方時預設往右
            Vector3 local = head.InverseTransformDirection(bestDir);
            var flat = new Vector2(local.x, local.y);
            flat = flat.sqrMagnitude < 1e-6f ? Vector2.right : flat.normalized;
            _arrowDir = Vector2.Lerp(_arrowDir, flat, 1f - Mathf.Exp(-Time.deltaTime * 10f));
            if (_arrowDir.sqrMagnitude < 1e-6f) _arrowDir = flat;
            _arrowDir.Normalize();
            float roll = Mathf.Atan2(_arrowDir.y, _arrowDir.x) * Mathf.Rad2Deg;
            _arrow.SetPositionAndRotation(
                head.position + head.forward * arrowDistance + (head.right * _arrowDir.x + head.up * _arrowDir.y) * arrowRadius,
                head.rotation * Quaternion.Euler(0f, 0f, roll));
            _arrow.localScale = Vector3.one * (arrowLength * (1f + 0.08f * Mathf.Sin(Time.time * 6f)));
        }

        private void SetArrowVisible(bool visible)
        {
            if (_arrowVisible == visible) return;
            _arrowVisible = visible;
            _arrow.gameObject.SetActive(visible);
        }

        /// <summary>平面箭頭（XY 平面、指向 +X、長度 1）＋深色外框，永遠畫在最前面（材質 ZTest Always）。</summary>
        private Transform BuildArrow()
        {
            var root = new GameObject("GuideArrow").transform;
            root.SetParent(transform, false);
            var mesh = new Mesh { name = "GuideArrow" };
            mesh.SetVertices(new List<Vector3>
            {
                // 箭身
                new(-0.5f, -0.11f, 0f), new(0.05f, -0.11f, 0f), new(0.05f, 0.11f, 0f), new(-0.5f, 0.11f, 0f),
                // 箭頭
                new(0.05f, -0.3f, 0f), new(0.5f, 0f, 0f), new(0.05f, 0.3f, 0f)
            });
            mesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2, 4, 6, 5 }, 0);
            var normals = new List<Vector3>();
            for (int i = 0; i < 7; i++) normals.Add(Vector3.back);
            mesh.SetNormals(normals);
            mesh.RecalculateBounds();

            var outlineMaterial = new Material(arrowMaterial) { name = "GuideArrowOutline" };
            outlineMaterial.SetColor("_BaseColor", arrowOutlineColor);
            outlineMaterial.renderQueue = arrowMaterial.renderQueue - 1;
            AddPart(root, "Outline", mesh, outlineMaterial, 1.35f);
            AddPart(root, "Fill", mesh, arrowMaterial, 1f);
            return root;
        }

        private static void AddPart(Transform root, string name, Mesh mesh, Material material, float scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }
}
