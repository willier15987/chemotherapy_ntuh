using System;
using System.Collections.Generic;
using UnityEngine;
using Oculus.Interaction;

namespace Ace.Tutorial
{
    /// <summary>
    /// 手持物件來回搖晃達指定次數後完成（漂白錠加水後搖勻）。
    /// 以速度方向反轉計次：移動或手腕轉動超過門檻、方向和上一下相反才算一下。
    /// 移動與轉動各自計數取較大者，同一下兩種都偵測到也只算一次；停手超過 resetAfter 秒重新計算。
    /// </summary>
    public class ShakeItemHandler : MonoBehaviour, IStepHandler, IStepGuide
    {
        [SerializeField] private GameObject item;
        [Tooltip("需要的擺動次數（甩過去、甩回來各算一下）")]
        [SerializeField] private int requiredShakes = 8;
        [Tooltip("移動速度門檻（公尺/秒）")]
        [SerializeField] private float minSpeed = 0.3f;
        [Tooltip("轉動速度門檻（度/秒），手腕來回轉也算搖晃")]
        [SerializeField] private float minAngularSpeed = 200f;
        [Tooltip("超過此秒數沒有新的擺動就從頭計算")]
        [SerializeField] private float resetAfter = 1.5f;

        [Header("搖勻換色（選填）")]
        [Tooltip("瓶內液體；搖晃時顏色依進度由 unmixedMaterial 漸變到 mixedMaterial，完成後換成 mixedMaterial")]
        [SerializeField] private Renderer liquidRenderer;
        [SerializeField] private Material unmixedMaterial;
        [SerializeField] private Material mixedMaterial;

        // 手部追蹤每幀有毫米級抖動，速度先低通再判斷，避免靜止拿著也被算成搖晃
        private const float SmoothingTime = 0.03f;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        public event Action OnComplete;

        private Grabbable _grabbable;
        private PourableBottle _pourable;
        private bool _listening;
        private bool _hasPose;
        private Vector3 _lastPos;
        private Quaternion _lastRot;
        private Vector3 _velocity;
        private Vector3 _angularVelocity;
        private ReversalCounter _linear;
        private ReversalCounter _angular;
        private float _lastShakeTime;
        private int _shownCount = -1;
        private Material _blend;

        private int Count => Mathf.Min(Mathf.Max(_linear.Count, _angular.Count), requiredShakes);

        public IEnumerable<GameObject> GetTrackedObjects()
        {
            if (item != null) yield return item;
        }

        /// <summary>還沒拿起就標要搖的瓶子；拿在手上時搖就好，不另外標示。</summary>
        public void CollectGuideTargets(List<GuideTarget> targets)
        {
            if (_listening && !GuideUtil.IsHeld(item)) GuideUtil.Add(targets, item);
        }

        public void ResetState(StepEnterMode mode)
        {
            // 回到這一步（或重來）時液體回到未搖勻；重來時更前面的加錠步驟會再換回清水
            if ((mode == StepEnterMode.Previous || mode == StepEnterMode.Restart) &&
                liquidRenderer != null && unmixedMaterial != null)
                liquidRenderer.sharedMaterial = unmixedMaterial;
        }

        public void OnStepEnter(StepEnterMode mode)
        {
            if (item == null) return;
            RuntimeObjectState.UnlockInteraction(item);
            _grabbable = item.GetComponent<Grabbable>();
            // 蓋著瓶蓋搖，傾斜時不該噴出倒水粒子
            _pourable = item.GetComponent<PourableBottle>();
            if (_pourable != null) _pourable.enabled = false;

            // 只在液體確實是未搖勻狀態時漸變（Debug 跳步進來可能還是清水，就不動它）
            if (liquidRenderer != null && unmixedMaterial != null && mixedMaterial != null &&
                liquidRenderer.sharedMaterial == unmixedMaterial)
            {
                _blend = new Material(unmixedMaterial) { name = unmixedMaterial.name + " (Shaking)" };
                liquidRenderer.sharedMaterial = _blend;
            }

            ResetCount();
            _hasPose = false;
            _shownCount = -1;
            _listening = true;
            UpdateProgress();
        }

