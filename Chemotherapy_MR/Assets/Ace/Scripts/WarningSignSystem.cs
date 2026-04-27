using Ace.Tutorial;
using UnityEngine;

public class WarningSignSystem : MonoBehaviour
{
    [SerializeField] private Phase1_InitialResponse phase1;

    Rigidbody rigi;

    [SerializeField]
    Transform targetPlace;

    private void Awake()
    {
        rigi = GetComponent<Rigidbody>();
    }

    private void OnTriggerEnter(Collider other)
    {
        // 可加 tag 或 layer 過濾，確保只有警告牌物件才觸發
        if (other.CompareTag("WarningSign"))
        {
            phase1.NotifyWarningSignPlaced(this.gameObject);
            ObjectSetDone();
        }
            
    }

    void ObjectSetDone()
    {
        this.GetComponent<Collider>().enabled = false;
        rigi.isKinematic = true;
        transform.position = targetPlace.position;
        transform.rotation = targetPlace.rotation;
    }
}
