using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UdonSharpEditor;

namespace LogicCuteGuy.ZoneDraw.Editor
{
    /// Turns a ZoneShape into plain colliders under a "_ZoneColliders" child. Derived data: no Undo,
    /// the editor rebakes after undo/redo instead.
    public static class ZoneBaker
    {
        const string RootName = "_ZoneColliders";

        public static void Bake(ZoneShape s)
        {
            if (!s || PrefabUtility.IsPartOfPrefabAsset(s)) return;
            var root = EnsureRoot(s);
            var p = s.points;
            int count = 0;

            if (s.mode == ZoneMode.Barrier)
            {
                var off = ZoneGeometry.WallOffset(s.wallFaces, s.thickness);
                int segs = p.Count < 2 ? 0 : (s.IsLoop && p.Count > 2 ? p.Count : p.Count - 1);
                for (int i = 0; i < segs; i++)
                {
                    Vector3 a = p[i], b = p[(i + 1) % p.Count], d = b - a;
                    if (d.sqrMagnitude < 1e-6f) continue;
                    var go = Child(root, count++, "Wall " + i);
                    Remove<MeshCollider>(go);
                    var bc = GetOrAdd<BoxCollider>(go);
                    go.transform.localPosition = (a + b) * 0.5f;
                    go.transform.localRotation = Quaternion.LookRotation(d, Vector3.up);
                    go.transform.localScale = Vector3.one;
                    bc.center = new Vector3(off.x, (s.height - s.bottomOffset) * 0.5f, 0f);
                    // extend past the ends so corners overlap instead of leaving gaps
                    // ponytail: one-sided pad pokes thickness past inner corners; mitre per corner if that shows
                    bc.size = new Vector3(s.thickness, s.height + s.bottomOffset, d.magnitude + off.y);
                    bc.isTrigger = s.isTrigger;
                    bc.sharedMaterial = s.physicMaterial;
                }
            }
            else if (p.Count >= 3) Prisms(s, root, ref count, "Zone ", s.bottomOffset, s.height);
            // floor: top on the points; ceiling: underside at shape top. Both `thickness` thick.
            if (s.HasGround) Prisms(s, root, ref count, "Ground ", s.thickness, 0f);
            if (s.HasCeiling) Prisms(s, root, ref count, "Ceiling ", -s.height, s.height + s.thickness);

            for (int i = root.childCount - 1; i >= count; i--)
            {
                var go = root.GetChild(i).gameObject;
                var mc = go.GetComponent<MeshCollider>();
                if (mc) FreeMesh(mc);
                Object.DestroyImmediate(go);
            }

            root.gameObject.layer = s.gameObject.layer;
            foreach (Transform c in root) c.gameObject.layer = s.gameObject.layer;

            WriteVisual(s, root);
            WriteScriptingRef(s, root);

            if (!Application.isPlaying) EditorSceneManager.MarkSceneDirty(s.gameObject.scene);
        }

        /// Convex MeshCollider pieces covering the polygon, each point extruded from -bottom to +top.
        static void Prisms(ZoneShape s, Transform root, ref int count, string label, float bottom, float top)
        {
            var p = s.points;
            var flat = new List<Vector2>(p.Count);
            foreach (var v in p) flat.Add(ZoneGeometry.XZ(v));
            var pieces = new List<int[]>();
            if (ZoneGeometry.IsConvex(flat))
            {
                var all = new int[p.Count];
                for (int i = 0; i < all.Length; i++) all[i] = i;
                pieces.Add(all);
            }
            else
            {
                // ponytail: one convex collider per triangle; merge into larger convex pieces (Hertel-Mehlhorn) if counts get big
                var tris = ZoneGeometry.Triangulate(flat);
                for (int i = 0; i < tris.Count; i += 3) pieces.Add(new[] { tris[i], tris[i + 1], tris[i + 2] });
            }

            for (int k = 0; k < pieces.Count; k++)
            {
                var ring = new List<Vector3>();
                foreach (int i in pieces[k]) ring.Add(p[i]);
                var go = Child(root, count++, label + k);
                Remove<BoxCollider>(go);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
                var mc = GetOrAdd<MeshCollider>(go);
                FreeMesh(mc);
                mc.sharedMesh = ZoneGeometry.Prism(ring, bottom, top);
                mc.convex = true;
                mc.isTrigger = s.isTrigger;
                mc.sharedMaterial = s.physicMaterial;
            }
        }

