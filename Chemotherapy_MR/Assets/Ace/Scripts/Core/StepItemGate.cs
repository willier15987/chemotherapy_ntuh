using System.Collections.Generic;
using Oculus.Interaction;
using Oculus.Interaction.HandGrab;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 非本步驟的物品拿不起來（2026-11-26 使用者要求：桌子拿掉，所有物品一開始都在器材箱裡，只有目前步驟用得到的拿得起來）。
    ///
    /// 用 ISDK 的 interactor filter 擋「開始抓取」，不改 Grabbable／Interactable 的啟用狀態：
    /// 鎖定、快照還原、地板回復都會改啟用狀態，共用同一組開關會互相覆蓋。
    /// 已經拿在手上的不會被搶走，放手後才拿不回來。
    ///
    /// 「本步驟的物品」＝目前步驟 Handler 回報的 GetTrackedObjects（同一份清單也決定上一步快照），不需逐步設定。
    /// 開課面板開著、結訓畫面時一律拿不起來。
    /// </summary>
    public sealed class StepItemGate : MonoBehaviour, IGameObjectFilter
    {
        /// <summary>
        /// 為會被步驟用到的可抓取物品加上過濾器（TutorialManager.Start 呼叫）。
        /// 同一件物品可能被好幾個步驟用到（繩捲、警示牌），已裝過的略過。
        /// </summary>
        public static void Install(IEnumerable<GameObject> items)
        {
            foreach (var item in items)
            {
                if (item == null || item.GetComponent<Grabbable>() == null || item.GetComponent<StepItemGate>() != null) continue;
                var gate = item.AddComponent<StepItemGate>();
                var filters = new List<IGameObjectFilter> { gate };
                foreach (var interactable in RuntimeObjectState.GetOwnedInteractables(item))
                    Inject(interactable, filters);
            }
        }

        public bool Filter(GameObject interactor)
        {
            var manager = TutorialManager.Instance;
            return manager != null && manager.IsUsableNow(gameObject);
        }

        /// <summary>
        /// InjectOptionalInteractorFilters 在 ISDK 的泛型基底類別上，只能依具體型別呼叫。
        /// 它會取代原本的過濾器清單：課程物品目前都沒有設定過濾器，編輯器中有的話報錯，避免默默蓋掉。
        /// </summary>
        private static void Inject(Behaviour interactable, List<IGameObjectFilter> filters)
        {
#if UNITY_EDITOR
            var existing = new UnityEditor.SerializedObject(interactable).FindProperty("_interactorFilters");
            if (existing != null && existing.arraySize > 0)
                Debug.LogError($"[StepItemGate] {interactable.name} 的 {interactable.GetType().Name} 已有 interactor filter，" +
                               "步驟物品過濾器會取代它，請改成合併。", interactable);
#endif
            switch (interactable)
            {
                case HandGrabInteractable handGrab: handGrab.InjectOptionalInteractorFilters(filters); break;
                case GrabInteractable grab: grab.InjectOptionalInteractorFilters(filters); break;
                case DistanceHandGrabInteractable distanceHandGrab: distanceHandGrab.InjectOptionalInteractorFilters(filters); break;
                case DistanceGrabInteractable distanceGrab: distanceGrab.InjectOptionalInteractorFilters(filters); break;
                default:
                    Debug.LogError($"[StepItemGate] 不支援 {interactable.GetType().Name}（{interactable.name}），" +
                                   "非本步驟時仍拿得起來；請在 StepItemGate.Inject 加上這個型別。", interactable);
                    break;
            }
        }
    }
}
