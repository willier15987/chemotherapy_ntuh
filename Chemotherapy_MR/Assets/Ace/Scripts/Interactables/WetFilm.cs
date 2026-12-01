using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 擦拭後地面的濕潤層（2026-11-18 使用者要求）：擦拭步驟中擦到哪一格，那一格就出現一層半透明亮面濕痕，
    /// 邊緣不規則、帶擦拭紋；之後依設定乾掉（淡出）。
    ///   - 清水：無色水痕（地面稍微變暗＋反光），擦完幾秒後乾掉（dryDelay）
    ///   - 漂白水：淡黃，保留到 P6_0（keepUntilStep），對應「確保表面有漂白水覆蓋保持濕潤，等待 10 分鐘」
    /// 由擦拭步驟上的 WetFilmStep 開關「顯示中」；同一個 WipeZone 可給多層濕潤層用（清水、漂白水各一層），
    /// 只有顯示中的那層會跟著擦拭出現。WipeZone 重設（上一步、重來、重新進入擦拭步驟）時清空。
    ///
    /// 外觀是一張平放的 Quad，材質為 URP Lit 半透明高光澤（保留高光，看起來濕）；形狀遮罩是執行期產生的貼圖：
    /// 每格擦拭進度（0～1）雙線性內插成柔和的團塊，再用雜訊把邊界打亂並加上擦拭方向的紋路。
    /// </summary>
    [RequireComponent(typeof(MeshRenderer))]
    public class WetFilm : MonoBehaviour
    {
        [SerializeField] private WipeZone zone;
        [Tooltip("遮罩貼圖解析度（正方形）")]
        [SerializeField] private int resolution = 96;
        [Tooltip("擦到一格後濕痕浮現所需秒數")]
        [SerializeField] private float revealDuration = 0.4f;

        [Header("乾掉")]
        [Tooltip("擦拭步驟完成後幾秒開始乾。小於 0 = 不自動乾（改由下方步驟決定）")]
        [SerializeField] private float dryDelay = -1f;
        [Tooltip("保留到進入這個步驟（含之後）才開始乾。留空 = 不依步驟。" +
                 "漂白水：2026-11-18 使用者要求保留到 P6_0（Phase6 Step0_Timer，去活性完成）")]
        [SerializeField] private StepController keepUntilStep;
        [Tooltip("乾掉（淡出）所需秒數")]
        [SerializeField] private float dryDuration = 3f;

        [Header("形狀")]
        [Tooltip("邊界不規則程度（格子單位）")]
        [SerializeField] private float edgeNoise = 0.3f;
        [Tooltip("濕痕內擦拭紋的深淺（0 = 均勻）")]
        [SerializeField, Range(0f, 1f)] private float streakStrength = 0.15f;
        [SerializeField] private int seed = 7;

        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

        private MeshRenderer _renderer;
        private Texture2D _texture;
        private Color32[] _pixels;
        private float[] _target;
        private float[] _current;
        // 每個貼圖像素對應的格子座標（格中心為整數）與雜訊
        private float[] _cellX, _cellY, _edge, _streak;
        private bool _prepared;
        private bool _revealing;
        private float _dryStart = -1f;
        private float _dryFactor = 1f;
        private bool _dirty;

        private int Columns => zone.Columns;
        private int Rows => zone.Rows;

        private void Awake()
        {
            _renderer = GetComponent<MeshRenderer>();
            _renderer.enabled = false;
            int count = zone.Columns * zone.Rows;
            _target = new float[count];
            _current = new float[count];
            _texture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false, false)
            {
                name = name + "_Mask",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            _pixels = new Color32[resolution * resolution];
            // renderer.material 產生此物件專用的材質實例，不影響共用材質
            _renderer.material.SetTexture(BaseMapId, _texture);
        }

        private void OnEnable()
        {
            zone.CellCleaned += OnCellCleaned;
            zone.ZoneReset += Clear;
        }

        private void OnDisable()
        {
            zone.CellCleaned -= OnCellCleaned;
            zone.ZoneReset -= Clear;
        }

        /// <summary>擦拭步驟進入時開啟、離開時關閉（WetFilmStep 呼叫）。</summary>
        public void SetRevealing(bool revealing)
        {
            _revealing = revealing;
            if (revealing)
            {
                _dryStart = -1f;
                _dryFactor = 1f;
                return;
            }
            // 沒擦完就離開（上一步）：清掉，回來重擦時重新出現；擦完才進入乾掉流程
            if (!zone.IsComplete) Clear();
            else if (dryDelay >= 0f) _dryStart = Time.time + dryDelay;
        }

        private void OnCellCleaned(int index)
        {
            if (!_revealing || index < 0 || index >= _target.Length) return;
            _target[index] = 1f;
            _renderer.enabled = true;
            _dirty = true;
        }

        /// <summary>清空（WipeZone 重設、沒擦完就離開、乾完）。</summary>
        public void Clear()
        {
            if (_target == null) return;
            for (int i = 0; i < _target.Length; i++) _target[i] = _current[i] = 0f;
            _dryStart = -1f;
            _dryFactor = 1f;
            _renderer.enabled = false;
        }

        private void Update()
        {
            if (!_renderer.enabled) return;

            if (keepUntilStep != null && _dryStart < 0f && !_revealing && HasReached(keepUntilStep))
                _dryStart = Time.time;

            if (_dryStart >= 0f && Time.time >= _dryStart)
            {
                _dryFactor = 1f - (Time.time - _dryStart) / Mathf.Max(0.01f, dryDuration);
                if (_dryFactor <= 0f)
                {
                    Clear();
                    return;
                }
                _dirty = true;
            }

            float step = Time.deltaTime / Mathf.Max(0.01f, revealDuration);
            for (int i = 0; i < _current.Length; i++)
            {
                if (Mathf.Approximately(_current[i], _target[i])) continue;
                _current[i] = Mathf.MoveTowards(_current[i], _target[i], step);
                _dirty = true;
            }

            if (_dirty) Rebuild();
        }

        private static bool HasReached(StepController step)
        {
            var manager = TutorialManager.Instance;
            if (manager == null) return false;
            return manager.CurrentPhase != null && manager.CurrentPhase.CurrentStep == step || manager.HasPassed(step);
        }

        /// <summary>貼圖像素 → 擦拭區格子座標，並先算好邊界雜訊與擦拭紋（只算一次）。</summary>
        private void Prepare()
        {
            _prepared = true;
            int n = resolution * resolution;
            _cellX = new float[n];
            _cellY = new float[n];
            _edge = new float[n];
            _streak = new float[n];
            Vector2 size = zone.ZoneSize;
            float cellW = size.x / Columns, cellH = size.y / Rows;
            var rng = new System.Random(seed);
            float ox = (float)rng.NextDouble() * 100f, oy = (float)rng.NextDouble() * 100f;
            for (int y = 0; y < resolution; y++)
            for (int x = 0; x < resolution; x++)
            {
                int k = y * resolution + x;
                // Quad 的 UV (0~1) 對應本地座標 -0.5~0.5（XY 平面），換到擦拭區本地座標（XZ 平面）
                var local = new Vector3((x + 0.5f) / resolution - 0.5f, (y + 0.5f) / resolution - 0.5f, 0f);
                Vector3 zoneLocal = zone.transform.InverseTransformPoint(transform.TransformPoint(local));
                _cellX[k] = (zoneLocal.x + size.x * 0.5f) / cellW - 0.5f;
                _cellY[k] = (zoneLocal.z + size.y * 0.5f) / cellH - 0.5f;
                // 以公尺為單位取雜訊，大小不受貼圖解析度影響：邊界團塊約 8 cm，擦拭紋沿擦拭區 X 方向拉長
                float wx = zoneLocal.x, wz = zoneLocal.z;
                _edge[k] = (Mathf.PerlinNoise(ox + wx * 12f, oy + wz * 12f) - 0.5f) * 2f;
                _streak[k] = Mathf.PerlinNoise(ox + wx * 3f, oy + 50f + wz * 45f);
            }
        }

        private float Cell(int cx, int cy) =>
            cx < 0 || cy < 0 || cx >= Columns || cy >= Rows ? 0f : _current[cy * Columns + cx];

        private void Rebuild()
        {
            _dirty = false;
            if (!_prepared) Prepare();
            float streakFloor = 1f - streakStrength;
            for (int k = 0; k < _pixels.Length; k++)
            {
                float cx = _cellX[k], cy = _cellY[k];
                int x0 = Mathf.FloorToInt(cx), y0 = Mathf.FloorToInt(cy);
                float fx = cx - x0, fy = cy - y0;
                float m = Mathf.Lerp(Mathf.Lerp(Cell(x0, y0), Cell(x0 + 1, y0), fx),
                                     Mathf.Lerp(Cell(x0, y0 + 1), Cell(x0 + 1, y0 + 1), fx), fy);
                // m = 0.5 等高線是擦過與沒擦過的交界；加雜訊打亂，約 1/3 格寬的柔和邊緣
                float a = Mathf.Clamp01((m - 0.5f + _edge[k] * edgeNoise * 0.5f) * 3f + 0.5f);
                if (a > 0f) a *= streakFloor + streakStrength * _streak[k];
                _pixels[k] = new Color32(255, 255, 255, (byte)(a * _dryFactor * 255f));
            }
            _texture.SetPixels32(_pixels);
            _texture.Apply(false);
        }

        private void OnDestroy()
        {
            if (_texture != null) Destroy(_texture);
        }
    }
}
