using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 跟著頭部水平位置與面向移動的身體錨點（胸口、腳邊），供 WearableItem 判定隔離衣、鞋套是否穿上。
    /// 只取頭部水平朝向，低頭、抬頭時錨點不會跟著上下擺動。
    /// </summary>
    public class BodyAnchor : MonoBehaviour
    {
        [Tooltip("CenterEyeAnchor")]
        [SerializeField] private Transform head;
        [Tooltip("相對眼睛的高度（負值往下）；勾選 fromFloor 時改為離地高度")]
        [SerializeField] private float height = -0.4f;
        [Tooltip("高度以地板（世界 y = 0）為基準，用於腳邊")]
        [SerializeField] private bool fromFloor;
        [Tooltip("往身體前方的距離（公尺）")]
        [SerializeField] private float forward = 0.1f;

        private void LateUpdate()
        {
            if (head == null) return;
            Vector3 facing = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (facing.sqrMagnitude < 1e-4f) facing = Vector3.ProjectOnPlane(head.up, Vector3.up);
            facing.Normalize();
            Vector3 position = head.position + facing * forward;
            position.y = fromFloor ? height : head.position.y + height;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(facing, Vector3.up));
        }
    }
}
