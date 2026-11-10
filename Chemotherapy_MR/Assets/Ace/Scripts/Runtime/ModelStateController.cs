using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>同一互動根物件下切換外觀，保留抓取與步驟引用。</summary>
    public class ModelStateController : MonoBehaviour
    {
        [SerializeField] private GameObject[] states;
        [SerializeField] private Collider[] openColliders;
        [SerializeField] private Collider closedCollider;
        public int CurrentState { get; private set; }

        private void Awake() => ShowState(CurrentState);

        public void ShowState(int index)
        {
            if (states == null || states.Length == 0) return;
            CurrentState = Mathf.Clamp(index, 0, states.Length - 1);
            for (int i = 0; i < states.Length; i++)
                if (states[i] != null) states[i].SetActive(i == CurrentState);
            bool closed = CurrentState == states.Length - 1;
            if (openColliders != null)
                foreach (var collider in openColliders)
                    if (collider != null) collider.enabled = !closed;
            if (closedCollider != null) closedCollider.enabled = closed;
        }
    }
}
