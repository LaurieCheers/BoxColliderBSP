using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class BSPZoneData : MonoBehaviour
{
    [SerializeField] int priority;
    [System.NonSerialized] public List<BoxCollider> boxList;

    public int Priority => priority;

    public string ZoneName => gameObject.name;
}
