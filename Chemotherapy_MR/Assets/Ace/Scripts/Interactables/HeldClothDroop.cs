using Oculus.Interaction;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 摺好的抹布拿在手上時「摺著但變軟」：中間（手抓的地方）不動，越往邊角越下垂，手移動、翻轉時邊角會甩動，
    /// 放下後很快恢復平整（2026-11-12 使用者選定的效果）。
    ///
    /// 為什麼不用 Unity Cloth：摺疊布模型是好幾片互不相連的布層疊成的，Cloth 逐頂點模擬，
    /// 各層各自擺動就裂開，看起來像碎掉（使用者回報）。這裡改成「整塊一起平滑彎曲」：
    /// 四個角各有一個彈簧質點跟著手（重力造成下垂、慣性造成甩動），每個頂點依它在布面上的位置
    /// 內插四個角的位移、乘上離中心越遠越大的權重。同一個布面位置的上下層位移相同，所以不會裂開；
    /// 只算四個質點加一次頂點內插，Quest 上也很省。
    ///
    /// 網格約定：XZ 是布面、Y 是厚度（布面法線）。互動判定（碰撞、抓取、擦拭、倒水換材質）都在原本物件上，
    /// 這裡只改外觀網格；沒拿著時換回原本的共用網格。
    /// </summary>
    public class HeldClothDroop : MonoBehaviour
    {
        [Tooltip("要變形的外觀（摺疊布網格，需可讀）")]
        [SerializeField] private MeshFilter target;
        [Tooltip("手抓的中間範圍半徑（公尺），這裡不變形")]
        [SerializeField] private float pinRadius = 0.04f;
        [Tooltip("布面水平拿著不動時，四個角下垂的距離（公尺）；也決定晃動頻率（越大越軟、晃得越慢）")]
        [SerializeField] private float droop = 0.022f;
        [Tooltip("晃動阻尼比：越小甩動越久，1 表示不回彈")]
        [SerializeField, Range(0.05f, 1f)] private float dampingRatio = 0.3f;
        [Tooltip("四個角最多偏離原形狀多遠（公尺）")]
        [SerializeField] private float maxOffset = 0.04f;
        [Tooltip("放下後恢復平整的時間（秒）")]
        [SerializeField] private float releaseTime = 0.15f;

        public bool IsHeld => _held;

        // 四個角：(-x,-z) (+x,-z) (-x,+z) (+x,+z)
        private static readonly Vector2[] Corners = { new(-1f, -1f), new(1f, -1f), new(-1f, 1f), new(1f, 1f) };
        private const float MaxStep = 1f / 90f;

        private Grabbable _grabbable;
        private Mesh _source;
        private Mesh _deformed;
        private Vector3 _center;
        private float _half;
        private Vector3[] _restVertices, _restNormals, _vertices, _normals;
        private float[] _weight, _weightDx, _weightDz, _u, _t, _du, _dt;
        private readonly Vector3[] _particle = new Vector3[4];
        private readonly Vector3[] _velocity = new Vector3[4];
        private readonly float[] _offset = new float[4];
        private bool _held;
        private bool _active;
        private float _fade;

        private void Awake()
        {
            _grabbable = GetComponent<Grabbable>();
            if (target == null || target.sharedMesh == null) return;
            _source = target.sharedMesh;
            if (!_source.isReadable)
            {
                Debug.LogWarning($"[HeldClothDroop] {_source.name} 不可讀，{name} 不會變形。", this);
                _source = null;
                return;
            }
            _deformed = Instantiate(_source);
            _deformed.name = _source.name + " (droop)";
            _deformed.MarkDynamic();
            Precompute();
        }

        private void OnDestroy()
        {
            if (_deformed != null) Destroy(_deformed);
        }

        // 停用（穿戴後隱藏、上一步還原等）時直接恢復平整，下次拿起重新開始
        private void OnDisable()
        {
            _held = false;
            Deactivate();
        }

        private void Precompute()
        {
            var bounds = _source.bounds;
            _center = bounds.center;
            _half = Mathf.Max(bounds.extents.x, bounds.extents.z);
            float outer = _half * Mathf.Sqrt(2f);   // 角落權重 = 1
            float pin = Mathf.Min(pinRadius, outer * 0.9f);

            _restVertices = _source.vertices;
            _restNormals = _source.normals;
            _vertices = (Vector3[])_restVertices.Clone();
            _normals = (Vector3[])_restNormals.Clone();
            int count = _restVertices.Length;
            _weight = new float[count];
            _weightDx = new float[count];
            _weightDz = new float[count];
            _u = new float[count];
            _t = new float[count];
            _du = new float[count];
            _dt = new float[count];
            float span = 2f * _half;
            for (int i = 0; i < count; i++)
            {
                float x = _restVertices[i].x - _center.x;
                float z = _restVertices[i].z - _center.z;
                float r = Mathf.Sqrt(x * x + z * z);
                float s = Mathf.Clamp01((r - pin) / (outer - pin));
                _weight[i] = s * s * (3f - 2f * s);
                if (s > 0f && s < 1f && r > 1e-5f)
                {
                    float dwdr = 6f * s * (1f - s) / (outer - pin);
                    _weightDx[i] = dwdr * x / r;
                    _weightDz[i] = dwdr * z / r;
                }
                float u = (x + _half) / span;
                float t = (z + _half) / span;
                _u[i] = Mathf.Clamp01(u);
                _t[i] = Mathf.Clamp01(t);
                _du[i] = u > 0f && u < 1f ? 1f / span : 0f;
                _dt[i] = t > 0f && t < 1f ? 1f / span : 0f;
            }
        }

        private void LateUpdate()
        {
            if (_deformed == null) return;
            bool held = _grabbable != null && _grabbable.isActiveAndEnabled && _grabbable.SelectingPointsCount > 0;
            if (held && !_held) BeginHold();
            _held = held;
            if (!_active) return;

            float dt = Time.deltaTime;
            if (_held)
            {
                _fade = 1f;
                Simulate(dt);
            }
            else
            {
                _fade -= releaseTime > 0f ? dt / releaseTime : 1f;
                if (_fade <= 0f)
                {
                    Deactivate();
                    return;
                }
            }
            Deform(_fade);
        }

        private void BeginHold()
        {
            var t = target.transform;
            Vector3 normal = t.up;
            for (int c = 0; c < 4; c++)
            {
                // 剛拿起是平的；放下途中又拿起則接著目前的彎曲
                float carried = _active ? _offset[c] * _fade : 0f;
                _particle[c] = Anchor(c) + normal * (carried * t.lossyScale.y);
                _velocity[c] = Vector3.zero;
                _offset[c] = carried;
            }
            if (!_active)
            {
                target.sharedMesh = _deformed;
                _active = true;
            }
        }

        private Vector3 Anchor(int corner) =>
            target.transform.TransformPoint(_center + new Vector3(Corners[corner].x * _half, 0f, Corners[corner].y * _half));

        /// <summary>四個角的彈簧質點：被各自的角拉住，受重力下垂；阻尼對世界速度（像空氣阻力），手移動時角會落後。</summary>
        private void Simulate(float dt)
        {
            if (dt <= 0f) return;
            var t = target.transform;
            Vector3 gravity = Physics.gravity;
            float stiffness = gravity.magnitude / Mathf.Max(droop, 1e-4f);   // 靜止水平時剛好下垂 droop
            float damping = 2f * dampingRatio * Mathf.Sqrt(stiffness);
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / MaxStep), 1, 8);
            float h = Mathf.Min(dt, 0.1f) / steps;
            Vector3 normal = t.up;
            float worldPerLocal = Mathf.Max(t.lossyScale.y, 1e-5f);
            float limit = maxOffset * worldPerLocal;
            for (int c = 0; c < 4; c++)
            {
                Vector3 anchor = Anchor(c);
                Vector3 x = _particle[c];
                Vector3 v = _velocity[c];
                for (int s = 0; s < steps; s++)
                {
                    v += (gravity + stiffness * (anchor - x) - damping * v) * h;
                    x += v * h;
                }
                // 瞬移（還原、傳送）時不要拖著長長的尾巴
                Vector3 delta = x - anchor;
                if (delta.sqrMagnitude > 4f * limit * limit) x = anchor + delta.normalized * (2f * limit);
                _particle[c] = x;
                _velocity[c] = v;
                // 只取垂直布面的分量：沿布面的位移會把布拉長，看起來不像布
                _offset[c] = Mathf.Clamp(Vector3.Dot(x - anchor, normal), -limit, limit) / worldPerLocal;
            }
        }

        private void Deform(float scale)
        {
            float d0 = _offset[0] * scale, d1 = _offset[1] * scale, d2 = _offset[2] * scale, d3 = _offset[3] * scale;
            for (int i = 0; i < _restVertices.Length; i++)
            {
                float u = _u[i], t = _t[i], w = _weight[i];
                float bilinear = (1f - u) * (1f - t) * d0 + u * (1f - t) * d1 + (1f - u) * t * d2 + u * t * d3;
                float dbdx = ((1f - t) * (d1 - d0) + t * (d3 - d2)) * _du[i];
                float dbdz = ((1f - u) * (d2 - d0) + u * (d3 - d1)) * _dt[i];
                float gx = _weightDx[i] * bilinear + w * dbdx;
                float gz = _weightDz[i] * bilinear + w * dbdz;
                Vector3 p = _restVertices[i];
                p.y += w * bilinear;
                _vertices[i] = p;
                // 位移是布面高度場 y += f(x,z)：法線依斜率傾斜（上下兩面方向相反，乘上 n.y 自動處理）
                Vector3 n = _restNormals[i];
                _normals[i] = new Vector3(n.x - n.y * gx, n.y, n.z - n.y * gz).normalized;
            }
            _deformed.SetVertices(_vertices);
            _deformed.SetNormals(_normals);
        }

        private void Deactivate()
        {
            _fade = 0f;
            for (int c = 0; c < 4; c++) _offset[c] = 0f;
            if (!_active) return;
            _active = false;
            if (target != null && _source != null) target.sharedMesh = _source;
        }
    }
}
