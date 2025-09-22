using UnityEngine;

[System.Serializable]
public struct MatrixBSPNode
{
    [SerializeField] public int matrixIndex;
    [SerializeField] public int outsideChildIndex;
#if BSP_DEBUG
    [SerializeField] public string boxName; // Name of the box for debugging
#endif
}