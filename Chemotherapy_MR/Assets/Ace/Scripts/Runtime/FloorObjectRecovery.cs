using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>教具放手落地停穩後回到合法位置；手持擦拭及已鎖定物件不受影響。</summary>
    [RequireComponent(typeof(Collider))]
    public class FloorObjectRecovery : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float settledDelay = 0.75f;
        [SerializeField, Min(0f)] private float settledSpeed = 0.08f;

        private readonly Dictionary<Rigidbody, float> _contacts = new();
        private readonly List<Rigidbody> _remove = new();

        private void OnCollisionEnter(Collision collision) => Track(collision.rigidbody);
        private void OnCollisionStay(Collision collision) => Track(collision.rigidbody);
        private void OnCollisionExit(Collision collision)
        {
            if (collision.rigidbody != null) _contacts.Remove(collision.rigidbody);
        }

        private void Track(Rigidbody body)
        {
            if (CanRecover(body) && !_contacts.ContainsKey(body))
                _contacts.Add(body, Time.fixedTime);
        }

        private static bool CanRecover(Rigidbody body)
        {
            if (body == null || !body.gameObject.activeInHierarchy || body.isKinematic) return false;
            var grabbable = body.GetComponent<Grabbable>();
            if (grabbable == null || !grabbable.isActiveAndEnabled || grabbable.SelectingPointsCount > 0) return false;
            var state = body.GetComponent<RuntimeObjectStateHolder>();
            return state != null && state.HasLegalPose && !state.InteractionLocked;
        }

        private void FixedUpdate()
        {
            _remove.Clear();
            // 睡眠剛體不會持續送 CollisionStay，因此用接觸紀錄計時。
            foreach (var pair in _contacts)
            {
                var body = pair.Key;
                if (!CanRecover(body)) { _remove.Add(body); continue; }
                if (body.linearVelocity.sqrMagnitude > settledSpeed * settledSpeed)
                {
                    _remove.Add(body); // 下一筆 Stay 重新開始計時。
                    continue;
                }
                if (Time.fixedTime - pair.Value >= settledDelay)
                    _remove.Add(body);
            }

            foreach (var body in _remove)
            {
                bool settled = CanRecover(body)
                    && body.linearVelocity.sqrMagnitude <= settledSpeed * settledSpeed
                    && Time.fixedTime - _contacts[body] >= settledDelay;
                _contacts.Remove(body);
                if (!settled) continue;
                RuntimeObjectState.RecoverToLegalPose(body.gameObject);
                // 合法位置可能記錄於「吸附鎖定」當下；掉落的是目前可操作的物件，
                // 回去後仍須能拿起，不能連舊的鎖定／隱藏狀態一起恢復。
                body.gameObject.SetActive(true);
                RuntimeObjectState.UnlockInteraction(body.gameObject);
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        private void OnDisable() => _contacts.Clear();
    }
}
