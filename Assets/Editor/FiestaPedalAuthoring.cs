using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using YARG.Gameplay.Visuals;
using YARG.Themes;
using Object = UnityEngine.Object;

namespace YARG.Editor
{
    public static class FiestaPedalAuthoring
    {
        private const string OUTPUT = "Assets/Resources/FiestaPedals";
        // The neutral kick sits .003 above the highway and is .021 tall.
        private const float DECK_HEIGHT = .024f;
        private const float INSET_HEIGHT = DECK_HEIGHT - .005f;
        private const float FRONT_EXTENSION = .010f;

        [MenuItem("YARG/Elite Drums/Bake Fiesta pedals")]
        public static void Bake()
        {
            if (!AssetDatabase.IsValidFolder(OUTPUT))
                AssetDatabase.CreateFolder("Assets/Resources", "FiestaPedals");
            var theme = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/Gameplay/Visual/Themes/RectangularTheme.prefab").GetComponent<ThemeComponent>();
            var models = theme.GetNoteModelsForVisualStyle(VisualStyle.EliteDrums, false);
            var stomp = models[ThemeNoteType.HatStomp];
            var splash = models[ThemeNoteType.HatSplash];
            var stompFeet = Feet(stomp);
            var splashFeet = Feet(splash);
            var metal = stomp.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Base").sharedMaterials;
            var trim = splash.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Base").sharedMaterials;
            foreach (bool isSplash in new[] { false, true })
            {
                var root = Object.Instantiate(isSplash ? splash : stomp);
                try
                {
                    var note = root.GetComponent<ThemeNote>();
                    root.name = note.NoteType.ToString();
                    root.transform.localPosition = Vector3.zero;
                    var foot = root.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "Base");
                    var renderer = foot.GetComponent<MeshRenderer>();
                    renderer.sharedMaterials = isSplash ? new[] { metal[0], metal[1], trim[2] } : new[] { metal[0], trim[1] };
                    var slots = note.ColoredMetalMaterials.Where(s => s.Mesh != renderer || s.MaterialIndex == 0).ToList();
                    if (isSplash)
                        slots.Add(new MeshEmissionMaterialIndex { Mesh = renderer, MaterialIndex = 1,
                            EmissionMultiplier = 1f, ColorMultiplier = .8f });
                    var settings = new SerializedObject(note);
                    VolumeHiHatAuthoring.SetSlots(settings, "_coloredMetalMaterials", slots);
                    settings.ApplyModifiedPropertiesWithoutUndo();

                    var geometry = new SerializedObject(root.GetComponentInChildren<ModularPedalVisual>());
                    // The original rear deck was at Y=0. Lift the beam and its two end
                    // posts with that deck, keeping the full authored beam height visible.
                    var sections = geometry.FindProperty("_sections");
                    for (int i = 0; i < sections.arraySize; i++)
                    {
                        var section = (MeshFilter) sections.GetArrayElementAtIndex(i).objectReferenceValue;
                        section.transform.localPosition += Vector3.up * DECK_HEIGHT;
                    }
                    foreach (var endName in new[] { "_leftEnd", "_rightEnd" })
                    {
                        var end = (Transform) geometry.FindProperty(endName).objectReferenceValue;
                        end.localPosition += Vector3.up * DECK_HEIGHT;
                    }
                    var spans = geometry.FindProperty("_feetBySpan");
                    for (int i = 0; i < spans.arraySize; i++)
                    {
                        var mesh = ShapeFoot(stompFeet[i], splashFeet[i], isSplash, subdivideWidth: i == 2);
                        mesh.name = $"{root.name}Foot{i + 1}";
                        string path = $"{OUTPUT}/{mesh.name}.asset";
                        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                        if (existing)
                        {
                            EditorUtility.CopySerialized(mesh, existing);
                            EditorUtility.SetDirty(existing);
                            Object.DestroyImmediate(mesh);
                            mesh = existing;
                        }
                        else AssetDatabase.CreateAsset(mesh, path);
                        spans.GetArrayElementAtIndex(i).objectReferenceValue = mesh;
                        if (i == 0) foot.sharedMesh = mesh;
                    }
                    geometry.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.SaveAsPrefabAsset(root, $"{OUTPUT}/{root.name}.prefab");
                }
                finally { Object.DestroyImmediate(root); }
            }
            AssetDatabase.SaveAssets();
        }

