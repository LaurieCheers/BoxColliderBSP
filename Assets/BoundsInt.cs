using UnityEngine;

[System.Serializable]
public struct BoundsInt
{
    private const int SCALE_FACTOR = 1000;

    public Vector3Int min;
    public Vector3Int max;

    public BoundsInt(Vector3Int min, Vector3Int max)
    {
        this.min = min;
        this.max = max;
    }

    public BoundsInt(Vector3 center, Vector3 size)
    {
        Vector3 halfSize = size * 0.5f;
        min = FloatToInt(center - halfSize);
        max = FloatToInt(center + halfSize);
    }

    public Vector3Int center
    {
        get { return (min + max) / 2; }
    }

    public Vector3Int size
    {
        get { return max - min; }
    }

    public Vector3 centerFloat
    {
        get { return IntToFloat(center); }
    }

    public Vector3 sizeFloat
    {
        get { return IntToFloat(size); }
    }

    public static Vector3Int FloatToInt(Vector3 v)
    {
        return new Vector3Int(
            Mathf.RoundToInt(v.x * SCALE_FACTOR),
            Mathf.RoundToInt(v.y * SCALE_FACTOR),
            Mathf.RoundToInt(v.z * SCALE_FACTOR)
        );
    }

    public static Vector3 IntToFloat(Vector3Int v)
    {
        return new Vector3(
            ((float)v.x) / SCALE_FACTOR,
            ((float)v.y) / SCALE_FACTOR,
            ((float)v.z) / SCALE_FACTOR
        );
    }

    public static BoundsInt FromBounds(Bounds bounds)
    {
        return new BoundsInt(bounds.center, bounds.size);
    }

    public Bounds ToBounds()
    {
        return new Bounds(centerFloat, sizeFloat);
    }

    public void SetMinMax(Vector3Int min, Vector3Int max)
    {
        this.min = min;
        this.max = max;
    }

    public void SetMinMax(Vector3 min, Vector3 max)
    {
        this.min = FloatToInt(min);
        this.max = FloatToInt(max);
    }

    public void Encapsulate(BoundsInt other)
    {
        min = new Vector3Int(
            Mathf.Min(min.x, other.min.x),
            Mathf.Min(min.y, other.min.y),
            Mathf.Min(min.z, other.min.z)
        );
        max = new Vector3Int(
            Mathf.Max(max.x, other.max.x),
            Mathf.Max(max.y, other.max.y),
            Mathf.Max(max.z, other.max.z)
        );
    }

    public void Expand(float amount)
    {
        int intAmount = Mathf.RoundToInt(amount * SCALE_FACTOR);
        Vector3Int expansion = new Vector3Int(intAmount, intAmount, intAmount);
        min -= expansion;
        max += expansion;
    }

    public bool Intersects(BoundsInt other)
    {
        return (min.x < other.max.x && max.x > other.min.x) &&
               (min.y < other.max.y && max.y > other.min.y) &&
               (min.z < other.max.z && max.z > other.min.z);
    }

    public bool Contains(BoundsInt other)
    {
        return min.x <= other.min.x && min.y <= other.min.y && min.z <= other.min.z &&
               max.x >= other.max.x && max.y >= other.max.y && max.z >= other.max.z;
    }

    public bool Contains(Vector3 point)
    {
        Vector3Int intPoint = FloatToInt(point);
        return intPoint.x >= min.x && intPoint.x <= max.x &&
               intPoint.y >= min.y && intPoint.y <= max.y &&
               intPoint.z >= min.z && intPoint.z <= max.z;
    }

    public BoundsInt GetIntersection(BoundsInt other)
    {
        Vector3Int intersectMin = new Vector3Int(
            Mathf.Max(min.x, other.min.x),
            Mathf.Max(min.y, other.min.y),
            Mathf.Max(min.z, other.min.z)
        );

        Vector3Int intersectMax = new Vector3Int(
            Mathf.Min(max.x, other.max.x),
            Mathf.Min(max.y, other.max.y),
            Mathf.Min(max.z, other.max.z)
        );

        if (intersectMin.x > intersectMax.x ||
            intersectMin.y > intersectMax.y ||
            intersectMin.z > intersectMax.z)
        {
            return new BoundsInt(Vector3Int.zero, Vector3Int.zero);
        }

        return new BoundsInt(intersectMin, intersectMax);
    }

    public long Volume()
    {
        Vector3Int s = size;
        return (long)s.x * s.y * s.z;
    }

    public float VolumeFloat()
    {
        return (float)Volume() / (SCALE_FACTOR * SCALE_FACTOR * SCALE_FACTOR);
    }

    public static bool operator ==(BoundsInt a, BoundsInt b)
    {
        return a.min == b.min && a.max == b.max;
    }

    public static bool operator !=(BoundsInt a, BoundsInt b)
    {
        return !(a == b);
    }

    public override bool Equals(object obj)
    {
        if (obj is BoundsInt other)
            return this == other;
        return false;
    }

    public override int GetHashCode()
    {
        return min.GetHashCode() ^ (max.GetHashCode() << 2);
    }

    public override string ToString()
    {
        return $"BoundsInt(min: {min}, max: {max})";
    }
}