using System.Collections.Generic;
using UnityEngine;
using Oculus.Interaction;

namespace Ace.Tutorial
{
    /// <summary>
    /// 統一處理通用物件狀態的 Capture / Restore / Lock / LegalPose。
    /// 供 StepController、Handler、FallRecoveryZone 共用。
    /// </summary>
    public static class RuntimeObjectState
    {
        // ── 快照 ──────────────────────────────────────────────

        public static StepObjectState Capture(GameObject obj)
        {
            var rb = obj.GetComponent<Rigidbody>();
            var grabbable = obj.GetComponent<Grabbable>();
            var holder = GetOrAddHolder(obj);
            var interactables = GetOwnedInteractables(obj);
            // 初始固定物也不能透過仍啟用的 HandGrab 選取已停用的 Grabbable。
            if (grabbable != null && !grabbable.enabled)
                foreach (var interactable in interactables) interactable.enabled = false;
            var enabled = new bool[interactables.Length];
            for (int i = 0; i < interactables.Length; i++) enabled[i] = interactables[i].enabled;
            var model = obj.GetComponent<ModelStateController>();

            // 手持中 ISDK 會暫時把剛體設為 kinematic，不應記成物件本身的狀態。
            // 未啟用過的 Grabbable 內部清單尚未建立，讀 SelectingPointsCount 會拋例外，須先檢查啟用狀態
            bool held = grabbable != null && grabbable.isActiveAndEnabled && grabbable.SelectingPointsCount > 0;

            return new StepObjectState
            {
                activeSelf       = obj.activeSelf,
                parent           = obj.transform.parent,
                localPosition    = obj.transform.localPosition,
                localRotation    = obj.transform.localRotation,
                localScale       = obj.transform.localScale,

                hasRigidbody     = rb != null,
                isKinematic      = rb != null && rb.isKinematic && !held,
                linearVelocity   = rb != null ? rb.linearVelocity : Vector3.zero,
                angularVelocity  = rb != null ? rb.angularVelocity : Vector3.zero,

                hasGrabbable     = grabbable != null,
                grabbableEnabled = grabbable != null && grabbable.enabled,
                interactionLocked = holder.InteractionLocked,
                interactables = interactables,
                interactableEnabled = enabled,
                hasModelState = model != null,
                modelState = model != null ? model.CurrentState : 0
            };
        }

        public static void Restore(GameObject obj, StepObjectState state)
        {
            // 先取消真實／模擬手持，避免重定位後舊抓取點或 SDK 鎖再覆寫姿態。
            DisableGrab(obj);
            obj.SetActive(state.activeSelf);
            obj.transform.SetParent(state.parent, false);
            obj.transform.localPosition = state.localPosition;
            obj.transform.localRotation = state.localRotation;
            obj.transform.localScale    = state.localScale;
            var model = obj.GetComponent<ModelStateController>();
            if (state.hasModelState && model != null) model.ShowState(state.modelState);

            var rb = obj.GetComponent<Rigidbody>();
            if (state.hasRigidbody && rb != null)
            {
                rb.isKinematic    = state.isKinematic;
                rb.position = obj.transform.position;
                rb.rotation = obj.transform.rotation;
                if (!rb.isKinematic)
                {
                    rb.linearVelocity  = state.linearVelocity;
                    rb.angularVelocity = state.angularVelocity;
                }
            }

            var grabbable = obj.GetComponent<Grabbable>();
            if (state.hasGrabbable && grabbable != null)
                grabbable.enabled = state.grabbableEnabled;
            if (state.interactables != null && state.interactableEnabled != null)
                for (int i = 0; i < state.interactables.Length; i++)
                    if (state.interactables[i] != null && i < state.interactableEnabled.Length)
                        state.interactables[i].enabled = state.interactableEnabled[i] &&
                            !state.interactionLocked && (!state.hasGrabbable || state.grabbableEnabled);

            // 依快照還原，不強制解鎖：原本就固定或不可抓取的物件維持原狀
            if (state.interactionLocked)
                LockInteraction(obj);
            else
                GetOrAddHolder(obj).SetInteractionLocked(false);
        }

        // ── 互動鎖定 ──────────────────────────────────────────

