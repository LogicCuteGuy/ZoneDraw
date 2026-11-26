using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace LogicCuteGuy.ZoneDraw.Tests
{
    public class ZoneGeometryTests
    {
        static float TriArea(IList<Vector2> p, List<int> t)
        {
            float a = 0f;
            for (int i = 0; i < t.Count; i += 3)
                a += Mathf.Abs(ZoneGeometry.SignedArea(new[] { p[t[i]], p[t[i + 1]], p[t[i + 2]] }));
            return a;
        }

        [Test]
        public void LShape_TriangulatesFully_BothWindings()
        {
            var l = new List<Vector2> { new(0, 0), new(2, 0), new(2, 1), new(1, 1), new(1, 2), new(0, 2) }; // area 3
            Assert.IsFalse(ZoneGeometry.IsConvex(l));
            var t = ZoneGeometry.Triangulate(l);
            Assert.AreEqual(12, t.Count);
            Assert.AreEqual(3f, TriArea(l, t), 1e-4f);

            l.Reverse();
            t = ZoneGeometry.Triangulate(l);
            Assert.AreEqual(3f, TriArea(l, t), 1e-4f);
        }

        [Test]
        public void WallOffset_FrontBackBoth()
        {
            Assert.AreEqual(new Vector2(0.15f, 0.6f), ZoneGeometry.WallOffset(ZoneFaces.Front, 0.3f));
            Assert.AreEqual(new Vector2(-0.15f, 0.6f), ZoneGeometry.WallOffset(ZoneFaces.Back, 0.3f));
            Assert.AreEqual(new Vector2(0f, 0.3f), ZoneGeometry.WallOffset(ZoneFaces.Front | ZoneFaces.Back, 0.3f));
        }

        [Test]
        public void Square_IsConvex()
        {
            Assert.IsTrue(ZoneGeometry.IsConvex(new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) }));
        }
    }
}
