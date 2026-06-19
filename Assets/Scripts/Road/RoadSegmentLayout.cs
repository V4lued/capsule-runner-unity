using UnityEngine;

public class RoadSegmentLayout : MonoBehaviour
{
    [SerializeField] private Transform startPoint;
    [SerializeField] private Transform endPoint;

    public Transform StartPoint => startPoint != null ? startPoint : transform;
    public Transform EndPoint => endPoint != null ? endPoint : transform;

    private void Reset()
    {
        if (startPoint == null)
        {
            Transform foundStartPoint = transform.Find("StartPoint");
            if (foundStartPoint != null)
            {
                startPoint = foundStartPoint;
            }
        }

        if (endPoint == null)
        {
            Transform foundEndPoint = transform.Find("EndPoint");
            if (foundEndPoint != null)
            {
                endPoint = foundEndPoint;
            }
        }
    }
}