        public static void LockInteraction(GameObject obj)
        {
            if (obj == null) return;
            var holder = GetOrAddHolder(obj);
            holder.SetInteractionLocked(true);
            // Cancel 可能還原 SDK 的剛體狀態，必須先取消，再設定固定狀態。
            DisableGrab(obj);
            var rb = obj.GetComponent<Rigidbody>();
            if (rb != null) rb.isKinematic = true;
        }

        public static void UnlockInteraction(GameObject obj)
        {
            if (obj == null) return;
            var holder = GetOrAddHolder(obj);
            holder.SetInteractionLocked(false);

            var grabbable = obj.GetComponent<Grabbable>();
            bool held = grabbable != null && grabbable.isActiveAndEnabled &&
                grabbable.SelectingPointsCount > 0;
            var rb = obj.GetComponent<Rigidbody>();
            // 擦拭完成時可能仍拿著物品；跨入丟棄等下一步時，
            // 保留 ISDK 的手持 kinematic 鎖，交給放手事件恢復重力。
            if (rb != null && !held) rb.isKinematic = false;

            if (grabbable != null) grabbable.enabled = true;
            foreach (var interactable in GetOwnedInteractables(obj)) interactable.enabled = true;
        }

        // ── 合法位置 ──────────────────────────────────────────

        public static void MarkLegalPose(GameObject obj)
        {
            if (obj == null) return;
            // 步驟可能在手持中自動推進；不要把空中的手持位置覆寫成掉落回復點。
            var grabbable = obj.GetComponent<Grabbable>();
            if (grabbable != null && grabbable.isActiveAndEnabled && grabbable.SelectingPointsCount > 0) return;
            var holder = GetOrAddHolder(obj);
            holder.SetLegalPose(Capture(obj));
        }

        /// <summary>目前記錄的合法位置；沒有記錄時回傳 false。</summary>
        public static bool TryGetLegalPose(GameObject obj, out StepObjectState state)
        {
            var holder = obj != null ? obj.GetComponent<RuntimeObjectStateHolder>() : null;
            state = holder != null ? holder.LastLegalState : default;
            return holder != null && holder.HasLegalPose;
        }

        /// <summary>直接指定合法位置（上一步還原時把回復點還原成進入該步驟當下的紀錄）。</summary>
        public static void SetLegalPose(GameObject obj, StepObjectState state)
        {
            if (obj == null) return;
            GetOrAddHolder(obj).SetLegalPose(state);
        }

        public static void RecoverToLegalPose(GameObject obj)
        {
            if (obj == null) return;
            var holder = obj.GetComponent<RuntimeObjectStateHolder>();
            if (holder == null || !holder.HasLegalPose) return;
            var model = obj.GetComponent<ModelStateController>();
            int currentModelState = model != null ? model.CurrentState : 0;
            Restore(obj, holder.LastLegalState);
            // 掉落只回復放置姿態，不把已封好的袋子回退成開口狀態。
            if (model != null) model.ShowState(currentModelState);
        }

        // ── 內部工具 ──────────────────────────────────────────

        /// <summary>屬於這個物件（同一個剛體）的 ISDK 互動元件。箱子與其內容物各有剛體，不會互相包含。</summary>
        public static Behaviour[] GetOwnedInteractables(GameObject obj)
        {
            var body = obj.GetComponent<Rigidbody>();
            var result = new List<Behaviour>();
            foreach (var component in obj.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (component == null || component is not IInteractable) continue;
                if (body != null ? component.GetComponentInParent<Rigidbody>(true) == body : component.gameObject == obj)
                    result.Add(component);
            }
            return result.ToArray();
        }

        private static void DisableGrab(GameObject obj)
        {
            foreach (var interactable in GetOwnedInteractables(obj)) interactable.enabled = false;
            var grabbable = obj.GetComponent<Grabbable>();
            if (grabbable != null) grabbable.enabled = false;
        }

        private static RuntimeObjectStateHolder GetOrAddHolder(GameObject obj)
        {
            var holder = obj.GetComponent<RuntimeObjectStateHolder>();
            if (holder == null)
                holder = obj.AddComponent<RuntimeObjectStateHolder>();
            return holder;
        }
    }
}
