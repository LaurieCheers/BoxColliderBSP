using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public static class BSPTreeBuilder
{
    public class BoxMetadata
    {
        public BoxCollider box;
        public BSPZoneData zone;
        public int matrixIndex;

        public readonly BoundsInt bounds;

        public BoxMetadata(BoxCollider boxCollider, BSPZoneData zoneData, int matrixIdx)
        {
            box = boxCollider;
            zone = zoneData;
            matrixIndex = matrixIdx;
            bounds = BoundsInt.FromBounds(boxCollider.bounds);
        }

        public bool ContainsPoint(Vector3 worldPoint)
        {
            Vector3 localPoint = box.transform.InverseTransformPoint(worldPoint);
            Vector3 size = box.size;
            Vector3 center = box.center;

            Vector3 min = center - size * 0.5f;
            Vector3 max = center + size * 0.5f;

            bool contains = localPoint.x >= min.x && localPoint.x <= max.x &&
                           localPoint.y >= min.y && localPoint.y <= max.y &&
                           localPoint.z >= min.z && localPoint.z <= max.z;

            //Debug.Log($"    Box {box.name}: worldPoint={worldPoint}, localPoint={localPoint}, center={center}, size={size}, min={min}, max={max}, contains={contains}");

            return contains;
        }

        public BoundsInt GetWorldBounds()
        {
            return bounds;
        }
    }

    private const int MAX_ZONES_PER_LEAF = 10;
    // Safety checks to prevent infinite recursion
    const int MAX_DEPTH = 15;
    const int MAX_NODES = 650;

    public static SerializableBSPTree BuildTree(List<BSPZoneData> zones)
    {
        if (zones == null || zones.Count == 0)
            return null;

        // Convert zones to individual box-zone pairs and pregenerate matrices
        var allBoxes = new List<BoxMetadata>();
        var matricesList = new List<MatrixZonePair>();

        foreach (var zone in zones)
        {
            foreach (var box in zone.boxList)
            {
                int matrixIndex = matricesList.Count;
                int zoneIndex = System.Array.IndexOf(zones.ToArray(), zone);
                matricesList.Add(new MatrixZonePair {
                    matrix = BoxColliderUtils.GetWorldToNormalizedBoxMatrix(box),
                    zoneIndex = zoneIndex
                });
                allBoxes.Add(new BoxMetadata(box, zone, matrixIndex));
            }
        }

        if (allBoxes.Count == 0)
            return null;

        var nodeList = new List<SerializableBSPNode>();
        var matrixNodeList = new List<MatrixBSPNode>();
        var matrixNodeCache = new Dictionary<(int matrixIndex, int outsideIndex), int>(); // Cache for deduplication
        int matrixNodeCacheHits = 0; // Track how many matrix nodes were deduplicated

        // Add placeholder matrix node at index 0
        MatrixBSPNode placeholder = new MatrixBSPNode();
#if BSP_DEBUG
        placeholder.boxName = "[PLACEHOLDER]";
#endif
        placeholder.matrixIndex = -1;
        placeholder.outsideChildIndex = 0;
        matrixNodeList.Add(placeholder);

        BoundsInt worldBounds = CalculateWorldBounds(allBoxes);
        int rootIndex = BuildTreeRecursive(zones.ToArray(), allBoxes, worldBounds, 0, SerializableBSPNode.Axis.X, nodeList, matrixNodeList, matrixNodeCache, ref matrixNodeCacheHits);

        // Clean up unreferenced matrices and fix matrix node indices
        CleanupUnreferencedMatrices(matrixNodeList, matricesList);

        // Convert MatrixBSPNodes to SerializableBSPNodes and merge into unified array
        var allNodesList = new List<SerializableBSPNode>(nodeList);
        int matrixNodeStartIndex = allNodesList.Count;

        for (int i = 0; i < matrixNodeList.Count; i++)
        {
            var matrixNode = matrixNodeList[i];

            if (matrixNode.matrixIndex < 0)
            {
                var zoneNode = new SerializableBSPNode
                {
                    axis = SerializableBSPNode.Axis.Zone,
                    splitValue = 0f, // unused
                    leftChildIndex = (short)matrixNode.outsideChildIndex, // zone index
                    rightChildIndex = 0, // unused
#if BSP_DEBUG
                    boxName = matrixNode.boxName
#endif
                };
                allNodesList.Add(zoneNode);
            }
            else
            {
                // Determine if this is a chain or final matrix node
                // MatrixChain: outsideChildIndex is negative (points to another matrix node)
                // MatrixFinal: outsideChildIndex is non-negative (points to a zone)
                bool isMatrixFinal = matrixNode.outsideChildIndex >= 0;

                var unifiedNode = new SerializableBSPNode
                {
                    axis = isMatrixFinal ? SerializableBSPNode.Axis.MatrixFinal : SerializableBSPNode.Axis.MatrixChain,
                    splitValue = 0f, // Not used for Matrix nodes
                    leftChildIndex = (short)matrixNode.matrixIndex,
                    rightChildIndex = (short)(isMatrixFinal? matrixNode.outsideChildIndex: matrixNodeStartIndex - matrixNode.outsideChildIndex),
#if BSP_DEBUG
                boxName = matrixNode.boxName
#endif
                };
                allNodesList.Add(unifiedNode);
            }
        }

        // Update negative matrix node references in outsideChildIndex to positive indices
        // Also convert matrix nodes with matrixIndex -1 to Zone nodes
        for (int i = 0; i < allNodesList.Count; i++)
        {
            var node = allNodesList[i];
            bool updated = false;

            switch (node.axis)
            {
                case SerializableBSPNode.Axis.X:
                case SerializableBSPNode.Axis.Y:
                case SerializableBSPNode.Axis.Z:
                    {
                        if (node.leftChildIndex < 0)
                        {
                            node.leftChildIndex = (short)(matrixNodeStartIndex + (-1 - node.leftChildIndex));
                            updated = true;
                        }
                        if (node.rightChildIndex < 0)
                        {
                            node.rightChildIndex = (short)(matrixNodeStartIndex + (-1-node.rightChildIndex));
                            updated = true;
                        }
                    }
                    break;
            }

            if (updated)
            {
                allNodesList[i] = node;
            }
        }

        // Convert rootIndex if it points to a matrix node (negative)
        if (rootIndex < 0)
        {
            rootIndex = matrixNodeStartIndex - rootIndex;
        }

        var tree = new SerializableBSPTree();
        tree.nodes = allNodesList.ToArray();
        tree.matrices = matricesList.ToArray();
        tree.zones = zones.ToArray();
        tree.rootIndex = rootIndex;

        int totalNodeBytes = tree.nodes.Length * (sizeof(int) + sizeof(float) + sizeof(short) * 2); // axis + splitValue + leftChild + rightChild
        int matrixBytes = tree.matrices.Length * (sizeof(float) * 16 + sizeof(int)); // Matrix4x4 (16 floats) + zoneIndex (1 int)
        int totalBytes = totalNodeBytes + matrixBytes;

        Debug.Log($"Unified BSP Tree generated: {tree.nodes.Length} total nodes ({nodeList.Count} spatial + {matrixNodeList.Count} matrix) ({totalNodeBytes} bytes), {tree.matrices.Length} matrix-zone pairs ({matrixBytes} bytes). Matrix nodes deduplicated: {matrixNodeCacheHits}. Total: {totalBytes} bytes");

        return tree;
    }

#if BSP_DEBUG
    public static SerializableBSPTree BuildLinearTree(List<BSPZoneData> zones)
    {
        if (zones == null || zones.Count == 0)
            return null;

        // Convert zones to individual box-zone pairs and pregenerate matrices
        var allBoxes = new List<BoxMetadata>();
        var matricesList = new List<MatrixZonePair>();

        foreach (var zone in zones)
        {
            foreach (var box in zone.boxList)
            {
                int matrixIndex = matricesList.Count;
                int zoneIndex = System.Array.IndexOf(zones.ToArray(), zone);
                matricesList.Add(new MatrixZonePair {
                    matrix = BoxColliderUtils.GetWorldToNormalizedBoxMatrix(box),
                    zoneIndex = zoneIndex
                });
                allBoxes.Add(new BoxMetadata(box, zone, matrixIndex));
            }
        }

        if (allBoxes.Count == 0)
            return null;

        var matrixNodeList = new List<MatrixBSPNode>();

        // Add placeholder matrix node at index 0
        MatrixBSPNode placeholder = new MatrixBSPNode();
#if BSP_DEBUG
        placeholder.boxName = "[PLACEHOLDER]";
#endif
        placeholder.matrixIndex = -1;
        placeholder.outsideChildIndex = 0;
        matrixNodeList.Add(placeholder);

        // Sort boxes by priority (highest first)
        var sortedBoxes = SortBoxesByPriority(allBoxes);

        // Create zones array with null zone at the end
        var zonesWithNull = new BSPZoneData[zones.Count + 1];
        for (int i = 0; i < zones.Count; i++)
        {
            zonesWithNull[i] = zones[i];
        }
        zonesWithNull[zones.Count] = null; // Null zone at the end

        // Create linear chain of matrix nodes
        int firstMatrixNodeIndex = CreateLinearMatrixChain(zonesWithNull, sortedBoxes, matrixNodeList);

        // Create single BSP node that points to the first matrix node
        var bspNodeList = new List<SerializableBSPNode>();
        SerializableBSPNode rootNode = new SerializableBSPNode();
        rootNode.axis = SerializableBSPNode.Axis.X; // Doesn't matter since both children are the same
        rootNode.splitValue = 0; // Doesn't matter
        rootNode.leftChildIndex = (short)firstMatrixNodeIndex;
        rootNode.rightChildIndex = (short)firstMatrixNodeIndex;
        bspNodeList.Add(rootNode);

        // Convert MatrixBSPNodes to SerializableBSPNodes and merge into unified array
        var allNodesList = new List<SerializableBSPNode>(bspNodeList);
        int matrixNodeStartIndex = allNodesList.Count;

        for (int i = 0; i < matrixNodeList.Count; i++)
        {
            var matrixNode = matrixNodeList[i];

            // Determine if this is a chain or final matrix node
            // MatrixChain: outsideChildIndex is negative (points to another matrix node)
            // MatrixFinal: outsideChildIndex is non-negative (points to a zone)
            bool isMatrixFinal = matrixNode.outsideChildIndex >= 0;

            var unifiedNode = new SerializableBSPNode
            {
                axis = isMatrixFinal ? SerializableBSPNode.Axis.MatrixFinal : SerializableBSPNode.Axis.MatrixChain,
                splitValue = 0f, // Not used for Matrix nodes
                leftChildIndex = (short)matrixNode.matrixIndex, // Keep negative values as-is (means "no matrix")
                rightChildIndex = (short)matrixNode.outsideChildIndex,
#if BSP_DEBUG
                boxName = matrixNode.boxName
#endif
            };
            allNodesList.Add(unifiedNode);
        }

        // Update the root node to point to the correct matrix node indices
        if (allNodesList.Count > 0)
        {
            var rootNode = allNodesList[0];
            if (rootNode.leftChildIndex < 0)
            {
                rootNode.leftChildIndex = (short)(matrixNodeStartIndex + (-rootNode.leftChildIndex - 1));
            }
            if (rootNode.rightChildIndex < 0)
            {
                rootNode.rightChildIndex = (short)(matrixNodeStartIndex + (-rootNode.rightChildIndex - 1));
            }
            allNodesList[0] = rootNode;
        }

        // Update negative matrix node references to positive indices
        // Also convert matrix nodes with matrixIndex -1 to Zone nodes
        for (int i = matrixNodeStartIndex; i < allNodesList.Count; i++)
        {
            var node = allNodesList[i];
            bool updated = false;

            // Convert matrix nodes with matrixIndex -1 to Zone nodes
            if ((node.axis == SerializableBSPNode.Axis.MatrixChain || node.axis == SerializableBSPNode.Axis.MatrixFinal) &&
                node.matrixIndex == -1)
            {
                node.axis = SerializableBSPNode.Axis.Zone;
                node.leftChildIndex = node.rightChildIndex; // Use outsideChildIndex as zoneIndex
                node.rightChildIndex = 0; // Clear rightChildIndex since Zone nodes don't use it
                updated = true;
            }
            else if (node.rightChildIndex < 0) // outsideChildIndex for matrix nodes
            {
                node.rightChildIndex = (short)(matrixNodeStartIndex + (-node.rightChildIndex - 1));
                updated = true;
            }

            if (updated)
            {
                allNodesList[i] = node;
            }
        }

        var tree = new SerializableBSPTree();
        tree.nodes = allNodesList.ToArray();
        tree.matrices = matricesList.ToArray();
        tree.zones = zonesWithNull;
        tree.rootIndex = 0; // Root is the single BSP node at index 0

        int totalNodeBytes = tree.nodes.Length * (sizeof(int) + sizeof(float) + sizeof(short) * 2); // axis + splitValue + leftChild + rightChild
        int matrixBytes = tree.matrices.Length * (sizeof(float) * 16 + sizeof(int)); // Matrix4x4 (16 floats) + zoneIndex (1 int)
        int totalBytes = totalNodeBytes + matrixBytes;
        Debug.Log($"Unified Linear BSP Tree generated: {tree.nodes.Length} total nodes ({bspNodeList.Count} spatial + {matrixNodeList.Count} matrix) ({totalNodeBytes} bytes), {tree.matrices.Length} matrix-zone pairs ({matrixBytes} bytes). Total: {totalBytes} bytes");

        return tree;
    }
#endif

#if BSP_DEBUG
    private static int CreateLinearMatrixChain(BSPZoneData[] allZones, List<BoxMetadata> sortedBoxes, List<MatrixBSPNode> matrixNodeList)
    {
        return CreateLinearMatrixChainRecursive(allZones, sortedBoxes, matrixNodeList, 0);
    }
#endif

#if BSP_DEBUG
    private static int CreateLinearMatrixChainRecursive(BSPZoneData[] allZones, List<BoxMetadata> sortedBoxes, List<MatrixBSPNode> matrixNodeList, int boxIndex)
    {
        if (boxIndex >= sortedBoxes.Count)
        {
            // No more boxes, return null zone (last index in zones array)
            return allZones.Length - 1;
        }

        BoxMetadata currentBox = sortedBoxes[boxIndex];

        // Create matrix node for this box
        MatrixBSPNode matrixNode = new MatrixBSPNode();
        matrixNode.matrixIndex = currentBox.matrixIndex;
#if BSP_DEBUG
        matrixNode.boxName = currentBox.box.name; // Store box name for debugging
#endif

        // Outside: continue to next box
        matrixNode.outsideChildIndex = CreateLinearMatrixChainRecursive(allZones, sortedBoxes, matrixNodeList, boxIndex + 1);

        int newIndex = matrixNodeList.Count;
        matrixNodeList.Add(matrixNode);
        return -newIndex;
    }
#endif

    static Vector3 testPoint = new Vector3(60, 49, -98);

    private static int BuildTreeRecursive(BSPZoneData[] zones, List<BoxMetadata> boxes, BoundsInt bounds, int depth, SerializableBSPNode.Axis axis, List<SerializableBSPNode> nodeList, List<MatrixBSPNode> matrixNodeList, Dictionary<(int matrixIndex, int outsideIndex), int> matrixNodeCache, ref int matrixNodeCacheHits)
    {
        Debug.Log($"Building node at depth {depth} with {boxes.Count} boxes, total nodes so far: {nodeList.Count}");
        int newNodeIndex = nodeList.Count;

        if (bounds.Contains(testPoint))
        {
            int breakhere = 1;
            breakhere++;
        }

        List<BoxMetadata> fillers = new List<BoxMetadata>();
        int maxFillerPriority = -1;
        foreach (BoxMetadata b in boxes)
        {
            BoundsInt intersection = b.bounds.GetIntersection(bounds);
            if (intersection == bounds && BoxColliderUtils.DoesBoxContainRegion(b.box, bounds))
            {
                fillers.Add(b);
                maxFillerPriority = Mathf.Max(b.zone.Priority);
            }
        }
        if (fillers.Count > 1)
        {
            // remove all except the highest priority of the bounds-filling boxes
            foreach (BoxMetadata b in fillers)
            {
                if (b.zone.Priority < maxFillerPriority)
                    boxes.Remove(b);
                else if (b.zone.Priority == maxFillerPriority)
                    maxFillerPriority++;
            }
        }

        bool allSameZone = true;
        for(int Idx = 1; Idx < boxes.Count; ++Idx)
        {
            BoxMetadata b = boxes[Idx];
            if (b.zone != boxes[0].zone)
            {
                allSameZone = false;
                break;
            }

            if (b.bounds.GetIntersection(bounds) == bounds)
            {
                fillers.Add(b);
            }
        }
        if (allSameZone || boxes.Count == 1)
        {
            // all boxes are from the same zone or only one box, create matrix node tree
            return CreateMatrixNodeTree(zones, boxes, matrixNodeList, bounds, matrixNodeCache, ref matrixNodeCacheHits);
        }


        if (depth >= MAX_DEPTH)
        {
            Debug.LogWarning($"Maximum depth {MAX_DEPTH} reached with {boxes.Count} boxes, creating matrix node tree");
            return CreateMatrixNodeTree(zones, boxes, matrixNodeList, bounds, matrixNodeCache, ref matrixNodeCacheHits);
        }

        if (nodeList.Count >= MAX_NODES)
        {
            Debug.LogWarning($"Maximum nodes {MAX_NODES} reached, creating matrix node tree");
            return CreateMatrixNodeTree(zones, boxes, matrixNodeList, bounds, matrixNodeCache, ref matrixNodeCacheHits);
        }

        if (boxes.Count <= MAX_ZONES_PER_LEAF)
        {
            Debug.Log($"Creating matrix node tree with {boxes.Count} boxes at depth {depth}");
            return CreateMatrixNodeTree(zones, boxes, matrixNodeList, bounds, matrixNodeCache, ref matrixNodeCacheHits);
        }

        var node = new SerializableBSPNode
        {
            axis = axis,
            leftChildIndex = -1,
            rightChildIndex = -1
        };
        nodeList.Add(node);

        int splitValue;
        SerializableBSPNode.Axis bestAxis = FindBestAxis(boxes, bounds, axis, out splitValue);
        node.axis = bestAxis;
        node.splitValue = splitValue / 1000.0f;
        Debug.Log($"Best axis: {bestAxis}, split value: {splitValue}");

        BoundsInt leftBounds = bounds;
        BoundsInt rightBounds = bounds;

        switch (bestAxis)
        {
            case SerializableBSPNode.Axis.X:
                leftBounds.SetMinMax(bounds.min, new Vector3Int(splitValue, bounds.max.y, bounds.max.z));
                rightBounds.SetMinMax(new Vector3Int(splitValue, bounds.min.y, bounds.min.z), bounds.max);
                break;
            case SerializableBSPNode.Axis.Y:
                leftBounds.SetMinMax(bounds.min, new Vector3Int(bounds.max.x, splitValue, bounds.max.z));
                rightBounds.SetMinMax(new Vector3Int(bounds.min.x, splitValue, bounds.min.z), bounds.max);
                break;
            case SerializableBSPNode.Axis.Z:
                leftBounds.SetMinMax(bounds.min, new Vector3Int(bounds.max.x, bounds.max.y, splitValue));
                rightBounds.SetMinMax(new Vector3Int(bounds.min.x, bounds.min.y, splitValue), bounds.max);
                break;
        }

        // Use priority-filtered effective boxes for assignment
        var effectiveLeftBoxes = GetEffectiveBoxes(boxes, leftBounds);
        var effectiveRightBoxes = GetEffectiveBoxes(boxes, rightBounds);

        var leftBoxes = new List<BoxMetadata>(effectiveLeftBoxes);
        var rightBoxes = new List<BoxMetadata>(effectiveRightBoxes);

        Debug.Log($"Split result: leftBoxes={leftBoxes.Count}, rightBoxes={rightBoxes.Count}");

        if (leftBoxes.Count == 0 || rightBoxes.Count == 0)
        {
            Debug.Log($"No valid split found, creating matrix node tree with {boxes.Count} boxes");
            return CreateMatrixNodeTree(zones, boxes, matrixNodeList, bounds, matrixNodeCache, ref matrixNodeCacheHits);
        }

        SerializableBSPNode.Axis nextAxis = GetNextAxis(axis);

        node.leftChildIndex = (short)BuildTreeRecursive(zones, leftBoxes, leftBounds, depth + 1, nextAxis, nodeList, matrixNodeList, matrixNodeCache, ref matrixNodeCacheHits);
        node.rightChildIndex = (short)BuildTreeRecursive(zones, rightBoxes, rightBounds, depth + 1, nextAxis, nodeList, matrixNodeList, matrixNodeCache, ref matrixNodeCacheHits);

        nodeList[newNodeIndex] = node;
        return newNodeIndex;
    }

    private static SerializableBSPNode.Axis FindBestAxis(List<BoxMetadata> boxes, BoundsInt bounds, SerializableBSPNode.Axis preferredAxis, out int bestSplitValue)
    {
        var axesToTry = new SerializableBSPNode.Axis[] { preferredAxis, GetNextAxis(preferredAxis), GetNextAxis(GetNextAxis(preferredAxis)) };

        SerializableBSPNode.Axis bestAxis = preferredAxis;
        int bestScore = int.MaxValue;
        bestSplitValue = GetFallbackSplit(bounds, preferredAxis);

        foreach (var axis in axesToTry)
        {
            int splitValue = FindOptimalSplit(boxes, bounds, axis, out int score);

            Debug.Log($"Axis {axis}: split={splitValue:F3}, score={score}");

            if (score < bestScore)
            {
                bestScore = score;
                bestAxis = axis;
                bestSplitValue = splitValue;
            }
        }

        Debug.Log($"Selected axis {bestAxis} with score {bestScore}");
        return bestAxis;
    }

    private static int EvaluateBestSplit(List<BoxMetadata> boxes, BoundsInt bounds, SerializableBSPNode.Axis axis, int splitValue)
    {
        BoundsInt leftBounds = bounds;
        BoundsInt rightBounds = bounds;

        switch (axis)
        {
            case SerializableBSPNode.Axis.X:
                leftBounds.SetMinMax(bounds.min, new Vector3Int(splitValue, bounds.max.y, bounds.max.z));
                rightBounds.SetMinMax(new Vector3Int(splitValue, bounds.min.y, bounds.min.z), bounds.max);
                break;
            case SerializableBSPNode.Axis.Y:
                leftBounds.SetMinMax(bounds.min, new Vector3Int(bounds.max.x, splitValue, bounds.max.z));
                rightBounds.SetMinMax(new Vector3Int(bounds.min.x, splitValue, bounds.min.z), bounds.max);
                break;
            case SerializableBSPNode.Axis.Z:
                leftBounds.SetMinMax(bounds.min, new Vector3Int(bounds.max.x, bounds.max.y, splitValue));
                rightBounds.SetMinMax(new Vector3Int(bounds.min.x, bounds.min.y, splitValue), bounds.max);
                break;
        }

        return EvaluateSplit(boxes, splitValue, axis, bounds);
    }

    private static int FindOptimalSplit(List<BoxMetadata> boxes, BoundsInt bounds, SerializableBSPNode.Axis axis, out int bestScore)
    {
        // Collect all box edge positions along the specified axis
        var candidates = new List<int>();

        foreach (var boxPair in boxes)
        {
            BoundsInt boxBounds = boxPair.bounds;
            switch (axis)
            {
                case SerializableBSPNode.Axis.X:
                    candidates.Add(boxBounds.min.x);
                    candidates.Add(boxBounds.max.x);
                    break;
                case SerializableBSPNode.Axis.Y:
                    candidates.Add(boxBounds.min.y);
                    candidates.Add(boxBounds.max.y);
                    break;
                case SerializableBSPNode.Axis.Z:
                    candidates.Add(boxBounds.min.z);
                    candidates.Add(boxBounds.max.z);
                    break;
            }
        }

        // Remove duplicates and sort
        candidates = candidates.Distinct().OrderBy(x => x).ToList();

        int bestSplit = GetFallbackSplit(bounds, axis);
        bestScore = int.MaxValue;

        Debug.Log($"Evaluating {candidates.Count} split candidates for {axis} axis");

        int boundsMin = GetAxisValue(bounds.min, axis);
        int boundsMax = GetAxisValue(bounds.max, axis);

        // Evaluate each candidate split plane
        foreach (int candidate in candidates)
        {
            // Skip splits outside the bounds
            if (candidate <= boundsMin || candidate >= boundsMax)
                continue;

            int score = EvaluateSplit(boxes, candidate, axis, bounds);
            //Debug.Log($"  Split at {candidate}: score={score}");

            if (score < bestScore)
            {
                bestScore = score;
                bestSplit = candidate;
            }
        }

        Debug.Log($"Best split: {bestSplit} with score {bestScore}");
        return bestSplit;
    }

    private static int GetFallbackSplit(BoundsInt bounds, SerializableBSPNode.Axis axis)
    {
        switch (axis)
        {
            case SerializableBSPNode.Axis.X:
                return bounds.center.x;
            case SerializableBSPNode.Axis.Y:
                return bounds.center.y;
            case SerializableBSPNode.Axis.Z:
                return bounds.center.z;
            default:
                return 0;
        }
    }

    private static int EvaluateSplit(List<BoxMetadata> boxes, int splitValue, SerializableBSPNode.Axis axis, BoundsInt bounds)
    {
        BoundsInt leftBounds = bounds;
        BoundsInt rightBounds = bounds;

        switch (axis)
        {
            case SerializableBSPNode.Axis.X:
                leftBounds.SetMinMax(bounds.min, new Vector3Int(splitValue - 1, bounds.max.y, bounds.max.z));
                rightBounds.SetMinMax(new Vector3Int(splitValue + 1, bounds.min.y, bounds.min.z), bounds.max);
                break;
            case SerializableBSPNode.Axis.Y:
                leftBounds.SetMinMax(bounds.min, new Vector3Int(bounds.max.x, splitValue - 1, bounds.max.z));
                rightBounds.SetMinMax(new Vector3Int(bounds.min.x, splitValue + 1, bounds.min.z), bounds.max);
                break;
            case SerializableBSPNode.Axis.Z:
                leftBounds.SetMinMax(bounds.min, new Vector3Int(bounds.max.x, bounds.max.y, splitValue - 1));
                rightBounds.SetMinMax(new Vector3Int(bounds.min.x, bounds.min.y, splitValue + 1), bounds.max);
                break;
        }

        var effectiveLeftBoxes = GetEffectiveBoxes(boxes, leftBounds);
        var effectiveRightBoxes = GetEffectiveBoxes(boxes, rightBounds);

        int leftCount = effectiveLeftBoxes.Count;
        int rightCount = effectiveRightBoxes.Count;
        int totalBoxes = boxes.Count;

        // Calculate boxes eliminated on each side
        int leftEliminated = totalBoxes - leftCount;
        int rightEliminated = totalBoxes - rightCount;

        Debug.Log($"  Split evaluation: {totalBoxes} total -> L:{leftCount} (eliminated:{leftEliminated}), R:{rightCount} (eliminated:{rightEliminated})");

        // Penalize empty partitions heavily - they provide no information gain
        if (leftCount == 0 || rightCount == 0)
        {
            return 1000; // Very high penalty for useless splits
        }

        // Score = boxes eliminated on left * boxes eliminated on right
        // Higher score = better split (more information gain)
        // We return negative score so lower values are better for our comparison logic
        int informationGain = (leftEliminated+1) * (rightEliminated+1);
        return -informationGain;
    }

    private static List<BoxMetadata> GetEffectiveBoxes(List<BoxMetadata> boxes, BoundsInt region)
    {
        var effectiveBoxes = new List<BoxMetadata>();

        // Pre-cache bounds calculations to avoid repeated expensive operations
        var intersectingBoxes = new List<BoxMetadata>();

        // First pass: identify intersecting boxes and cache their bounds
        foreach (var box in boxes)
        {
            BoundsInt bounds = box.bounds;

            if (bounds.Intersects(region))
            {
                intersectingBoxes.Add(box);
            }
        }

        // Second pass: check for overshadowing only among intersecting boxes
        foreach (var box in intersectingBoxes)
        {
            bool isOvershadowed = false;
            BoundsInt boxIntersection = box.bounds.GetIntersection(region);

            // Only check against higher priority intersecting boxes
            foreach (var otherBox in intersectingBoxes)
            {
                if (otherBox == box || otherBox.zone.Priority <= box.zone.Priority)
                    continue;

                BoundsInt otherIntersection = otherBox.bounds.GetIntersection(region);

                if (otherIntersection.Contains(boxIntersection) &&
                    BoxColliderUtils.DoesBoxContainBox(otherBox.box, box.box))
                {
                    isOvershadowed = true;
                    break;
                }
            }

            if (!isOvershadowed)
            {
                effectiveBoxes.Add(box);
            }
        }

        return effectiveBoxes;
    }

    private static List<BoxMetadata> GetEffectiveSpanningBoxes(List<BoxMetadata> boxes, BoundsInt leftBounds, BoundsInt rightBounds)
    {
        var spanningBoxes = new List<BoxMetadata>();

        // Pre-cache bounds to avoid repeated calculations
        var boxBounds = new Dictionary<BoxMetadata, BoundsInt>();
        foreach (var box in boxes)
        {
            boxBounds[box] = box.bounds;
        }

        foreach (var box in boxes)
        {
            BoundsInt bounds = boxBounds[box];
            if (bounds.Intersects(leftBounds) && bounds.Intersects(rightBounds))
            {
                // Simplified check: if box intersects both regions, consider it spanning
                // More complex priority checks are done in the region-specific effective box filtering
                spanningBoxes.Add(box);
            }
        }

        return spanningBoxes;
    }



    private static SerializableBSPNode.Axis GetNextAxis(SerializableBSPNode.Axis currentAxis)
    {
        switch (currentAxis)
        {
            case SerializableBSPNode.Axis.X:
                return SerializableBSPNode.Axis.Y;
            case SerializableBSPNode.Axis.Y:
                return SerializableBSPNode.Axis.Z;
            case SerializableBSPNode.Axis.Z:
                return SerializableBSPNode.Axis.X;
            default:
                return SerializableBSPNode.Axis.X;
        }
    }

    private static int GetAxisValue(Vector3Int point, SerializableBSPNode.Axis axis)
    {
        switch (axis)
        {
            case SerializableBSPNode.Axis.X: return point.x;
            case SerializableBSPNode.Axis.Y: return point.y;
            case SerializableBSPNode.Axis.Z: return point.z;
            default: return 0;
        }
    }

    private static BoundsInt CalculateWorldBounds(List<BoxMetadata> boxes)
    {
        if (boxes.Count == 0)
            return new BoundsInt();

        BoundsInt worldBounds = boxes[0].bounds;

        for (int i = 1; i < boxes.Count; i++)
        {
            worldBounds.Encapsulate(boxes[i].bounds);
        }

        return worldBounds;
    }


    private static float CalculateIntersectionVolume(BoundsInt box, BoundsInt region)
    {
        if (!box.Intersects(region))
            return 0f;

        BoundsInt intersection = box.GetIntersection(region);
        return intersection.VolumeFloat();
    }

    private static int CreateMatrixNodeTree(BSPZoneData[] zones, List<BoxMetadata> boxes, List<MatrixBSPNode> matrixNodeList, BoundsInt bounds, Dictionary<(int matrixIndex, int outsideIndex), int> matrixNodeCache, ref int matrixNodeCacheHits)
    {
        if (boxes.Count == 0)
        {
            Debug.LogWarning("Cannot create matrix node tree with no boxes - returning zone 0");
            // Just return zone 0, doesn't matter much since player should always be in a zone
            return 0;
        }

        // Check for boxes that completely fill the bounds - these don't need matrix testing
        List<BoxMetadata> fillingBoxes = new List<BoxMetadata>();
        List<BoxMetadata> nonFillingBoxes = new List<BoxMetadata>();

        foreach (var box in boxes)
        {
            BoundsInt intersection = box.bounds.GetIntersection(bounds);
            if (intersection == bounds && BoxColliderUtils.DoesBoxContainRegion(box.box, bounds))
            {
                fillingBoxes.Add(box);
            }
            else
            {
                nonFillingBoxes.Add(box);
            }
        }

        // If we have boxes that completely fill the bounds, prioritize them
        if (fillingBoxes.Count > 0)
        {
            // Find the highest priority filling box
            BSPZoneData highestPriorityZone = fillingBoxes[0].zone;
            int highestPriority = highestPriorityZone.Priority;

            foreach (var box in fillingBoxes)
            {
                if (box.zone.Priority > highestPriority)
                {
                    highestPriority = box.zone.Priority;
                    highestPriorityZone = box.zone;
                }
            }

            // we can remove nonfillingboxes below the priority threshold
            for(int Idx = nonFillingBoxes.Count-1; Idx >= 0; Idx--)
            {
                BoxMetadata box = nonFillingBoxes[Idx];
                if (box.zone.Priority < highestPriority)
                {
                    nonFillingBoxes.RemoveAt(Idx);
                }
            }

            // Create a matrix node that skips testing and goes directly to the filling zone
            if (nonFillingBoxes.Count == 0)
            {
                // Only filling boxes, create a skip-test matrix node
                MatrixBSPNode skipNode = new MatrixBSPNode();
                skipNode.matrixIndex = -1; // Use -1 since we skip the test
                int zoneIndex = System.Array.IndexOf(zones, highestPriorityZone);
                skipNode.outsideChildIndex = zoneIndex; // Direct to zone since we skip test
#if BSP_DEBUG
                skipNode.boxName = $"[FILLING-{highestPriorityZone.name}]"; // Debug name
#endif

                // Add skip node with caching
                return AddMatrixNodeWithCache(skipNode, matrixNodeList, matrixNodeCache, ref matrixNodeCacheHits);
            }
            else
            {
                // Test non-filling boxes first (sorted by priority), then fall back to the filling zone
                var sortedNonFillingBoxes = SortBoxesByPriority(nonFillingBoxes);
                // Add the highest priority filling box as the fallback at the end
                foreach (var box in fillingBoxes)
                {
                    if (box.zone == highestPriorityZone)
                    {
                        sortedNonFillingBoxes.Add(box);
                        break;
                    }
                }
                return CreateSequentialMatrixNodes(zones, sortedNonFillingBoxes, matrixNodeList, 0, zones, matrixNodeCache, ref matrixNodeCacheHits);
            }
        }

        // No filling boxes, sort by priority and test all boxes normally
        var sortedBoxes = SortBoxesByPriority(boxes);
        return CreateSequentialMatrixNodes(zones, sortedBoxes, matrixNodeList, 0, zones, matrixNodeCache, ref matrixNodeCacheHits);
    }

    private static int CreateSequentialMatrixNodes(BSPZoneData[] zones, List<BoxMetadata> boxes, List<MatrixBSPNode> matrixNodeList, int boxIndex, BSPZoneData[] allZones, Dictionary<(int matrixIndex, int outsideIndex), int> matrixNodeCache, ref int matrixNodeCacheHits)
    {
        // On first call (boxIndex == 0), trim boxes from the end until diversity at tail
        if (boxIndex == 0 && boxes.Count > 1)
        {
            // Remove boxes from end while the last two boxes are from the same zone
            while (boxes.Count > 1 && boxes[boxes.Count - 1].zone == boxes[boxes.Count - 2].zone)
            {
                boxes.RemoveAt(boxes.Count - 1);
            }
        }

        if (boxIndex >= boxes.Count)
        {
            // No more boxes to test - should not happen since last box is the fallback
            return 0;
        }

        BoxMetadata currentBox = boxes[boxIndex];

        // If this is the last box, skip matrix test (it's the fallback)
        if (boxIndex == boxes.Count - 1)
        {
            // Player must be in this zone, return it directly
            MatrixBSPNode fallbackMatrixNode = new MatrixBSPNode();
            fallbackMatrixNode.matrixIndex = -1; // Use -1 since we skip the test
#if BSP_DEBUG
            fallbackMatrixNode.boxName = currentBox.zone.name; // Store box name for debugging
#endif
            int fallbackZoneIndex = System.Array.IndexOf(allZones, currentBox.zone);
            fallbackMatrixNode.outsideChildIndex = fallbackZoneIndex; // Direct to zone since we skip test

            // Add fallback matrix node with caching
            return AddMatrixNodeWithCache(fallbackMatrixNode, matrixNodeList, matrixNodeCache, ref matrixNodeCacheHits);
        }

        // Create a matrix node for this box
        MatrixBSPNode matrixNode = new MatrixBSPNode();
        matrixNode.matrixIndex = currentBox.matrixIndex;
#if BSP_DEBUG
        matrixNode.boxName = currentBox.box.name; // Store box name for debugging
#endif

        // Outside this box: continue to next box
        int outsideResult = CreateSequentialMatrixNodes(zones, boxes, matrixNodeList, boxIndex + 1, allZones, matrixNodeCache, ref matrixNodeCacheHits);
        matrixNode.outsideChildIndex = outsideResult;

        // Add matrix node with caching
        return AddMatrixNodeWithCache(matrixNode, matrixNodeList, matrixNodeCache, ref matrixNodeCacheHits);
    }

    private static int AddMatrixNodeWithCache(MatrixBSPNode matrixNode, List<MatrixBSPNode> matrixNodeList, Dictionary<(int matrixIndex, int outsideIndex), int> matrixNodeCache, ref int matrixNodeCacheHits)
    {
        var cacheKey = (matrixNode.matrixIndex, matrixNode.outsideChildIndex);

        if (matrixNodeCache.TryGetValue(cacheKey, out int existingIndex))
        {
            // Reuse existing matrix node
            matrixNodeCacheHits++;
            return -existingIndex;
        }

        // Add new matrix node
        int newMatrixNodeIndex = matrixNodeList.Count;
        matrixNodeList.Add(matrixNode);
        matrixNodeCache[cacheKey] = newMatrixNodeIndex;

        return -newMatrixNodeIndex; // Return negative matrix node index
    }

    private static List<BoxMetadata> SortBoxesByPriority(List<BoxMetadata> boxes)
    {
        // Sort by priority descending (highest priority first) using built-in List.Sort
        var sortedBoxes = new List<BoxMetadata>(boxes);
        sortedBoxes.Sort((a, b) => b.zone.Priority.CompareTo(a.zone.Priority));
        return sortedBoxes;
    }

    private static void CleanupUnreferencedMatrices(List<MatrixBSPNode> matrixNodeList, List<MatrixZonePair> matricesList)
    {
        // Collect all referenced matrix indices (excluding negative indices)
        var referencedIndices = new HashSet<int>();
        foreach (var matrixNode in matrixNodeList)
        {
            if (matrixNode.matrixIndex >= 0)
            {
                referencedIndices.Add(matrixNode.matrixIndex);
            }
        }

        // Create mapping from old indices to new indices
        var indexMapping = new Dictionary<int, int>();
        var newMatricesList = new List<MatrixZonePair>();

        for (int oldIndex = 0; oldIndex < matricesList.Count; oldIndex++)
        {
            if (referencedIndices.Contains(oldIndex))
            {
                indexMapping[oldIndex] = newMatricesList.Count;
                newMatricesList.Add(matricesList[oldIndex]);
            }
        }

        // Update matrix node indices using the mapping
        for (int i = 0; i < matrixNodeList.Count; i++)
        {
            var matrixNode = matrixNodeList[i];
            if (indexMapping.TryGetValue(matrixNode.matrixIndex, out int newIndex))
            {
                matrixNode.matrixIndex = newIndex;
                matrixNodeList[i] = matrixNode;
            }
        }

        // Replace the original matrices list
        int originalCount = matricesList.Count;
        matricesList.Clear();
        matricesList.AddRange(newMatricesList);

        int removedCount = originalCount - newMatricesList.Count;
        if (removedCount > 0)
        {
            Debug.Log($"Cleaned up {removedCount} unreferenced matrices. Matrices reduced from {originalCount} to {newMatricesList.Count}");
        }
    }
}