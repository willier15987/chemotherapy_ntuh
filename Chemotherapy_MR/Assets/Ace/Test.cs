using UnityEngine;

public class Test : MonoBehaviour
{
    [SerializeField]
    LineRenderer line;

    [SerializeField]
    Transform[] coners;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        line.positionCount = 4;    
    }

    // Update is called once per frame
    void Update()
    {
        if(coners.Length > 0)
        {
            line.positionCount = coners.Length;
        }

        for(int i = 0; i < line.positionCount; i++)
        {
            line.SetPosition(i, coners[i].position);
        }
    }
}