        static void WriteVisual(ZoneShape s, Transform root)
        {
            var mf = root.GetComponent<MeshFilter>();
            var mr = root.GetComponent<MeshRenderer>();
            if (!s.renderMaterial)
            {
                if (mr) Object.DestroyImmediate(mr);
                if (mf) { FreeMesh(mf.sharedMesh); Object.DestroyImmediate(mf); }
                return;
            }
            if (!mf) mf = root.gameObject.AddComponent<MeshFilter>();
            if (!mr)
            {
                mr = root.gameObject.AddComponent<MeshRenderer>();
                // defaults only on create, so user tweaks to the renderer survive rebakes
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            FreeMesh(mf.sharedMesh);
            var caps = new List<float>();
            if ((s.mode == ZoneMode.Zone && s.renderTop) || s.HasCeiling) caps.Add(s.height);
            if (s.HasGround) caps.Add(0f);
            mf.sharedMesh = ZoneGeometry.VisualMesh(s.points, s.IsLoop, s.bottomOffset, s.height, caps.ToArray());
            mr.sharedMaterial = s.renderMaterial;
        }

        public static void Clear(ZoneShape s)
        {
            if (!s.generatedRoot) return;
            foreach (var mc in s.generatedRoot.GetComponentsInChildren<MeshCollider>(true)) FreeMesh(mc);
            Undo.DestroyObjectImmediate(s.generatedRoot.gameObject);
        }

        static void WriteScriptingRef(ZoneShape s, Transform root)
        {
            var area = root.GetComponent<ZoneArea>();
            if (!s.scriptingRef)
            {
                if (!area) return;
                var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(area);
                Object.DestroyImmediate(area);
                if (backing) Object.DestroyImmediate(backing);
                return;
            }
            if (!area) area = root.gameObject.AddUdonSharpComponent<ZoneArea>();
            area.isZone = s.mode == ZoneMode.Zone;
            area.points = s.points.ToArray();
            area.closed = s.IsLoop;
            area.height = s.height;
            area.bottomOffset = s.bottomOffset;
            area.colliders = root.GetComponentsInChildren<Collider>(true);
            var ground = new List<Collider>();
            var ceiling = new List<Collider>();
            foreach (var c in area.colliders)
            {
                if (c.name.StartsWith("Ground ")) ground.Add(c);
                else if (c.name.StartsWith("Ceiling ")) ceiling.Add(c);
            }
            area.groundColliders = ground.ToArray();
            area.ceilingColliders = ceiling.ToArray();
            area.visual = root.GetComponent<MeshRenderer>();
            UdonSharpEditorUtility.CopyProxyToUdon(area);
            EditorUtility.SetDirty(area);
        }

        public static int ColliderCount(ZoneShape s) => s.generatedRoot ? s.generatedRoot.childCount : 0;

        static Transform EnsureRoot(ZoneShape s)
        {
            if (!s.generatedRoot) s.generatedRoot = s.transform.Find(RootName);
            if (!s.generatedRoot)
            {
                var go = new GameObject(RootName);
                go.transform.SetParent(s.transform, false);
                s.generatedRoot = go.transform;
                EditorUtility.SetDirty(s);
            }
            return s.generatedRoot;
        }

        static GameObject Child(Transform root, int i, string name)
        {
            GameObject go;
            if (i < root.childCount) go = root.GetChild(i).gameObject;
            else { go = new GameObject(); go.transform.SetParent(root, false); }
            go.name = name;
            return go;
        }

        static T GetOrAdd<T>(GameObject go) where T : Component => go.GetComponent<T>() ? go.GetComponent<T>() : go.AddComponent<T>();

        static void Remove<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            if (!c) return;
            if (c is MeshCollider mc) FreeMesh(mc);
            Object.DestroyImmediate(c);
        }

        static void FreeMesh(MeshCollider mc)
        {
            FreeMesh(mc.sharedMesh);
            mc.sharedMesh = null;
        }

        static void FreeMesh(Mesh m)
        {
            if (m && !AssetDatabase.Contains(m) && m.name.StartsWith("ZoneDraw ")) Object.DestroyImmediate(m);
        }
    }
}
