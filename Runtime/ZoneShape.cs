using System.Collections.Generic;
using UnityEngine;
using VRC.SDKBase;

namespace LogicCuteGuy.ZoneDraw
{
    public enum ZoneMode { Barrier, Zone }
    /// Barrier wall: which side of the line the collider thickness sits on. Front = right of point order (Reverse flips it). Both = centred.
    [System.Flags] public enum ZoneFaces { Front = 1, Back = 2 }

    /// Authoring-only: draw points in the Scene view, bake to plain colliders under a child.
    /// IEditorOnly => VRChat strips this component on build; the baked colliders stay.
    [DisallowMultipleComponent]
    [AddComponentMenu("LogicCuteGuy/Zone Shape")]
    public class ZoneShape : MonoBehaviour, IEditorOnly
    {
        public ZoneMode mode = ZoneMode.Barrier;
        [Tooltip("Points in local space.")]
        public List<Vector3> points = new List<Vector3>();
        [Tooltip("Barrier: connect last point back to first. Zones are always closed.")]
        public bool closed;
        [Min(0.01f)] public float height = 3f;
        [Tooltip("How far the shape extends below the points (covers uneven ground).")]
        [Min(0f)] public float bottomOffset = 0.5f;
        [Min(0.01f)] public float thickness = 0.3f;
        [Tooltip("Barrier only: side of the line the wall thickness sits on. Front = right of point order (Reverse flips). Both = centred.")]
        public ZoneFaces wallFaces = ZoneFaces.Front | ZoneFaces.Back;
        [Tooltip("Closed shape only: add a floor slab whose top sits on the points (thickness thick, going down).")]
        public bool groundCollider;
        [Tooltip("Closed shape only: add a ceiling slab whose underside sits at the shape top (thickness thick, going up).")]
        public bool ceilingCollider;
        public bool isTrigger;
        public PhysicMaterial physicMaterial;
        [Tooltip("Optional. Makes the shape visible (force field, fence, zone highlight). Double-sided mesh, UVs tile by world size.")]
        public Material renderMaterial;
        [Tooltip("Zone only: render the top cap too.")]
        public bool renderTop = true;
        [Tooltip("Add a ZoneArea (UdonSharp) on the baked object so Udon scripts can reference it: Contains(), IsPlayerInside(), SetCollidersEnabled().")]
        public bool scriptingRef = true;

        [Tooltip("Raycast onto colliders when placing points; otherwise uses a flat plane at this object's height.")]
        public bool snapToSurface = true;
        [Tooltip("World XZ grid snap. 0 = off.")]
        [Min(0f)] public float gridSnap;
        public bool autoBake = true;
        public Color color = new Color(0.25f, 0.8f, 1f, 1f);

        [HideInInspector] public Transform generatedRoot;

        public bool IsLoop => mode != ZoneMode.Barrier || closed;
        /// Ground/ceiling slabs need a closed barrier with a real polygon.
        public bool CanSlab => IsLoop && points.Count >= 3;
        public bool HasGround => CanSlab && groundCollider;
        public bool HasCeiling => CanSlab && ceilingCollider;
    }
}
