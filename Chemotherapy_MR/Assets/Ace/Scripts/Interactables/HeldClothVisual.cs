using Oculus.Interaction;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 拿在手上時才開 Unity 布料模擬的外觀（2026-11-12 使用者要求改成布料物理）。
    /// 互動判定（碰撞體、Grabbable、穿戴、擦拭、倒水目標、放置）都留在原本的物件上，這裡只處理外觀，
    /// 所以不影響任何步驟判定；放下時關掉模擬，平常不耗效能。
    ///
    /// 用在隔離衣：restVisual 是桌上摺好的那包；拿起時隱藏它，改顯示 cloth 所在的整件隔離衣從手上垂下
    /// （hangUpright：衣服保持直立、正面朝向學員），沒穿就放手時變回摺好的那包。
    /// restVisual 留空則 cloth 本身就是平常的外觀（拿起才開模擬）。
    /// 每個布料頂點能離開原形狀多遠（固定範圍）由安裝工具寫進 Cloth.coefficients。
    /// Cloth 只靠網格的邊連結頂點，網格必須是一整塊相連的布：不相連的部分會各自掉落（袖口分離、
    /// 多層摺疊布裂開都是這個原因）。摺好的抹布因此改用 HeldClothDroop。
    /// </summary>
    public class HeldClothVisual : MonoBehaviour
    {
        [Tooltip("掛 Cloth 的外觀（SkinnedMeshRenderer）")]
        [SerializeField] private Cloth cloth;
        [Tooltip("平常顯示、拿起時隱藏的外觀；留空表示 cloth 本身就是平常的外觀")]
        [SerializeField] private GameObject restVisual;
        [Tooltip("拿起時布料保持直立並轉向學員（垂掛的衣服）；不勾則跟著物件轉")]
        [SerializeField] private bool hangUpright;
        [Tooltip("垂掛時衣領相對手持物件的世界座標位移")]
        [SerializeField] private Vector3 hangOffset = new(0f, 0.03f, 0f);

        public bool IsHeld => _held;

        private Grabbable _grabbable;
        private Transform _clothTransform;
        private bool _held;
        private bool _dirty;

        private void Awake()
        {
            _grabbable = GetComponent<Grabbable>();
            if (cloth != null) _clothTransform = cloth.transform;
            Apply(false);
        }

        // 穿戴後物件被隱藏、上一步還原等情況：停用中不改子物件（父物件正在停用時切換會出錯），
        // 下次啟用後的第一個 LateUpdate 再依手持狀態重設
        private void OnDisable() => _dirty = true;

        private void LateUpdate()
        {
            bool held = _grabbable != null && _grabbable.isActiveAndEnabled && _grabbable.SelectingPointsCount > 0;
            if (held != _held || _dirty)
            {
                _dirty = false;
                Apply(held);
            }
            if (_held && hangUpright) AlignHanging();
        }

        private void Apply(bool held)
        {
            _held = held;
            if (cloth == null) return;
            if (restVisual != null)
            {
                restVisual.SetActive(!held);
                cloth.gameObject.SetActive(held);
            }
            if (held && hangUpright) AlignHanging();
            // 重新啟用會從原形狀開始模擬；關掉時 SkinnedMeshRenderer 顯示原形狀
            cloth.enabled = held;
            if (held) cloth.ClearTransformMotion();
        }

        private void AlignHanging()
        {
            Vector3 toViewer = Vector3.forward;
            var cam = Camera.main;
            if (cam != null)
            {
                toViewer = Vector3.ProjectOnPlane(cam.transform.position - transform.position, Vector3.up);
                if (toViewer.sqrMagnitude < 1e-4f) toViewer = Vector3.ProjectOnPlane(-cam.transform.forward, Vector3.up);
            }
            if (toViewer.sqrMagnitude < 1e-4f) toViewer = Vector3.forward;
            // 衣服模型正面是 +Z：轉向學員，只保留水平朝向，維持直立垂掛
            _clothTransform.SetPositionAndRotation(transform.position + hangOffset,
                Quaternion.LookRotation(toViewer.normalized, Vector3.up));
        }
    }
}
