using Ace.Tutorial;
using Oculus.Interaction;
using UnityEngine;

public class WipeBox : MonoBehaviour
{
    Transform target;
    Grabbable targetGrabbable;
    WipeZone manager;

    public int num {  get; private set; }

    public void Init(WipeZone _manager, Transform _target, int _num)
    {
        manager = _manager;
        num = _num;
        SetTarget(_target);
    }

    public void SetTarget(Transform _target)
    {
        target = _target;
        targetGrabbable = _target != null ? _target.GetComponent<Grabbable>() : null;
    }

    // 用 Stay 而非 Enter：由外向內模式下內圈先被碰到時會被拒絕，停留期間外圈完成後要能重新判定
    private void OnTriggerStay(Collider other)
    {
        if (other.transform != target || !IsTargetHeld()) return;
        manager.Clean(this);
    }

    // 必須拿在手上擦才算；掉落或滑進格子不算
    private bool IsTargetHeld() =>
        targetGrabbable == null || (targetGrabbable.isActiveAndEnabled && targetGrabbable.SelectingPointsCount > 0);
}
