using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class BspTestPlayer : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private float moveSpeed = 5f;
    [SerializeField] private bool use3DMovement = false;

    [Header("UI")]
    [SerializeField] private TextMeshPro zoneDisplayText;
    [SerializeField] private TextMeshPro positionDisplayText;

    [Header("BSP")]
    [SerializeField] private BoxBSP bspSystem;

    private string currentZoneName = "None";
    private BSPZoneData currentZone;

    void Start()
    {
        if (bspSystem == null)
            bspSystem = FindObjectOfType<BoxBSP>();

        if (zoneDisplayText == null)
            CreateUI();
    }

    void Update()
    {
        HandleMovement();
        UpdateZoneInfo();
        UpdateUI();
    }

    private void HandleMovement()
    {
        Vector3 movement = Vector3.zero;

        if (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A))
            movement.x -= 1f;
        if (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D))
            movement.x += 1f;
        if (Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W))
        {
            if (use3DMovement)
                movement.z += 1f;
            else
                movement.y += 1f;
        }
        if (Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S))
        {
            if (use3DMovement)
                movement.z -= 1f;
            else
                movement.y -= 1f;
        }

        if (use3DMovement)
        {
            if (Input.GetKey(KeyCode.Q))
                movement.y += 1f;
            if (Input.GetKey(KeyCode.E))
                movement.y -= 1f;
        }

        if (movement != Vector3.zero)
        {
            movement = movement.normalized * moveSpeed * Time.deltaTime;
            transform.position += movement;
        }
    }

    private void UpdateZoneInfo()
    {
        if (bspSystem == null)
            return;

        BSPZoneData newZone = bspSystem.FindZoneAtPoint(transform.position);

        if (newZone != currentZone)
        {
            currentZone = newZone;
            currentZoneName = newZone != null ? newZone.ZoneName : "None";

            if (newZone != null)
                Debug.Log($"Player entered zone: {currentZoneName} (Priority: {newZone.Priority})");
            else
                Debug.Log("Player left all zones");
        }
    }

    private void UpdateUI()
    {
        if (zoneDisplayText != null)
            zoneDisplayText.text = $"Current Zone: {currentZoneName}";

        if (positionDisplayText != null)
        {
            Vector3 pos = transform.position;
            positionDisplayText.text = $"Position: ({pos.x:F1}, {pos.y:F1}, {pos.z:F1})";
        }
    }

    private void CreateUI()
    {
        GameObject zoneTextGO = new GameObject("Zone Display");
        zoneDisplayText = zoneTextGO.AddComponent<TextMeshPro>();
        zoneDisplayText.text = "Current Zone: None";
        zoneDisplayText.fontSize = 24;
        zoneDisplayText.color = Color.white;
        zoneDisplayText.autoSizeTextContainer = true;

        zoneTextGO.transform.position = Camera.main.transform.position + Camera.main.transform.forward * 5f + Vector3.up * 3f + Vector3.left * 2f;
        zoneTextGO.transform.LookAt(Camera.main.transform);
        zoneTextGO.transform.Rotate(0, 180, 0);

        GameObject posTextGO = new GameObject("Position Display");
        positionDisplayText = posTextGO.AddComponent<TextMeshPro>();
        positionDisplayText.text = "Position: (0, 0, 0)";
        positionDisplayText.fontSize = 18;
        positionDisplayText.color = Color.yellow;
        positionDisplayText.autoSizeTextContainer = true;

        posTextGO.transform.position = Camera.main.transform.position + Camera.main.transform.forward * 5f + Vector3.up * 2.5f + Vector3.left * 2f;
        posTextGO.transform.LookAt(Camera.main.transform);
        posTextGO.transform.Rotate(0, 180, 0);
    }

    void OnDrawGizmos()
    {
        // Draw player indicator
        Gizmos.color = currentZone != null ? Color.green : Color.red;
        Gizmos.DrawWireSphere(transform.position, 0.5f);

        if (currentZone != null)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(transform.position + Vector3.up * 2f, Vector3.one * 0.3f);
        }

        // Draw BSP split planes
        if (bspSystem != null && bspSystem.HasCompiledTree())
        {
            DrawBSPSplits();
        }
    }

    private void DrawBSPSplits()
    {
        var tree = bspSystem.GetBSPTree();
        if (tree?.nodes == null) return;

        // Calculate world bounds for visualization
        var allBoxes = FindObjectsOfType<BoxCollider>();
        if (allBoxes.Length == 0) return;

        Bounds worldBounds = new Bounds(allBoxes[0].bounds.center, allBoxes[0].bounds.size);
        foreach (var box in allBoxes)
        {
            worldBounds.Encapsulate(box.bounds);
        }

        // Expand bounds a bit for better visibility
        worldBounds.Expand(2f);

        // Draw only the path the player is taking
        DrawPlayerPath(tree, transform.position, tree.rootIndex, worldBounds, 0);
    }

    private void DrawPlayerPath(SerializableBSPTree tree, Vector3 playerPos, int nodeIndex, Bounds bounds, int depth)
    {
        // Negative indices reference zones directly
        /*if (nodeIndex < 0)
        {
            // Draw leaf bounds in yellow
            Gizmos.color = new Color(1f, 1f, 0f, 0.3f);
            Gizmos.DrawWireCube(bounds.center, bounds.size);
            return;
        }*/

        if (nodeIndex >= tree.nodes.Length || depth >= tree.nodes.Length) return;

        var node = tree.nodes[nodeIndex];

        // Color based on depth and axis
        Color splitColor = GetAxisColor(node.axis, depth);
        Gizmos.color = splitColor;

        // Handle Zone nodes (direct zone reference)
        if (node.axis == SerializableBSPNode.Axis.Zone)
        {
            // Draw zone bounds in green
            Gizmos.color = new Color(0f, 1f, 0f, 0.5f); // Green for zone nodes
            Gizmos.DrawWireCube(bounds.center, bounds.size);
            return;
        }
        // Handle Matrix nodes differently from spatial split nodes
        else if (node.axis == SerializableBSPNode.Axis.MatrixChain || node.axis == SerializableBSPNode.Axis.MatrixFinal)
        {
            // Perform actual matrix test and visualize the box
            if (node.matrixIndex >= 0 && node.matrixIndex < tree.matrices.Length)
            {
                var matrixZonePair = tree.matrices[node.matrixIndex];
                Vector3 normalizedPoint = matrixZonePair.matrix.MultiplyPoint3x4(playerPos);
                bool isInside = Mathf.Abs(normalizedPoint.x) <= 1f &&
                               Mathf.Abs(normalizedPoint.y) <= 1f &&
                               Mathf.Abs(normalizedPoint.z) <= 1f;

                // Set color based on test result
                Gizmos.color = isInside ? Color.green : Color.red;

                // Set the matrix transform and draw the box
                Matrix4x4 originalMatrix = Gizmos.matrix;
                Gizmos.matrix = matrixZonePair.matrix.inverse; // Inverse to go from normalized space back to world space
                Gizmos.DrawWireCube(Vector3.zero, Vector3.one * 2f); // Draw 2x2x2 cube centered at origin
                Gizmos.matrix = originalMatrix; // Restore original matrix

                if (!isInside && node.axis == SerializableBSPNode.Axis.MatrixChain)
                    DrawPlayerPath(tree, playerPos, node.outsideChildIndex, bounds, depth+1);
            }
            else
            {
                // Fallback for invalid matrix index
                Gizmos.color = new Color(1f, 0f, 1f, 0.5f); // Magenta for invalid matrix nodes
                Gizmos.DrawWireCube(bounds.center, bounds.size);
            }
            return;
        }

        // Draw the split plane
        DrawSplitPlane(node.axis, node.splitValue, bounds);

        // Calculate child bounds for spatial nodes
        Bounds leftBounds = bounds;
        Bounds rightBounds = bounds;

        switch (node.axis)
        {
            case SerializableBSPNode.Axis.X:
                leftBounds.SetMinMax(bounds.min, new Vector3(node.splitValue, bounds.max.y, bounds.max.z));
                rightBounds.SetMinMax(new Vector3(node.splitValue, bounds.min.y, bounds.min.z), bounds.max);
                break;
            case SerializableBSPNode.Axis.Y:
                leftBounds.SetMinMax(bounds.min, new Vector3(bounds.max.x, node.splitValue, bounds.max.z));
                rightBounds.SetMinMax(new Vector3(bounds.min.x, node.splitValue, bounds.min.z), bounds.max);
                break;
            case SerializableBSPNode.Axis.Z:
                leftBounds.SetMinMax(bounds.min, new Vector3(bounds.max.x, bounds.max.y, node.splitValue));
                rightBounds.SetMinMax(new Vector3(bounds.min.x, bounds.min.y, node.splitValue), bounds.max);
                break;
        }

        // Follow only the path the player would take
        float playerAxisValue = GetAxisValue(playerPos, node.axis);
        if (playerAxisValue < node.splitValue)
        {
            // Player goes left
            DrawPlayerPath(tree, playerPos, node.leftChildIndex, leftBounds, depth + 1);
        }
        else
        {
            // Player goes right
            DrawPlayerPath(tree, playerPos, node.rightChildIndex, rightBounds, depth + 1);
        }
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

    private void DrawSplitPlane(SerializableBSPNode.Axis axis, float splitValue, Bounds bounds)
    {
        Vector3 center = bounds.center;
        Vector3 size = bounds.size;

        switch (axis)
        {
            case SerializableBSPNode.Axis.X:
                center.x = splitValue;
                // Draw cross on YZ plane
                Gizmos.DrawLine(new Vector3(splitValue, bounds.min.y, bounds.min.z),
                               new Vector3(splitValue, bounds.max.y, bounds.max.z));
                Gizmos.DrawLine(new Vector3(splitValue, bounds.max.y, bounds.min.z),
                               new Vector3(splitValue, bounds.min.y, bounds.max.z));
                break;
            case SerializableBSPNode.Axis.Y:
                center.y = splitValue;
                // Draw cross on XZ plane
                Gizmos.DrawLine(new Vector3(bounds.min.x, splitValue, bounds.min.z),
                               new Vector3(bounds.max.x, splitValue, bounds.max.z));
                Gizmos.DrawLine(new Vector3(bounds.max.x, splitValue, bounds.min.z),
                               new Vector3(bounds.min.x, splitValue, bounds.max.z));
                break;
            case SerializableBSPNode.Axis.Z:
                center.z = splitValue;
                // Draw cross on XY plane
                Gizmos.DrawLine(new Vector3(bounds.min.x, bounds.min.y, splitValue),
                               new Vector3(bounds.max.x, bounds.max.y, splitValue));
                Gizmos.DrawLine(new Vector3(bounds.max.x, bounds.min.y, splitValue),
                               new Vector3(bounds.min.x, bounds.max.y, splitValue));
                break;
        }
    }

    private Color GetAxisColor(SerializableBSPNode.Axis axis, int depth)
    {
        float alpha = 1f - (depth * 0.15f); // Fade deeper splits
        alpha = Mathf.Max(alpha, 0.3f);

        switch (axis)
        {
            case SerializableBSPNode.Axis.X:
                return new Color(1f, 0f, 0f, alpha); // Red for X
            case SerializableBSPNode.Axis.Y:
                return new Color(0f, 1f, 0f, alpha); // Green for Y
            case SerializableBSPNode.Axis.Z:
                return new Color(0f, 0f, 1f, alpha); // Blue for Z
            case SerializableBSPNode.Axis.MatrixChain:
                return new Color(1f, 0f, 1f, alpha); // Magenta for MatrixChain
            case SerializableBSPNode.Axis.MatrixFinal:
                return new Color(0.5f, 0f, 1f, alpha); // Purple for MatrixFinal
            case SerializableBSPNode.Axis.Zone:
                return new Color(0f, 1f, 0f, alpha); // Green for Zone
            default:
                return new Color(1f, 1f, 1f, alpha);
        }
    }
}