using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace LogicCuteGuy.ZoneDraw.Editor
{
    [CustomEditor(typeof(ZoneShape))]
    public class ZoneShapeEditor : UnityEditor.Editor
    {
        internal static bool StartEditingNext;

        bool _editing;
        int _selected = -1;
        int _undoGroup;
        bool _dirty;
        bool _hasHover;
        Vector3 _hover;

        ZoneShape Shape => (ZoneShape)target;

        void OnEnable()
        {
            Undo.undoRedoPerformed += OnUndoRedo;
            if (StartEditingNext) { _editing = true; StartEditingNext = false; }
        }

        void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            if (_editing) Tools.hidden = false;
        }

        void OnUndoRedo()
        {
            if (!Shape) return;
            _selected = Mathf.Min(_selected, Shape.points.Count - 1);
            if (Shape.autoBake) ZoneBaker.Bake(Shape);
            Repaint();
        }

        void SetEditing(bool on)
        {
            _editing = on;
            Tools.hidden = on;
            if (!on && _dirty) { ZoneBaker.Bake(Shape); _dirty = false; }
            SceneView.RepaintAll();
            Repaint();
        }

        // ---------------- Inspector ----------------

        public override void OnInspectorGUI()
        {
            var s = Shape;
            serializedObject.Update();

            var bg = GUI.backgroundColor;
            GUI.backgroundColor = _editing ? new Color(1f, 0.55f, 0.3f) : new Color(0.45f, 0.9f, 1f);
            if (GUILayout.Button(_editing ? "■  Stop Drawing  (Esc)" : "✎  Draw / Edit Points", GUILayout.Height(34)))
                SetEditing(!_editing);
            GUI.backgroundColor = bg;

            if (_editing)
                EditorGUILayout.HelpBox(
                    "Click: add point      Drag point: move      Up arrow: change height\n" +
                    "Click a cyan dot: insert point      Ctrl+Click / Delete: remove point\n" +
                    "Esc / Enter: finish", MessageType.Info);

            EditorGUI.BeginChangeCheck();

            var mode = serializedObject.FindProperty(nameof(ZoneShape.mode));
            int m = GUILayout.Toolbar(mode.enumValueIndex, new[] { "🧱 Barrier (walls)", "▣ Zone (volume)" }, GUILayout.Height(24));
            if (m != mode.enumValueIndex)
            {
                mode.enumValueIndex = m;
                serializedObject.FindProperty(nameof(ZoneShape.isTrigger)).boolValue = m == (int)ZoneMode.Zone;
            }

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Shape", EditorStyles.boldLabel);
            if (s.mode == ZoneMode.Barrier) Prop(nameof(ZoneShape.closed));
            if (s.mode == ZoneMode.Barrier || s.groundCollider || s.ceilingCollider) Prop(nameof(ZoneShape.thickness));
            if (s.mode == ZoneMode.Barrier) Prop(nameof(ZoneShape.wallFaces));
            Prop(nameof(ZoneShape.height));
            Prop(nameof(ZoneShape.bottomOffset));

            EditorGUILayout.LabelField("Collider", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(!s.IsLoop))
            {
                Prop(nameof(ZoneShape.groundCollider));
                Prop(nameof(ZoneShape.ceilingCollider));
            }
            if (!s.IsLoop)
                EditorGUILayout.HelpBox("Ground / Ceiling need Closed on.", MessageType.Info);
            Prop(nameof(ZoneShape.isTrigger));
            Prop(nameof(ZoneShape.physicMaterial));
            Prop(nameof(ZoneShape.scriptingRef));

            EditorGUILayout.LabelField("Visual", EditorStyles.boldLabel);
            Prop(nameof(ZoneShape.renderMaterial));
            if (s.mode == ZoneMode.Zone && s.renderMaterial) Prop(nameof(ZoneShape.renderTop));

            EditorGUILayout.LabelField("Drawing", EditorStyles.boldLabel);
            Prop(nameof(ZoneShape.snapToSurface));
            Prop(nameof(ZoneShape.gridSnap));
            Prop(nameof(ZoneShape.color));
            Prop(nameof(ZoneShape.autoBake));
            Prop(nameof(ZoneShape.points));

            bool changed = EditorGUI.EndChangeCheck();
            serializedObject.ApplyModifiedProperties();

            EditorGUILayout.Space(6);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Reverse")) Edit("Reverse Points", () => s.points.Reverse());
                if (GUILayout.Button("Drop To Ground")) Edit("Drop Points", () => DropToGround(s));
                if (GUILayout.Button("Flatten")) Edit("Flatten Points", () =>
                {
                    for (int i = 0; i < s.points.Count; i++) { var p = s.points[i]; p.y = 0f; s.points[i] = p; }
                });
                if (GUILayout.Button("Clear")) Edit("Clear Points", () => { s.points.Clear(); _selected = -1; });
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUI.backgroundColor = new Color(0.5f, 1f, 0.6f);
                if (GUILayout.Button("Bake Colliders", GUILayout.Height(26))) ZoneBaker.Bake(s);
                GUI.backgroundColor = bg;
                if (GUILayout.Button("Remove Colliders", GUILayout.Height(26))) ZoneBaker.Clear(s);
            }

            int need = s.mode == ZoneMode.Barrier ? 2 : 3;
            if (s.points.Count < need)
                EditorGUILayout.HelpBox($"{s.mode} needs at least {need} points.", MessageType.Warning);
            else
                EditorGUILayout.LabelField($"{s.points.Count} points  •  {ZoneBaker.ColliderCount(s)} colliders", EditorStyles.miniLabel);

            if (changed) MarkChanged();
        }

        void Prop(string name) => EditorGUILayout.PropertyField(serializedObject.FindProperty(name), true);

        void Edit(string undo, System.Action a)
        {
            Undo.RecordObject(Shape, undo);
            a();
            MarkChanged();
        }

        void MarkChanged()
        {
            EditorUtility.SetDirty(Shape);
            if (Shape.autoBake && GUIUtility.hotControl == 0) ZoneBaker.Bake(Shape);
            else _dirty = true;
            SceneView.RepaintAll();
        }

        // ---------------- Scene ----------------

        void OnSceneGUI()
        {
            var s = Shape;
            var t = s.transform;
            var e = Event.current;

            DrawPreview(s, true);
            if (!_editing) return;
            Tools.hidden = true;

            int defaultId = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(defaultId);

            if (e.type == EventType.KeyDown)
            {
                if (e.keyCode == KeyCode.Escape || e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                { SetEditing(false); e.Use(); return; }
                if ((e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace) && _selected >= 0 && _selected < s.points.Count)
                { RemovePoint(_selected); e.Use(); }
            }

            var pts = s.points;

            // insert dots on segment midpoints
            int segs = pts.Count < 2 ? 0 : (s.IsLoop && pts.Count > 2 ? pts.Count : pts.Count - 1);
            for (int i = 0; i < segs; i++)
            {
                Vector3 mid = t.TransformPoint((pts[i] + pts[(i + 1) % pts.Count]) * 0.5f);
                float sz = HandleUtility.GetHandleSize(mid) * 0.045f;
                Handles.color = new Color(0.3f, 1f, 1f, 0.9f);
                if (Handles.Button(mid, Quaternion.identity, sz, sz * 1.6f, Handles.DotHandleCap))
                {
                    Undo.RecordObject(s, "Insert Zone Point");
                    pts.Insert(i + 1, t.InverseTransformPoint(mid));
                    _selected = i + 1;
                    MarkChanged();
                    GUIUtility.ExitGUI();
                }
            }

            // point handles
            for (int i = 0; i < pts.Count; i++) PointHandle(s, i, e);

            // vertical slider on selected point
            if (_selected >= 0 && _selected < pts.Count)
            {
                Vector3 w = t.TransformPoint(pts[_selected]);
                Handles.color = Handles.yAxisColor;
                EditorGUI.BeginChangeCheck();
                Vector3 nw = Handles.Slider(w, t.up, HandleUtility.GetHandleSize(w) * 0.8f, Handles.ArrowHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(s, "Move Zone Point");
                    pts[_selected] = t.InverseTransformPoint(nw);
                    MarkChanged();
                }
            }

            // empty-space click adds a point; hover ghost
            if (HandleUtility.nearestControl == defaultId)
            {
                if (e.type == EventType.MouseMove)
                {
                    _hasHover = Pick(s, e.mousePosition, null, out _hover);
                    SceneView.RepaintAll();
                }
                else if (e.type == EventType.MouseDown && e.button == 0 && !e.alt)
                {
                    if (Pick(s, e.mousePosition, null, out var w))
                    {
                        Undo.RecordObject(s, "Add Zone Point");
                        pts.Add(t.InverseTransformPoint(w));
                        _selected = pts.Count - 1;
                        MarkChanged();
                    }
                    e.Use();
                }
            }
            else if (e.type == EventType.MouseMove) _hasHover = false;

            if (_hasHover && e.type == EventType.Repaint) DrawGhost(s);

            if (_dirty && GUIUtility.hotControl == 0 && e.type == EventType.MouseUp && s.autoBake)
            { ZoneBaker.Bake(s); _dirty = false; }

            DrawOverlay(s);
        }

        void PointHandle(ZoneShape s, int i, Event e)
        {
            var t = s.transform;
            Vector3 w = t.TransformPoint(s.points[i]);
            float size = HandleUtility.GetHandleSize(w) * 0.09f;
            int id = GUIUtility.GetControlID(FocusType.Passive);

            switch (e.GetTypeForControl(id))
            {
                case EventType.Layout:
                    HandleUtility.AddControl(id, HandleUtility.DistanceToCircle(w, size));
                    break;
                case EventType.Repaint:
                    bool hot = HandleUtility.nearestControl == id || GUIUtility.hotControl == id;
                    Handles.color = i == _selected ? Color.yellow : i == 0 ? new Color(0.4f, 1f, 0.4f) : Color.white;
                    if (hot) Handles.color = Color.Lerp(Handles.color, Color.red, e.control ? 0.8f : 0.3f);
                    Handles.SphereHandleCap(id, w, Quaternion.identity, size * 2f, EventType.Repaint);
                    Handles.Label(w + Vector3.up * size * 2.5f, i.ToString(), EditorStyles.whiteMiniLabel);
                    break;
                case EventType.MouseDown:
                    if (HandleUtility.nearestControl != id || e.button != 0 || e.alt) break;
                    if (e.control || e.command) { RemovePoint(i); e.Use(); GUIUtility.ExitGUI(); }
                    _selected = i;
                    GUIUtility.hotControl = id;
                    Undo.IncrementCurrentGroup();
                    _undoGroup = Undo.GetCurrentGroup();
                    e.Use();
                    Repaint();
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl != id) break;
                    if (Pick(s, e.mousePosition, w.y, out var nw))
                    {
                        Undo.RecordObject(s, "Move Zone Point");
                        s.points[i] = t.InverseTransformPoint(nw);
                        _dirty = true;
                        EditorUtility.SetDirty(s);
                    }
                    e.Use();
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl != id) break;
                    GUIUtility.hotControl = 0;
                    Undo.CollapseUndoOperations(_undoGroup);
                    e.Use();
                    if (s.autoBake) { ZoneBaker.Bake(s); _dirty = false; }
                    Repaint();
                    break;
            }
        }

        void RemovePoint(int i)
        {
            Undo.RecordObject(Shape, "Remove Zone Point");
            Shape.points.RemoveAt(i);
            _selected = Mathf.Min(i, Shape.points.Count - 1);
            MarkChanged();
        }

        /// Raycast onto scene colliders (ignoring our own), else onto a horizontal plane.
        static bool Pick(ZoneShape s, Vector2 gui, float? planeY, out Vector3 world)
        {
            Ray ray = HandleUtility.GUIPointToWorldRay(gui);
            world = default;
            bool hit = false;
            if (s.snapToSurface)
            {
                float best = float.MaxValue;
                foreach (var h in Physics.RaycastAll(ray, 5000f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (h.distance >= best || h.transform.IsChildOf(s.transform)) continue;
                    best = h.distance;
                    world = h.point;
                    hit = true;
                }
            }
            if (!hit)
            {
                var plane = new Plane(Vector3.up, new Vector3(0f, planeY ?? s.transform.position.y, 0f));
                if (!plane.Raycast(ray, out float d)) return false;
                world = ray.GetPoint(d);
            }
            if (s.gridSnap > 0f)
            {
                world.x = Mathf.Round(world.x / s.gridSnap) * s.gridSnap;
                world.z = Mathf.Round(world.z / s.gridSnap) * s.gridSnap;
            }
            return true;
        }

        static void DropToGround(ZoneShape s)
        {
            var t = s.transform;
            for (int i = 0; i < s.points.Count; i++)
            {
                Vector3 w = t.TransformPoint(s.points[i]);
                float best = float.MinValue;
                foreach (var h in Physics.RaycastAll(w + Vector3.up * 50f, Vector3.down, 500f, ~0, QueryTriggerInteraction.Ignore))
                    if (!h.transform.IsChildOf(t) && h.point.y > best) best = h.point.y; // highest surface
                if (best > float.MinValue) { w.y = best; s.points[i] = t.InverseTransformPoint(w); }
            }
        }

        // ---------------- Drawing ----------------

        static readonly Vector3[] Quad = new Vector3[4];

        static void DrawPreview(ZoneShape s, bool selected)
        {
            var pts = s.points;
            int n = pts.Count;
            if (n == 0) return;
            var t = s.transform;
            Color c = s.color;
            Vector3 up = t.up;
            float h = s.height * t.lossyScale.y, bo = s.bottomOffset * t.lossyScale.y;

            var w = new Vector3[n];
            for (int i = 0; i < n; i++) w[i] = t.TransformPoint(pts[i]);

            int segs = n < 2 ? 0 : (s.IsLoop && n > 2 ? n : n - 1);
            for (int i = 0; i < segs; i++)
            {
                Vector3 a = w[i], b = w[(i + 1) % n];
                Quad[0] = a - up * bo; Quad[1] = b - up * bo; Quad[2] = b + up * h; Quad[3] = a + up * h;
                Handles.DrawSolidRectangleWithOutline(Quad, new Color(c.r, c.g, c.b, selected ? 0.18f : 0.08f), new Color(c.r, c.g, c.b, 0.7f));
            }

            if (n >= 3 && (s.mode == ZoneMode.Zone || s.HasGround || s.HasCeiling))
            {
                var flat = new List<Vector2>(n);
                foreach (var p in pts) flat.Add(ZoneGeometry.XZ(p));
                var tris = ZoneGeometry.Triangulate(flat);
                Handles.color = new Color(c.r, c.g, c.b, s.mode == ZoneMode.Zone ? 0.12f : (selected ? 0.25f : 0.12f));
                if (s.mode == ZoneMode.Zone || s.HasCeiling) Cap(w, tris, up * h);
                if (s.HasGround) Cap(w, tris, Vector3.zero);
            }

            Handles.color = c;
            var line = new List<Vector3>(w);
            if (segs == n) line.Add(w[0]);
            Handles.DrawAAPolyLine(5f, line.ToArray());
        }

        static void Cap(Vector3[] w, List<int> tris, Vector3 off)
        {
            for (int i = 0; i < tris.Count; i += 3)
                Handles.DrawAAConvexPolygon(w[tris[i]] + off, w[tris[i + 1]] + off, w[tris[i + 2]] + off);
        }

        void DrawGhost(ZoneShape s)
        {
            var pts = s.points;
            var t = s.transform;
            Handles.color = new Color(1f, 1f, 1f, 0.8f);
            float sz = HandleUtility.GetHandleSize(_hover) * 0.06f;
            Handles.DrawWireDisc(_hover, Vector3.up, sz * 2f);
            if (pts.Count > 0)
            {
                Handles.DrawDottedLine(t.TransformPoint(pts[pts.Count - 1]), _hover, 4f);
                if (s.IsLoop && pts.Count > 1) Handles.DrawDottedLine(_hover, t.TransformPoint(pts[0]), 4f);
            }
        }

        static void DrawOverlay(ZoneShape s)
        {
            Handles.BeginGUI();
            var r = new Rect(10, 10, 270, 22);
            GUI.Box(r, GUIContent.none, EditorStyles.helpBox);
            GUI.Label(r, $"  ✎ ZoneDraw: {s.name}  —  {s.points.Count} pts  (Esc to finish)", EditorStyles.boldLabel);
            Handles.EndGUI();
        }

        [DrawGizmo(GizmoType.NonSelected)]
        static void DrawUnselected(ZoneShape s, GizmoType type) => DrawPreview(s, false);

        // ---------------- Menu ----------------

        [MenuItem("GameObject/LogicCuteGuy/ZoneDraw/Barrier Wall", false, 10)]
        static void CreateBarrier(MenuCommand cmd) => Create(cmd, ZoneMode.Barrier);

        [MenuItem("GameObject/LogicCuteGuy/ZoneDraw/Trigger Zone", false, 11)]
        static void CreateZone(MenuCommand cmd) => Create(cmd, ZoneMode.Zone);

        [MenuItem("GameObject/LogicCuteGuy/ZoneDraw/Room (walls + ground + ceiling)", false, 12)]
        static void CreateRoom(MenuCommand cmd)
        {
            Create(cmd, ZoneMode.Barrier);
            var s = Selection.activeGameObject.GetComponent<ZoneShape>();
            s.name = "Room";
            s.closed = s.groundCollider = s.ceilingCollider = true;
        }

        static void Create(MenuCommand cmd, ZoneMode mode)
        {
            var go = new GameObject(mode == ZoneMode.Barrier ? "Barrier" : "Zone");
            if (cmd.context is GameObject parent) GameObjectUtility.SetParentAndAlign(go, parent);
            else if (SceneView.lastActiveSceneView) go.transform.position = SceneView.lastActiveSceneView.pivot;

            var s = go.AddComponent<ZoneShape>();
            s.mode = mode;
            s.isTrigger = mode == ZoneMode.Zone;
            s.color = mode == ZoneMode.Barrier ? new Color(1f, 0.45f, 0.3f) : new Color(0.25f, 0.8f, 1f);

            Undo.RegisterCreatedObjectUndo(go, "Create " + go.name);
            StartEditingNext = true;
            Selection.activeGameObject = go;
        }
    }
}
