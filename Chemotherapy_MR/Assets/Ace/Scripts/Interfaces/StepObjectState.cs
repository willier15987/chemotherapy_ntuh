using UnityEngine;

namespace Ace.Tutorial
{
    public struct StepObjectState
    {
        public bool       activeSelf;
        public Transform  parent;
        public Vector3    localPosition;
        public Quaternion localRotation;
        public Vector3    localScale;

        public bool       hasRigidbody;
        public bool       isKinematic;
        public Vector3    linearVelocity;
        public Vector3    angularVelocity;

        public bool       hasGrabbable;
        public bool       grabbableEnabled;
        public bool       interactionLocked;
        public Behaviour[] interactables;
        public bool[]      interactableEnabled;
        public bool        hasModelState;
        public int         modelState;
    }
}
