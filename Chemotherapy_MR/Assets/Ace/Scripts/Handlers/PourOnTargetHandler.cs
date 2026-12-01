using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 水瓶倒到指定目標後，目標材質變為 wetMaterial → 觸發完成。
    /// </summary>
    public class PourOnTargetHandler : MonoBehaviour, IStepHandler, IStepGuide
    {
        [SerializeField] private PourableBottle bottle;
        [Tooltip("要切換材質的物件（Renderer 在自身或子物件）")]
        [SerializeField] private GameObject target;
        [Tooltip("倒水射線要命中的 Collider。留空時依序找 target 自身/子物件，再往上找父物件。")]
        [SerializeField] private Collider targetCollider;
        [SerializeField] private Material dryMaterial;
        [SerializeField] private Material wetMaterial;

        public event Action OnComplete;

        /// <summary>瓶子沒拿著就標瓶子，拿著就標要倒的目標（標在目標的碰撞體上，例：瓶內液體 → 那個瓶子）。</summary>
        public void CollectGuideTargets(List<GuideTarget> targets)
        {
            if (bottle == null || target == null) return;
            Component aim = ResolveTargetCollider();
            if (aim == null) aim = target.transform;
            GuideUtil.ToolThenTarget(targets, bottle.gameObject, aim);
        }

        private Renderer _targetRenderer;

        public IEnumerable<GameObject> GetTrackedObjects()
        {
            if (bottle != null) yield return bottle.gameObject;
            if (target != null) yield return target;
            // 目標本體（如 cloth_sim 的父物件 cloth）可被拿起移動，也要納入快照
            var body = TargetBody();
            if (body != null && body != target) yield return body;
        }

        public void ResetState(StepEnterMode mode)
        {
            // Normal 時不還原材質（前一步的結果保留）
            if (mode == StepEnterMode.Previous || mode == StepEnterMode.Restart)
            {
                EnsureTargetRenderer();
                if (_targetRenderer != null && dryMaterial != null)
                    _targetRenderer.sharedMaterial = dryMaterial;
            }
        }

        public void OnStepEnter(StepEnterMode mode)
        {
            EnsureTargetRenderer();
            if (bottle != null && target != null)
            {
                // 器材擺放步驟會把瓶子與目標鎖在放置區。倒水前兩者都要解鎖：
                // 學員自然會拿起抹布 / 瓶子來接水，鎖住時會拿不動且浮在原處
                RuntimeObjectState.UnlockInteraction(bottle.gameObject);
                var body = TargetBody();
                if (body != null) RuntimeObjectState.UnlockInteraction(body);

                Collider col = ResolveTargetCollider();
                if (col == null)
                    Debug.LogError($"[PourOnTargetHandler] {name}: 找不到倒水目標 {target.name} 的 Collider，" +
                                   "倒水將不檢查是否對準。請在 targetCollider 指定。", this);
                bottle.SetTarget(col);
                bottle.OnPourStart.AddListener(HandlePoured);
            }
        }

        public void RequestComplete() { }

        public void OnStepExit()
        {
            if (bottle != null)
            {
                bottle.OnPourStart.RemoveListener(HandlePoured);
                bottle.SetTarget(null);
            }
        }

        private void HandlePoured()
        {
            EnsureTargetRenderer();
            if (_targetRenderer != null && wetMaterial != null)
                _targetRenderer.sharedMaterial = wetMaterial;
            OnComplete?.Invoke();
        }

        // 不用 ?? 串接：Unity 的「假 null」元件在編輯器中不會落到右側
        private Collider ResolveTargetCollider()
        {
            if (target == null) return null;
            if (targetCollider != null) return targetCollider;
            Collider col = target.GetComponentInChildren<Collider>();
            if (col == null) col = target.GetComponentInParent<Collider>();
            return col;
        }

        /// <summary>目標所屬的剛體物件（可被抓取移動的本體），例如 water → 水瓶 2、cloth_sim → cloth。</summary>
        private GameObject TargetBody()
        {
            Collider col = ResolveTargetCollider();
            if (col == null) return null;
            Rigidbody rb = col.attachedRigidbody;
            return rb != null ? rb.gameObject : null;
        }

        private void EnsureTargetRenderer()
        {
            if (_targetRenderer == null && target != null)
                _targetRenderer = target.GetComponent<Renderer>() ?? target.GetComponentInChildren<Renderer>();
        }
    }
}