        private static Mesh[] Feet(GameObject source)
        {
            var fields = new SerializedObject(source.GetComponentInChildren<ModularPedalVisual>());
            var spans = fields.FindProperty("_feetBySpan");
            return Enumerable.Range(0, spans.arraySize)
                .Select(i => (Mesh) spans.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
        }

        private static Mesh ShapeFoot(Mesh stomp, Mesh splash, bool isSplash, bool subdivideWidth)
        {
            var vertices = splash.vertices;
            if (!vertices.SequenceEqual(stomp.vertices))
                throw new InvalidOperationException("Stomp and splash must use the same authored foot geometry.");
            // The shared inset floor belongs to the shaded stomp inset and the dark splash deck.
            // Their intersection excludes the bevel, which has its own white finish on the splash.
            var stompInset = new HashSet<int>(stomp.GetTriangles(1));
            var floor = new HashSet<Vector3>(splash.GetTriangles(1).Where(stompInset.Contains).Select(i => vertices[i]));
            if (floor.Count == 0) throw new InvalidOperationException("Missing pedal foot inset.");
            var faces = Enumerable.Range(0, isSplash ? 3 : 2).Select(_ => new List<int>()).ToArray();
            for (int slot = 0; slot < splash.subMeshCount; slot++)
            {
                var indices = splash.GetTriangles(slot);
                for (int i = 0; i < indices.Length; i += 3)
                {
                    int material = slot == 1 && stompInset.Contains(indices[i]) ? 1 : isSplash && slot == 2 ? 2 : 0;
                    faces[material].Add(indices[i]);
                    faces[material].Add(indices[i + 1]);
                    faces[material].Add(indices[i + 2]);
                }
            }
            var bounds = splash.bounds;
            var sourceUV = splash.uv;
            var outline = new List<Vector3>();
            var uvs = new List<Vector2>();
            var corrected = faces.Select(_ => new List<int>()).ToArray();
            // The geometry parent faces backward: +Z projects toward the player.
            // Clip at the kick front and at the end of the ramp so long triangles
            // crossing the boundary retain a level deck over the entire kick.
            const float rampLength = .028f;
            for (int slot = 0; slot < faces.Length; slot++)
            for (int i = 0; i < faces[slot].Count; i += 3)
            {
                var polygon = new List<FootPoint>(3);
                for (int j = 0; j < 3; j++)
                {
                    int index = faces[slot][i + j];
                    var v = vertices[index];
                    float deck = Mathf.Approximately(v.y, bounds.min.y) ? v.y :
                        floor.Contains(v) ? INSET_HEIGHT : DECK_HEIGHT;
                    v.z += FRONT_EXTENSION * Mathf.InverseLerp(bounds.min.z, bounds.max.z, v.z);
                    polygon.Add(new FootPoint(v, sourceUV[index], deck));
                }
                EmitStrips(Clip(polygon, 0f, false), slot);
                var front = Clip(polygon, 0f, true);
                EmitStrips(Clip(front, rampLength, false), slot);
                EmitStrips(Clip(front, rampLength, true), slot);
            }
            var mesh = new Mesh { subMeshCount = faces.Length };
            mesh.SetVertices(outline);
            mesh.SetUVs(0, uvs);
            for (int slot = 0; slot < faces.Length; slot++) mesh.SetTriangles(corrected[slot], slot);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;

            void EmitStrips(List<FootPoint> polygon, int slot)
            {
                if (subdivideWidth && polygon.Count >= 3)
                {
                    // Only the straight middle fret has long faces. The curved outer feet
                    // already have closely spaced vertices from the one- and two-fret profiles.
                    float middleWidth = bounds.size.x / 3f;
                    int strips = Mathf.CeilToInt(middleWidth / ModularPedalVisual.CURVE_SEGMENT_WIDTH);
                    float min = polygon.Min(p => p.Position.x), max = polygon.Max(p => p.Position.x);
                    for (int i = 1; i < strips; i++)
                    {
                        float plane = middleWidth * ((float)i / strips - .5f);
                        if (plane <= min || plane >= max) continue;
                        Emit(Clip(polygon, plane, false, acrossWidth: true), slot);
                        polygon = Clip(polygon, plane, true, acrossWidth: true);
                    }
                }
                Emit(polygon, slot);
            }

            void Emit(List<FootPoint> polygon, int slot)
            {
                if (polygon.Count < 3) return;
                int start = outline.Count;
                foreach (var point in polygon)
                {
                    var v = point.Position;
                    v.y = Mathf.Lerp(point.Deck, v.y, Mathf.Clamp01(v.z / rampLength));
                    outline.Add(v);
                    uvs.Add(point.UV);
                }
                for (int j = 1; j + 1 < polygon.Count; j++)
                    corrected[slot].AddRange(new[] { start, start + j, start + j + 1 });
            }
        }

        private readonly struct FootPoint
        {
            public readonly Vector3 Position;
            public readonly Vector2 UV;
            public readonly float Deck;
            public FootPoint(Vector3 position, Vector2 uv, float deck) =>
                (Position, UV, Deck) = (position, uv, deck);
        }

        private static List<FootPoint> Clip(List<FootPoint> polygon, float plane, bool positive, bool acrossWidth = false)
        {
            var result = new List<FootPoint>();
            if (polygon.Count == 0) return result;
            var prev = polygon[polygon.Count - 1];
            foreach (var current in polygon)
            {
                int axis = acrossWidth ? 0 : 2;
                float a = prev.Position[axis] - plane, b = current.Position[axis] - plane;
                if (a * b < 0f)
                {
                    float t = a / (a - b);
                    var position = Vector3.Lerp(prev.Position, current.Position, t);
                    position[axis] = plane;
                    result.Add(new FootPoint(position, Vector2.Lerp(prev.UV, current.UV, t),
                        Mathf.Lerp(prev.Deck, current.Deck, t)));
                }
                if (positive ? b >= 0f : b <= 0f) result.Add(current);
                prev = current;
            }
            return result;
        }
    }
}
