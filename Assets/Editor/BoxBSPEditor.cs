using UnityEngine;
using UnityEditor;
using Stopwatch = System.Diagnostics.Stopwatch;

[CustomEditor(typeof(BoxBSP))]
public class BoxBSPEditor : Editor
{
    Vector3 testPoint;
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        BoxBSP boxBSP = (BoxBSP)target;

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("BSP Tree Management", EditorStyles.boldLabel);

        if (GUILayout.Button("Compile BSP Tree"))
        {
            boxBSP.CompileBSP();
            EditorUtility.SetDirty(boxBSP);
        }

//#if BSP_DEBUG
        if (GUILayout.Button("Test Points"))
        {
            int numPoints = 0;
            int numInZones = 0;
            int numIncorrect = 0;
            int numTrials = 2000;
            Vector3[] randomPoints = new Vector3[numTrials];
            BSPZoneData[] linearResults = new BSPZoneData[numTrials];
            BSPZoneData[] bspResults = new BSPZoneData[numTrials];
            for (int Idx = 0; Idx < numTrials; ++Idx)
            {
                numPoints++;
                Vector3 point = new Vector3(Random.Range(-200000, 200000) * 0.001f, Random.Range(-200000, 200000) * 0.001f, Random.Range(-200000, 200000) * 0.001f);
                randomPoints[Idx] = point;
            }
            /*Stopwatch linearSw = Stopwatch.StartNew();
            for (int Idx = 0; Idx < numTrials; ++Idx)
            {
                BSPZoneData zone = boxBSP.FindLinearZoneAtPoint(randomPoints[Idx]);
                linearResults[Idx] = zone;
            }
            linearSw.Stop();*/
            Stopwatch bspSw = Stopwatch.StartNew();
            for (int Idx = 0; Idx < numTrials; ++Idx)
            {
                BSPZoneData zone = boxBSP.FindZoneAtPoint(randomPoints[Idx]);
                bspResults[Idx] = zone;
                if (zone != null)
                {
                    numInZones++;
                }
            }
            bspSw.Stop();
            /*for (int Idx = 0; Idx < numTrials; ++Idx)
            {
                if(linearResults[Idx] != null)
                {
                    numInZones++;
                    if (bspResults[Idx] != linearResults[Idx])
                    {
                        numIncorrect++;
                        Debug.LogError($"Discrepancy detected! {randomPoints[Idx].ToLongString()} linear = {linearResults[Idx]}, bsp = {bspResults[Idx]}");
                    }
                }

            }*/

            Debug.Log($"{numPoints} tested, {numInZones} in zones, of which {numIncorrect} incorrect." + /* "Linear {linearSw.Elapsed.TotalSeconds}s "*/$" BSP {bspSw.Elapsed.TotalSeconds}s");
        }
        //#endif
        int minLeft = 100000;
        int maxLeft = -100000;
        int minRight = 100000;
        int maxRight = -100000;
        if (GUILayout.Button("Test Index Range"))
        {
            foreach (SerializableBSPNode node in boxBSP.GetBSPTree().nodes)
            {
                minLeft = Mathf.Min(node.leftChildIndex, minLeft);
                maxLeft = Mathf.Max(node.leftChildIndex, maxLeft);
                minRight = Mathf.Min(node.rightChildIndex, minRight);
                maxRight = Mathf.Max(node.rightChildIndex, maxRight);
            }
            Debug.Log($"Left {minLeft}..{maxLeft}, right {minRight}..{maxRight}");
        }

            EditorGUILayout.Space();
#if BSP_DEBUG
        EditorGUILayout.LabelField("Testing", EditorStyles.boldLabel);

        //if (Application.isPlaying)
        //{
        testPoint = EditorGUILayout.Vector3Field("Test Point", testPoint);

        if (GUILayout.Button("Test Point"))
        {
            BSPZoneData foundZone = boxBSP.FindZoneAtPoint(testPoint, verbose:true);
            if (foundZone != null)
            {
                Debug.Log($"Point {testPoint} is in zone: {foundZone.ZoneName} (Priority: {foundZone.Priority})");
            }
            else
            {
                Debug.Log($"Point {testPoint} is not in any zone");
            }

            BSPZoneData linearZone = boxBSP.FindLinearZoneAtPoint(testPoint);
            if (linearZone != null)
            {
                Debug.Log($"Point {testPoint} is in linear zone: {linearZone.ZoneName} (Priority: {linearZone.Priority})");
            }
            else
            {
                Debug.Log($"Point {testPoint} is not in any linear zone");
            }
        }
        //}
        //else
        //{
        //    EditorGUILayout.HelpBox("Enter Play Mode to test point queries", MessageType.Info);
        //}
#endif
    }
}