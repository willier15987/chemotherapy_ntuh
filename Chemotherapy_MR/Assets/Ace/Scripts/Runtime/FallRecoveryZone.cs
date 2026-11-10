using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 掛在 y &lt; 0 的 Trigger Collider 上。
    /// 物件穿透地板進入此區域時自動歸位至最後合法位置。
    /// 上層地板（y ≈ 0）不掛此腳本，使用者自行撿起。
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class FallRecoveryZone : MonoBehaviour
    {
        private void Awake()
        {
            var col = GetComponent<Collider>();
            col.isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            RuntimeObjectState.RecoverToLegalPose(other.attachedRigidbody != null
                ? other.attachedRigidbody.gameObject
                : other.gameObject);
        }
    }
}
