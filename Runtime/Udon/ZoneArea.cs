using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace LogicCuteGuy.ZoneDraw
{
    /// Runtime handle for a baked ZoneDraw shape. Filled by the baker; reference it from your own Udon scripts.
    /// Lives on the "_ZoneColliders" object; points are in this transform's local space.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ZoneArea : UdonSharpBehaviour
    {
        public bool isZone;
        public Vector3[] points;
        public bool closed;
        public float height;
        public float bottomOffset;
        public Collider[] colliders;
        /// Barrier only: floor / ceiling slabs (subset of colliders). Empty when not baked.
        public Collider[] groundColliders;
        public Collider[] ceilingColliders;
        public Renderer visual;

        /// Zone: point inside the extruded polygon. Barrier: always false.
        public bool Contains(Vector3 worldPos)
        {
            if (!isZone || points == null || points.Length < 3) return false;
            Vector3 p = transform.InverseTransformPoint(worldPos);
            float minY = float.MaxValue, maxY = float.MinValue;
            bool inside = false;
            int n = points.Length;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector3 a = points[i], b = points[j];
                if (a.y < minY) minY = a.y;
                if (a.y > maxY) maxY = a.y;
                if ((a.z > p.z) != (b.z > p.z) && p.x < (b.x - a.x) * (p.z - a.z) / (b.z - a.z) + a.x) inside = !inside;
            }
            // ponytail: Y range uses min/max over all points, not per-point height under p
            return inside && p.y >= minY - bottomOffset && p.y <= maxY + height;
        }

        public bool IsPlayerInside(VRCPlayerApi player)
        {
            return Utilities.IsValid(player) && Contains(player.GetPosition());
        }

        public bool IsLocalPlayerInside()
        {
            return IsPlayerInside(Networking.LocalPlayer);
        }

        /// Turn the barrier/zone on or off (e.g. open a gate).
        public void SetCollidersEnabled(bool on)
        {
            if (colliders == null) return;
            foreach (Collider c in colliders) if (Utilities.IsValid(c)) c.enabled = on;
        }

        public void EnableColliders() { SetCollidersEnabled(true); }
        public void DisableColliders() { SetCollidersEnabled(false); }

        /// Barrier room: turn only the floor slab on/off (walls and ceiling untouched).
        public void SetGroundEnabled(bool on) { SetEnabled(groundColliders, on); }
        public void EnableGround() { SetGroundEnabled(true); }
        public void DisableGround() { SetGroundEnabled(false); }
        public bool IsGroundEnabled() { return AnyEnabled(groundColliders); }

        /// Barrier room: turn only the ceiling slab on/off (walls and floor untouched).
        public void SetCeilingEnabled(bool on) { SetEnabled(ceilingColliders, on); }
        public void EnableCeiling() { SetCeilingEnabled(true); }
        public void DisableCeiling() { SetCeilingEnabled(false); }
        public bool IsCeilingEnabled() { return AnyEnabled(ceilingColliders); }

        void SetEnabled(Collider[] list, bool on)
        {
            if (list == null) return;
            foreach (Collider c in list) if (Utilities.IsValid(c)) c.enabled = on;
        }

        bool AnyEnabled(Collider[] list)
        {
            if (list == null) return false;
            foreach (Collider c in list) if (Utilities.IsValid(c) && c.enabled) return true;
            return false;
        }

        /// Show/hide the custom-material mesh (null when no render material is set).
        public void SetVisualEnabled(bool on)
        {
            if (Utilities.IsValid(visual)) visual.enabled = on;
        }

        public void ShowVisual() { SetVisualEnabled(true); }
        public void HideVisual() { SetVisualEnabled(false); }
    }
}
