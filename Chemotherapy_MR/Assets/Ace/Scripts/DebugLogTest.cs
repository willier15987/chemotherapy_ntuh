using UnityEngine;

public class DebugLogTest : MonoBehaviour
{

    public void ShowLogOne()
    {
        Debug.Log("one!!!!");
    }

    public void ShowLogCustom(string _message)
    {
        Debug.Log(_message);
    }

    public void ShowWarningCustom(string _message)
    {
        Debug.LogWarning(_message);
    }

    public void ShowErrorCustom(string _message)
    {
        Debug.LogError(_message);
    }
}
