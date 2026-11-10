namespace Ace.Tutorial
{
    public interface IStepLifecycle
    {
        void OnStepEnter(StepEnterMode mode);
        void OnStepExit();
    }
}
