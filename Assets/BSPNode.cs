using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class BSPNode
{
    public enum Axis
    {
        X, Y, Z
    }

    public Axis axis;
    public float splitValue;
    public BSPNode leftChild;
    public BSPNode rightChild;
    public List<BSPZoneData> zones;

    public bool IsLeaf => leftChild == null && rightChild == null;

    public BSPNode()
    {
        zones = new List<BSPZoneData>();
    }

    public BSPZoneData FindZone(Vector3 point)
    {
        if (IsLeaf)
        {
            if (zones.Count == 0)
                return null;

            if (zones.Count == 1)
                return zones[0];

            BSPZoneData bestZone = zones[0];
            int highestPriority = bestZone.Priority;

            for (int i = 1; i < zones.Count; i++)
            {
                if (zones[i].Priority > highestPriority)
                {
                    bestZone = zones[i];
                    highestPriority = zones[i].Priority;
                }
            }
            return bestZone;
        }

        float pointValue = GetAxisValue(point, axis);
        if (pointValue < splitValue)
            return leftChild?.FindZone(point);
        else
            return rightChild?.FindZone(point);
    }


    private float GetAxisValue(Vector3 point, Axis axis)
    {
        switch (axis)
        {
            case Axis.X: return point.x;
            case Axis.Y: return point.y;
            case Axis.Z: return point.z;
            default: return 0f;
        }
    }
}