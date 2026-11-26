using System.Collections.Generic;
using UnityEngine;

namespace LogicCuteGuy.ZoneDraw
{
    /// Polygon helpers on the XZ plane.
    public static class ZoneGeometry
    {
        public static Vector2 XZ(Vector3 v) => new Vector2(v.x, v.z);

        public static float SignedArea(IList<Vector2> p)
        {
            float a = 0f;
            for (int i = 0, j = p.Count - 1; i < p.Count; j = i++) a += p[j].x * p[i].y - p[i].x * p[j].y;
            return a * 0.5f;
        }

        static float Cross(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);

        public static bool IsConvex(IList<Vector2> p)
        {
            int n = p.Count, sign = 0;
            if (n < 3) return false;
            for (int i = 0; i < n; i++)
            {
                float c = Cross(p[i], p[(i + 1) % n], p[(i + 2) % n]);
                if (Mathf.Abs(c) < 1e-6f) continue;
                int s = c > 0 ? 1 : -1;
                if (sign == 0) sign = s;
                else if (s != sign) return false;
            }
            return sign != 0;
        }

        /// Ear clipping. Returns triangle indices into p. Assumes a simple (non self-intersecting) polygon.
        public static List<int> Triangulate(IList<Vector2> p)
        {
            var tris = new List<int>();
            int n = p.Count;
            if (n < 3) return tris;
            var idx = new List<int>(n);
            for (int i = 0; i < n; i++) idx.Add(i);
            if (SignedArea(p) < 0) idx.Reverse(); // work in CCW

            int guard = n * n;
            while (idx.Count > 3 && guard-- > 0)
            {
                bool clipped = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    int a = idx[(i + idx.Count - 1) % idx.Count], b = idx[i], c = idx[(i + 1) % idx.Count];
                    if (Cross(p[a], p[b], p[c]) <= 1e-6f) continue; // reflex or flat
                    bool inside = false;
                    foreach (int k in idx)
                    {
                        if (k == a || k == b || k == c) continue;
                        if (Cross(p[a], p[b], p[k]) >= 0 && Cross(p[b], p[c], p[k]) >= 0 && Cross(p[c], p[a], p[k]) >= 0) { inside = true; break; }
                    }
                    if (inside) continue;
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    idx.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped) break; // degenerate / self-intersecting input
            }
            if (idx.Count == 3) { tris.Add(idx[0]); tris.Add(idx[1]); tris.Add(idx[2]); }
            return tris;
        }

        /// Double-sided render mesh: wall strip along the points + a polygon cap at each height in `caps`
        /// (offset from the points: 0 = floor, top = roof).
        /// UV: u = distance along path, v = 0..1 up the wall, both in units of wall height so texels stay square.
        public static Mesh VisualMesh(IList<Vector3> p, bool loop, float bottom, float top, params float[] caps)
        {
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            int n = p.Count;
            float h = top + bottom > 0f ? top + bottom : 1f, dist = 0f;
            int segs = n < 2 ? 0 : (loop && n > 2 ? n : n - 1);
            for (int i = 0; i < segs; i++)
            {
                Vector3 a = p[i], b = p[(i + 1) % n];
                float len = Vector3.Distance(a, b);
                int k = v.Count;
                v.Add(a + Vector3.down * bottom); v.Add(b + Vector3.down * bottom);
                v.Add(b + Vector3.up * top); v.Add(a + Vector3.up * top);
                uv.Add(new Vector2(dist / h, 0f)); uv.Add(new Vector2((dist + len) / h, 0f));
                uv.Add(new Vector2((dist + len) / h, 1f)); uv.Add(new Vector2(dist / h, 1f));
                t.Add(k); t.Add(k + 2); t.Add(k + 1);
                t.Add(k); t.Add(k + 3); t.Add(k + 2);
                dist += len;
            }
            if (n >= 3 && caps != null && caps.Length > 0)
            {
                var flat = new List<Vector2>(n);
                foreach (var q in p) flat.Add(XZ(q));
                var tri = Triangulate(flat);
                foreach (float y in caps)
                {
                    int k = v.Count;
                    foreach (var q in p) { v.Add(q + Vector3.up * y); uv.Add(XZ(q) / h); }
                    foreach (int i in tri) t.Add(k + i);
                }
            }
            // back faces: duplicate verts so each side gets its own normals
            int vc = v.Count, tc = t.Count;
            for (int i = 0; i < vc; i++) { v.Add(v[i]); uv.Add(uv[i]); }
            for (int i = 0; i < tc; i += 3) { t.Add(t[i] + vc); t.Add(t[i + 2] + vc); t.Add(t[i + 1] + vc); }

            var m = new Mesh { name = "ZoneDraw Visual" };
            if (v.Count > 65535) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        /// Barrier wall box in wall space (x = right of travel, z = along segment): returns (centerX, lengthPad).
        /// One side only: box shifted fully to that side, padded by 2*thickness so outer corners still close.
        public static Vector2 WallOffset(ZoneFaces faces, float thickness)
        {
            if (faces == ZoneFaces.Front) return new Vector2(thickness * 0.5f, thickness * 2f);
            if (faces == ZoneFaces.Back) return new Vector2(-thickness * 0.5f, thickness * 2f);
            return new Vector2(0f, thickness); // both (or none): centred
        }

        /// Prism from a convex ring: each point extended down by bottom and up by top.
        public static Mesh Prism(IList<Vector3> ring, float bottom, float top)
        {
            int n = ring.Count;
            var v = new Vector3[n * 2];
            for (int i = 0; i < n; i++)
            {
                v[i] = ring[i] + Vector3.down * bottom;
                v[i + n] = ring[i] + Vector3.up * top;
            }
            var t = new List<int>();
            for (int i = 1; i < n - 1; i++)
            {
                t.Add(0); t.Add(i + 1); t.Add(i);             // bottom
                t.Add(n); t.Add(n + i); t.Add(n + i + 1);     // top
            }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                t.Add(i); t.Add(j); t.Add(n + j);
                t.Add(i); t.Add(n + j); t.Add(n + i);
            }
            var m = new Mesh { name = "ZoneDraw Prism", vertices = v, triangles = t.ToArray() };
            m.RecalculateBounds();
            return m;
        }
    }
}
