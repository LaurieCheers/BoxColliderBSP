using UnityEngine;

public static class BoxColliderUtils
{
    /// <summary>
    /// Generates a transformation matrix that converts world space points into a BoxCollider's
    /// normalized local space where the box extends from -1 to +1 on each axis.
    ///
    /// After applying this matrix, you can check if a point is inside the box by testing:
    /// Mathf.Abs(transformedPoint.x) <= 1 &&
    /// Mathf.Abs(transformedPoint.y) <= 1 &&
    /// Mathf.Abs(transformedPoint.z) <= 1
    /// </summary>
    /// <param name="boxCollider">The BoxCollider to generate the matrix for</param>
    /// <returns>Matrix that transforms world points to normalized box local space</returns>
    public static Matrix4x4 GetWorldToNormalizedBoxMatrix(BoxCollider boxCollider)
    {
        Transform transform = boxCollider.transform;
        Vector3 boxCenter = boxCollider.center;
        Vector3 boxSize = boxCollider.size;

        // Step 1: World to local transform matrix (handles rotation, position, scale)
        Matrix4x4 worldToLocal = transform.worldToLocalMatrix;

        // Step 2: Translate by the box center offset
        Matrix4x4 centerOffset = Matrix4x4.Translate(-boxCenter);

        // Step 3: Scale to normalize the box to [-1, 1] on each axis
        // We need to divide by half the size to get from [-size/2, size/2] to [-1, 1]
        Vector3 normalizeScale = new Vector3(
            boxSize.x != 0 ? 2f / boxSize.x : 1f,
            boxSize.y != 0 ? 2f / boxSize.y : 1f,
            boxSize.z != 0 ? 2f / boxSize.z : 1f
        );
        Matrix4x4 normalizationMatrix = Matrix4x4.Scale(normalizeScale);

        // Combine all transformations: normalize * centerOffset * worldToLocal
        return normalizationMatrix * centerOffset * worldToLocal;
    }



    /// <summary>
    /// Checks if a world space point is inside the given BoxCollider
    /// </summary>
    /// <param name="boxCollider">The BoxCollider to test against</param>
    /// <param name="worldPoint">Point in world space</param>
    /// <returns>True if the point is inside the box</returns>
    public static bool DoesBoxContainPoint(BoxCollider boxCollider, Vector3 worldPoint)
    {
        Matrix4x4 worldToBox = GetWorldToNormalizedBoxMatrix(boxCollider);
        Vector3 normalizedPoint = worldToBox.MultiplyPoint3x4(worldPoint);

        return Mathf.Abs(normalizedPoint.x) <= 1f &&
               Mathf.Abs(normalizedPoint.y) <= 1f &&
               Mathf.Abs(normalizedPoint.z) <= 1f;
    }

    /// <summary>
    /// Checks if one box completely contains another box in 3D space, accounting for rotation.
    /// </summary>
    /// <param name="containerBox">The box that might contain the other</param>
    /// <param name="containedBox">The box that might be contained</param>
    /// <returns>True if containerBox completely contains containedBox</returns>
    public static bool DoesBoxContainBox(BoxCollider containerBox, BoxCollider containedBox)
    {
        // Get world-space center and half-size of the contained box
        Transform transform = containedBox.transform;
        Vector3 worldCenter = transform.TransformPoint(containedBox.center);
        Vector3 halfSize = containedBox.size * 0.5f;

        // Transform half-size vectors to world space (accounting for rotation and scale)
        Vector3 worldHalfX = transform.TransformVector(new Vector3(halfSize.x, 0, 0));
        Vector3 worldHalfY = transform.TransformVector(new Vector3(0, halfSize.y, 0));
        Vector3 worldHalfZ = transform.TransformVector(new Vector3(0, 0, halfSize.z));

        // Test all 8 corners of the contained box
        if (!DoesBoxContainPoint(containerBox, worldCenter - worldHalfX - worldHalfY - worldHalfZ) ||
            !DoesBoxContainPoint(containerBox, worldCenter + worldHalfX - worldHalfY - worldHalfZ) ||
            !DoesBoxContainPoint(containerBox, worldCenter - worldHalfX + worldHalfY - worldHalfZ) ||
            !DoesBoxContainPoint(containerBox, worldCenter + worldHalfX + worldHalfY - worldHalfZ) ||
            !DoesBoxContainPoint(containerBox, worldCenter - worldHalfX - worldHalfY + worldHalfZ) ||
            !DoesBoxContainPoint(containerBox, worldCenter + worldHalfX - worldHalfY + worldHalfZ) ||
            !DoesBoxContainPoint(containerBox, worldCenter - worldHalfX + worldHalfY + worldHalfZ) ||
            !DoesBoxContainPoint(containerBox, worldCenter + worldHalfX + worldHalfY + worldHalfZ)
        )
            return false;

        return true;
    }

    /// <summary>
    /// Checks if a box completely contains a region bounds in 3D space, accounting for rotation.
    /// </summary>
    /// <param name="box">The box that might contain the region</param>
    /// <param name="regionBounds">The BoundsInt region to test</param>
    /// <returns>True if box completely contains the region bounds</returns>
    public static bool DoesBoxContainRegion(BoxCollider box, BoundsInt regionBounds)
    {
        Matrix4x4 boxMatrix = GetWorldToNormalizedBoxMatrix(box);

        // Test all 8 corners of the region bounds
        Vector3 regionMin = BoundsInt.IntToFloat(regionBounds.min);
        Vector3 regionMax = BoundsInt.IntToFloat(regionBounds.max);

        Vector3[] corners = {
            new Vector3(regionMin.x, regionMin.y, regionMin.z),
            new Vector3(regionMax.x, regionMin.y, regionMin.z),
            new Vector3(regionMin.x, regionMax.y, regionMin.z),
            new Vector3(regionMax.x, regionMax.y, regionMin.z),
            new Vector3(regionMin.x, regionMin.y, regionMax.z),
            new Vector3(regionMax.x, regionMin.y, regionMax.z),
            new Vector3(regionMin.x, regionMax.y, regionMax.z),
            new Vector3(regionMax.x, regionMax.y, regionMax.z)
        };

        foreach (Vector3 corner in corners)
        {
            Vector3 normalizedPoint = boxMatrix.MultiplyPoint3x4(corner);

            // If any corner is outside the box, it doesn't fully contain the region
            if (Mathf.Abs(normalizedPoint.x) > 1f ||
                Mathf.Abs(normalizedPoint.y) > 1f ||
                Mathf.Abs(normalizedPoint.z) > 1f)
            {
                return false;
            }
        }

        return true;
    }
}