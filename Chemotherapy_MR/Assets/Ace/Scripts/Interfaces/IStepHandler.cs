using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ace.Tutorial
{
    public interface IStepHandler
    {
        event Action OnComplete;

        IEnumerable<GameObject> GetTrackedObjects();
        void ResetState(StepEnterMode mode);
        void OnStepEnter(StepEnterMode mode);
        void RequestComplete();
        void OnStepExit();
    }
}
