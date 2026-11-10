using System.Collections.Generic;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 溢灑模型的擦除效果。
    /// 依 WipeZone 已擦掉的格子更新一張低解析度遮罩貼圖（每格一個像素），
    /// 搭配 Ace/SpillLiquid 或 Ace/SpillPowder shader，讓擦過的位置消失。
    ///
    /// 使用方式：
    ///   1. 掛在溢灑模型的根物件上，拖入對應的 WipeZone。
    ///   2. 模型的材質使用 Ace/SpillLiquid 或 Ace/SpillPowder。
    ///   3. WipeZone 勾選 hideCellVisuals，格子只負責判定。
    /// ResetZone()（上一步、重來）時遮罩會恢復，溢灑重新出現。
    /// </summary>
    public class SpillVisual : MonoBehaviour
    {
        [SerializeField] private WipeZone wipeZone;
        [Tooltip("擦掉一格後，該位置淡出所需秒數")]
        [SerializeField] private float fadeDuration = 0.3f;

        private static readonly int MaskId = Shader.PropertyToID("_SpillMask");
        private static readonly int WorldToZoneId = Shader.PropertyToID("_SpillWorldToZone");
        private static readonly int ZoneSizeId = Shader.PropertyToID("_SpillZoneSize");

        private readonly List<Material> _materials = new();
        private Texture2D _mask;
        private byte[] _pixels;
        private float[] _current;
        private float[] _target;
        private bool _animating;

        private void Awake()
        {
            int count = wipeZone.Columns * wipeZone.Rows;
            _current = new float[count];
            _target = new float[count];
            _pixels = new byte[count];

            _mask = new Texture2D(wipeZone.Columns, wipeZone.Rows, TextureFormat.R8, false, true)
            {
                name = $"{name}_SpillMask",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            // renderer.materials 會產生此物件專用的材質實例，不影響共用材質
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                _materials.AddRange(r.materials);

            Vector2 size = wipeZone.ZoneSize;
            foreach (var mat in _materials)
            {
                mat.SetTexture(MaskId, _mask);
                mat.SetVector(ZoneSizeId, new Vector4(size.x, size.y, 0f, 0f));
            }

            ResetMask();
        }

        private void OnEnable()
        {
            wipeZone.CellCleaned += HandleCellCleaned;
            wipeZone.ZoneReset += ResetMask;
            wipeZone.onWipeComplete.AddListener(HandleWipeComplete);
        }

        private void OnDisable()
        {
            wipeZone.CellCleaned -= HandleCellCleaned;
            wipeZone.ZoneReset -= ResetMask;
            wipeZone.onWipeComplete.RemoveListener(HandleWipeComplete);
        }

        private void OnDestroy()
        {
            foreach (var mat in _materials)
                Destroy(mat);
            Destroy(_mask);
        }

        private void LateUpdate()
        {
            Matrix4x4 worldToZone = wipeZone.transform.worldToLocalMatrix;
            foreach (var mat in _materials)
                mat.SetMatrix(WorldToZoneId, worldToZone);

            if (!_animating) return;

            float step = fadeDuration > 0f ? Time.deltaTime / fadeDuration : 1f;
            _animating = false;
            for (int i = 0; i < _current.Length; i++)
            {
                _current[i] = Mathf.MoveTowards(_current[i], _target[i], step);
                if (_current[i] != _target[i]) _animating = true;
            }
            UploadMask();
        }

        // ── WipeZone 事件 ─────────────────────────────────────

        private void HandleCellCleaned(int index)
        {
            _target[index] = 0f;
            _animating = true;
        }

        /// <summary>完成門檻可能小於 100%，完成時把剩下的格子一起淡出。</summary>
        private void HandleWipeComplete()
        {
            for (int i = 0; i < _target.Length; i++)
                _target[i] = 0f;
            _animating = true;
        }

        private void ResetMask()
        {
            for (int i = 0; i < _current.Length; i++)
                _current[i] = _target[i] = 1f;
            _animating = false;
            UploadMask();
        }

        private void UploadMask()
        {
            for (int i = 0; i < _current.Length; i++)
                _pixels[i] = (byte)Mathf.RoundToInt(_current[i] * 255f);
            _mask.SetPixelData(_pixels, 0);
            _mask.Apply(false);
        }
    }
}
