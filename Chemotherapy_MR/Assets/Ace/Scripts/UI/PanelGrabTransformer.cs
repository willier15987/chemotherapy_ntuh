using Oculus.Interaction;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 說明面板抓取把手：面板跟著抓取點自由移動（含高度），旋轉只繞垂直軸。
    /// 面板原本的仰角與滾轉保持不變，避免抓著轉動時面板歪掉。
    /// </summary>
    public class PanelGrabTransformer : MonoBehaviour, ITransformer
    {
        private IGrabbable _grabbable;
        private Vector3 _offsetInGrabYaw;
        private float _yawOffset;
        private float _pitch;
        private float _roll;

        public void Initialize(IGrabbable grabbable) => _grabbable = grabbable;

        public void BeginTransform()
        {
            Pose grab = _grabbable.GrabPoints[0];
            Transform target = _grabbable.Transform;
            float grabYaw = Yaw(grab.rotation);
            _offsetInGrabYaw = Quaternion.Inverse(Quaternion.Euler(0f, grabYaw, 0f)) * (target.position - grab.position);
            Vector3 euler = target.eulerAngles;
            _pitch = euler.x;
            _roll = euler.z;
            _yawOffset = Mathf.DeltaAngle(grabYaw, euler.y);
        }

        public void UpdateTransform()
        {
            Pose grab = _grabbable.GrabPoints[0];
            float grabYaw = Yaw(grab.rotation);
            Transform target = _grabbable.Transform;
            target.SetPositionAndRotation(
                grab.position + Quaternion.Euler(0f, grabYaw, 0f) * _offsetInGrabYaw,
                Quaternion.Euler(_pitch, grabYaw + _yawOffset, _roll));
        }

        public void EndTransform() { }

        private static float Yaw(Quaternion rotation)
        {
            Vector3 forward = Vector3.ProjectOnPlane(rotation * Vector3.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.ProjectOnPlane(rotation * Vector3.up, Vector3.up);
            return Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        }
    }
}