        public void RequestComplete() { }

        public void OnStepExit()
        {
            _listening = false;
            if (_pourable != null) _pourable.enabled = true;
            // 沒搖完就離開（上一步、跳步、重來）：回到未搖勻
            if (_blend != null && liquidRenderer != null && liquidRenderer.sharedMaterial == _blend)
                liquidRenderer.sharedMaterial = unmixedMaterial;
            ReleaseBlend();
        }

        private void Update()
        {
            if (!_listening || item == null) return;
            if (!IsHeld())
            {
                _hasPose = false;
                return;
            }

            Transform t = item.transform;
            float dt = Time.deltaTime;
            if (!_hasPose || dt <= 0f)
            {
                _lastPos = t.position;
                _lastRot = t.rotation;
                _velocity = Vector3.zero;
                _angularVelocity = Vector3.zero;
                _hasPose = true;
                return;
            }

            Vector3 rawVelocity = (t.position - _lastPos) / dt;
            (t.rotation * Quaternion.Inverse(_lastRot)).ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f) angle -= 360f;
            Vector3 rawAngular = Mathf.Abs(angle) < 0.01f || float.IsNaN(axis.x) || float.IsInfinity(axis.x)
                ? Vector3.zero : axis * (angle / dt);
            _lastPos = t.position;
            _lastRot = t.rotation;

            float k = 1f - Mathf.Exp(-dt / SmoothingTime);
            _velocity = Vector3.Lerp(_velocity, rawVelocity, k);
            _angularVelocity = Vector3.Lerp(_angularVelocity, rawAngular, k);

            // 用 | 而非 ||：兩個計數器每幀都要更新方向
            bool shook = _linear.Feed(_velocity, minSpeed) | _angular.Feed(_angularVelocity, minAngularSpeed);
            if (shook) _lastShakeTime = Time.time;
            else if (Count > 0 && Time.time - _lastShakeTime > resetAfter) ResetCount();

            UpdateProgress();
            if (Count >= requiredShakes)
            {
                _listening = false;
                if (_blend != null && liquidRenderer != null) liquidRenderer.sharedMaterial = mixedMaterial;
                ReleaseBlend();
                OnComplete?.Invoke();
            }
        }

        private void ReleaseBlend()
        {
            if (_blend == null) return;
            Destroy(_blend);
            _blend = null;
        }

        private bool IsHeld() =>
            _grabbable != null && _grabbable.isActiveAndEnabled && _grabbable.SelectingPointsCount > 0;

        private void ResetCount()
        {
            _linear.Reset();
            _angular.Reset();
        }

        private void UpdateProgress()
        {
            int count = Count;
            if (count == _shownCount) return;
            _shownCount = count;
            InstructionPanel.Instance?.SetProgress($"搖晃進度 {count} / {requiredShakes}");
            if (_blend != null)
                _blend.SetColor(BaseColor, Color.Lerp(unmixedMaterial.GetColor(BaseColor),
                    mixedMaterial.GetColor(BaseColor), (float)count / requiredShakes));
        }

        private struct ReversalCounter
        {
            public int Count;
            private Vector3 _dir;
            private bool _hasDir;

            /// <summary>速度超過門檻時比對方向：和上一下相反（夾角大於 120°）算一下，大致同向則跟著更新方向。</summary>
            public bool Feed(Vector3 v, float threshold)
            {
                float speed = v.magnitude;
                if (speed < threshold) return false;
                Vector3 dir = v / speed;
                if (!_hasDir)
                {
                    _dir = dir;
                    _hasDir = true;
                    return false;
                }

                float dot = Vector3.Dot(dir, _dir);
                if (dot < -0.5f)
                {
                    _dir = dir;
                    Count++;
                    return true;
                }
                if (dot > 0.5f) _dir = dir;
                return false;
            }

            public void Reset()
            {
                Count = 0;
                _hasDir = false;
            }
        }
    }
}
