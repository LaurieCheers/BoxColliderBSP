using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class BoxBSP : MonoBehaviour
{
    [SerializeField] private SerializableBSPTree bspTree;
#if BSP_DEBUG
    [SerializeField] public SerializableBSPTree linearBspTree;
#endif

    public void CompileBSP()
    {
        List<BSPZoneData> allZones = new List<BSPZoneData>();
        List<BoxCollider> temp = new List<BoxCollider>();
        foreach (Transform zone in transform)
        {
            if (!zone.TryGetComponent(out BSPZoneData zoneData))
                continue;

            allZones.Add(zoneData);
            zoneData.boxList = new List<BoxCollider>();
            zone.GetComponents(zoneData.boxList);
            foreach (Transform boxtf in zone)
            {
                boxtf.GetComponents(temp);
                zoneData.boxList.AddRange(temp);
            }
        }

        bspTree = BSPTreeBuilder.BuildTree(allZones);
#if BSP_DEBUG
        linearBspTree = BSPTreeBuilder.BuildLinearTree(allZones);
#endif

        if (bspTree != null && bspTree.nodes != null)
            Debug.Log($"BSP Tree compiled with {allZones.Count} zones, {bspTree.nodes.Length} nodes");
        else
            Debug.Log("BSP Tree compilation failed - no zones found");
    }
    
#if BSP_DEBUG
    public BSPZoneData FindLinearZoneAtPoint(Vector3 worldPoint)
    {
        return linearBspTree?.FindZone(worldPoint);
    }
#endif

    public BSPZoneData FindZoneAtPoint(Vector3 worldPoint)
    {
        return bspTree?.FindZone(worldPoint);
    }


#if BSP_DEBUG
    public void ValidateZoneAtPoint(Vector3 worldPoint, out bool inZone, out bool wasCorrect)
    {
        BSPZoneData zone = linearBspTree.FindZone(worldPoint);
        inZone = zone != null;
        wasCorrect = true;
        if(inZone)
        {
            BSPZoneData bspZone = bspTree.FindZone(worldPoint);
            if (zone != bspZone)
            {
                Debug.LogError($"Discrepancy detected! {worldPoint.ToLongString()} linear = {zone}, bsp = {bspZone}");
                wasCorrect = false;
            }
        }
    }
#endif

    public bool IsPointInAnyZone(Vector3 worldPoint)
    {
        return FindZoneAtPoint(worldPoint) != null;
    }

    public bool HasCompiledTree()
    {
        return bspTree != null && bspTree.nodes != null && bspTree.nodes.Length > 0;
    }

    public SerializableBSPTree GetBSPTree()
    {
        return bspTree;
    }
}
