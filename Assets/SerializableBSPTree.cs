using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public struct MatrixZonePair
{
    [SerializeField] public Matrix4x4 matrix;
    [SerializeField] public int zoneIndex;
}

[System.Serializable]
public struct SerializableBSPNode
{
    public enum Axis
    {
        X, Y, Z, MatrixChain, MatrixFinal, Zone
    }

    [SerializeField] public Axis axis;
    [SerializeField] public float splitValue;
    [SerializeField] public short leftChildIndex;
    [SerializeField] public short rightChildIndex;
#if BSP_DEBUG
    [SerializeField] public string boxName;
#endif

    public int matrixIndex => leftChildIndex;
    public int outsideChildIndex => rightChildIndex;
    public int zoneIndex => leftChildIndex;
}

[System.Serializable]
public class SerializableBSPTree
{
    [SerializeField] public SerializableBSPNode[] nodes;
    [SerializeField] public MatrixZonePair[] matrices;
    [SerializeField] public BSPZoneData[] zones;
    [SerializeField] public int rootIndex = -1;

    public BSPZoneData FindZone(Vector3 point)
    {
        if (nodes == null || rootIndex < 0 || rootIndex >= nodes.Length)
            return null;

#if BSP_DEBUG
        Debug.Log($"Starting zone lookup for point {point}");
#endif
        var result = FindZoneRecursive(point, rootIndex);
#if BSP_DEBUG
        Debug.Log($"Zone lookup result: {result?.name ?? "null"}");
#endif
        return result;
    }

    private BSPZoneData FindZoneRecursive(Vector3 point, int nodeIndex)
    {
        if (nodeIndex < 0 || nodeIndex >= nodes.Length)
        {
            //Debug.Log($"Invalid node index {nodeIndex}");
            return null;
        }

        SerializableBSPNode node = nodes[nodeIndex];

        // Handle Zone nodes (direct zone reference)
        if (node.axis == SerializableBSPNode.Axis.Zone)
        {
            return zones[node.zoneIndex];
        }

        // Handle Matrix nodes
        if (node.axis == SerializableBSPNode.Axis.MatrixChain || node.axis == SerializableBSPNode.Axis.MatrixFinal)
        {
#if BSP_DEBUG
            Debug.Log($"Testing matrix node {nodeIndex}: {node.boxName}");
#endif

            // Check if we should skip matrix testing (negative matrix index)
            if (node.matrixIndex < 0)
            {
                // Skip matrix test, go directly to outside child
#if BSP_DEBUG
                Debug.Log($"  Skipping matrix test (fallback node)");
#endif
                if (node.axis == SerializableBSPNode.Axis.MatrixFinal)
                {
                    // outsideChildIndex points to a zone
                    if (node.outsideChildIndex >= 0 && node.outsideChildIndex < zones.Length)
                    {
                        return zones[node.outsideChildIndex];
                    }
                    return null;
                }
                else
                {
                    // outsideChildIndex points to another node
                    return FindZoneRecursive(point, node.outsideChildIndex);
                }
            }
            else
            {
                // Transform point using the matrix to see if it's inside the box
                MatrixZonePair matrixZonePair = matrices[node.matrixIndex];
                Vector3 normalizedPoint = matrixZonePair.matrix.MultiplyPoint3x4(point);
                bool isInside = Mathf.Abs(normalizedPoint.x) <= 1f &&
                               Mathf.Abs(normalizedPoint.y) <= 1f &&
                               Mathf.Abs(normalizedPoint.z) <= 1f;

#if BSP_DEBUG
                Debug.Log($"  Matrix test result: {(isInside ? "INSIDE" : "OUTSIDE")} (normalized point: {normalizedPoint})");
#endif

                if (isInside)
                {
                    // matrixZonePair.zoneIndex always points to a zone
                    if (matrixZonePair.zoneIndex >= 0 && matrixZonePair.zoneIndex < zones.Length)
                    {
                        var zone = zones[matrixZonePair.zoneIndex];
#if BSP_DEBUG
                        Debug.Log($"  Found zone: {zone?.name ?? "null"}");
#endif
                        return zone;
                    }
#if BSP_DEBUG
                    Debug.Log($"  Invalid zone index: {matrixZonePair.zoneIndex}");
#endif
                    return null;
                }
                else
                {
                    // Handle outsideChildIndex based on matrix type
                    if (node.axis == SerializableBSPNode.Axis.MatrixFinal)
                    {
                        // outsideChildIndex points to a zone
                        if (node.outsideChildIndex >= 0 && node.outsideChildIndex < zones.Length)
                        {
                            return zones[node.outsideChildIndex];
                        }
                        return null;
                    }
                    else
                    {
                        // outsideChildIndex points to another node
                        return FindZoneRecursive(point, node.outsideChildIndex);
                    }
                }
            }
        }

        // Handle spatial split nodes (X, Y, Z)
        float pointValue = GetAxisValue(point, node.axis);

        // Try the primary side first
        BSPZoneData result = null;
        if (pointValue < node.splitValue)
        {
#if BSP_DEBUG
            Debug.Log($"Node {nodeIndex}: {node.axis}<{node.splitValue}");
#endif
            result = FindZoneRecursive(point, node.leftChildIndex);
        }
        else
        {
#if BSP_DEBUG
            Debug.Log($"Node {nodeIndex}: {node.axis}>={node.splitValue}");
#endif
            result = FindZoneRecursive(point, node.rightChildIndex);
        }

        // If not found and we're close to the split boundary, try the other side too
        if (result == null)
        {
            float distanceToSplit = Mathf.Abs(pointValue - node.splitValue);
            if (distanceToSplit < 2.0f) // Check within 2 units of split boundary
            {
#if BSP_DEBUG
                Debug.Log($"Point not found on primary side, checking other side (distance to split: {distanceToSplit:F2})");
#endif
                if (pointValue < node.splitValue)
                {
#if BSP_DEBUG
                    string direction = node.axis == SerializableBSPNode.Axis.X ? "east" :
                                      node.axis == SerializableBSPNode.Axis.Y ? "above" : "north";
                    Debug.Log($"Node {nodeIndex}: also checking {direction} of {node.axis}={node.splitValue}");
#endif
                    result = FindZoneRecursive(point, node.rightChildIndex);
                }
                else
                {
#if BSP_DEBUG
                    string direction = node.axis == SerializableBSPNode.Axis.X ? "west" :
                                      node.axis == SerializableBSPNode.Axis.Y ? "below" : "south";
                    Debug.Log($"Node {nodeIndex}: also checking {direction} of {node.axis}={node.splitValue}");
#endif
                    result = FindZoneRecursive(point, node.leftChildIndex);
                }
            }
        }

        return result;
    }


    private float GetAxisValue(Vector3 point, SerializableBSPNode.Axis axis)
    {
        switch (axis)
        {
            case SerializableBSPNode.Axis.X: return point.x;
            case SerializableBSPNode.Axis.Y: return point.y;
            case SerializableBSPNode.Axis.Z: return point.z;
            case SerializableBSPNode.Axis.MatrixChain: return 0f; // Matrix nodes don't use splitValue
            case SerializableBSPNode.Axis.MatrixFinal: return 0f; // Matrix nodes don't use splitValue
            case SerializableBSPNode.Axis.Zone: return 0f; // Zone nodes don't use splitValue
            default: return 0f;
        }
    }
}