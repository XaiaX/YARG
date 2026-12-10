using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using YARG.Themes;

namespace YARG.Editor
{
    public static class FiestaPadAuthoring
    {
        private const string DIRECTORY = "Assets/Resources/FiestaPads";

        internal static void SaveLaneGem(GameObject model, string path)
        {
            // Inset the complete silhouette so a fused flam keeps its seam and both halves together.
            var authored = model.transform.localScale;
            try
            {
                model.transform.localScale = new Vector3(authored.x * .9f, authored.y, authored.z);
                if (!PrefabUtility.SaveAsPrefabAsset(model, path))
                    throw new System.InvalidOperationException("Could not save Fiesta lane gem at " + path);
            }
            finally { model.transform.localScale = authored; }
        }

        // Split positions are fractions of width. Every marking uses the same envelope as the colored pad.
        public static Mesh BuildPrism(Vector3 size, float[] splits, int[] materials, bool raisedAccents = false)
        {
            Vector3 half = size * .5f;
            Vector3 upper = new Vector3(Mathf.Min(.035f, size.x * .095f), size.y * .30f, size.z * .23f);
            // Round the footprint in X/Z down to its seat. Only the upper shoulders turn over in Y.
            Vector3 lower = new Vector3(upper.x, 0, upper.z);
            Vector3 lowCenter = -half + lower;
            Vector3 highCenter = half - upper;
            var grid = new float[3][];
            for (int axis = 0; axis < 3; axis++)
            {
                var stops = new SortedSet<float>
                {
                    -half[axis], lowCenter[axis] - lower[axis] * .52f, lowCenter[axis],
                    highCenter[axis], highCenter[axis] + upper[axis] * .52f, half[axis]
                };
                if (axis == 0)
                    foreach (float split in splits) stops.Add((split - .5f) * size.x);
                if (axis == 1 && raisedAccents)
                    stops.Add(-half.y + size.y * ACCENT_HEM_HEIGHT);
                grid[axis] = stops.ToArray();
            }

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv = new List<Vector2>();
            var uv2 = new List<Vector2>();
            var triangles = Enumerable.Range(0, materials.Max() + 1).Select(_ => new List<int>()).ToArray();
            for (int face = 0; face < 6; face++)
            {
                int axis = face / 2;
                int a = (axis + 1) % 3;
                int b = (axis + 2) % 3;
                int sign = face % 2 == 0 ? 1 : -1;
                for (int j = 0; j < grid[b].Length; j++)
                for (int i = 0; i < grid[a].Length; i++)
                {
                    var corner = Vector3.zero;
                    corner[axis] = sign * half[axis];
                    corner[a] = grid[a][i];
                    corner[b] = grid[b][j];
                    var center = Vector3.Max(lowCenter, Vector3.Min(highCenter, corner));
                    var offset = corner - center;
                    var direction = new Vector3(offset.x / upper.x, offset.y / upper.y, offset.z / upper.z).normalized;
                    var point = center + Vector3.Scale(direction, upper);
                    float x = point.x / size.x + .5f;
                    float y = point.y / size.y + .5f;
                    var position = point + Vector3.up * half.y;
                    if (raisedAccents)
                    {
                        // Ink slopes down from the thicker cap to the candy surface. The shared stations
                        // keep the front, crown and back continuous, including the two rounded ends.
                        float lift = AccentProjection(x, splits, materials);
                        position.x += (x - .5f) * .008f * lift;
                        position.y *= 1f + .06f * lift;
                        position.z *= 1f + .08f * lift;
                    }
                    vertices.Add(position);
                    normals.Add(axis == 1 && sign < 0 ? Vector3.down :
                        new Vector3(direction.x / upper.x, direction.y / upper.y, direction.z / upper.z).normalized);
                    uv.Add(new Vector2(x, point.z / size.z + .5f));
                    uv2.Add(new Vector2(y, 0f));
                    if (i == 0 || j == 0) continue;

                    int end = vertices.Count - 1;
                    int start = end - grid[a].Length - 1;
                    float rowCenterX = (uv[start].x + uv[end].x) * .5f;
                    int slice = 0;
                    while (slice < splits.Length && rowCenterX >= splits[slice]) slice++;
                    float faceHeight = (uv2[start].x + uv2[end].x) * .5f;
                    // A thin white hem connects the end markers around every exposed vertical face.
                    int material = raisedAccents && axis != 1 && faceHeight < ACCENT_HEM_HEIGHT ? 1 : materials[slice];
                    var quads = triangles[material];
                    if (sign > 0)
                        quads.AddRange(new[] { start, start + 1, end, start, end, end - 1 });
                    else
                        quads.AddRange(new[] { start, end, start + 1, start, end - 1, end });
                }
            }

            var mesh = new Mesh { subMeshCount = triangles.Length };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            mesh.SetUVs(1, uv2);
            for (int i = 0; i < triangles.Length; i++)
                mesh.SetTriangles(triangles[i], i);
            mesh.RecalculateBounds();
            return mesh;
        }

        private const float ACCENT_HEM_HEIGHT = .078f;

        private static float AccentProjection(float x, float[] splits, int[] materials)
        {
            int slice = 0;
            while (slice < splits.Length && x >= splits[slice]) slice++;
            if (materials[slice] == 1) return 1f;
            if (materials[slice] != 2) return 0f;
            float fromLeft = Mathf.InverseLerp(splits[slice - 1], splits[slice], x);
            return materials[slice - 1] == 1 ? 1f - fromLeft : fromLeft;
        }

        // Shared by single pads and fused flams. A neutral kick is .021 units tall.
        private const float BASE_HEIGHT = .017f;
        internal static MeshRenderer AddBase(GameObject root, Material material)
        {
            string path = DIRECTORY + "/Pad base.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh)
            {
                mesh = BuildBaseMesh();
                AssetDatabase.CreateAsset(mesh, path);
            }

            var bounds = new Bounds();
            bool first = true;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                var toRoot = root.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                foreach (var vertex in filter.sharedMesh.vertices)
                {
                    var point = toRoot.MultiplyPoint3x4(vertex);
                    if (first) { bounds = new Bounds(point, Vector3.zero); first = false; }
                    else bounds.Encapsulate(point);
                }
            }
            foreach (Transform child in root.transform)
                child.localPosition += Vector3.up * BASE_HEIGHT;
            var foot = new GameObject("Pad base");
            foot.transform.SetParent(root.transform, false);
            foot.transform.localPosition = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            foot.transform.localScale = new Vector3(bounds.size.x + .006f, BASE_HEIGHT, bounds.size.z + .002f);
            foot.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = foot.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        private static Mesh BuildBaseMesh()
        {
            // Three segments per rounded corner. The top has a separate edge for its flat normal.
            const int count = 16;
            var points = new Vector3[3 * count + 1];
            var normals = new Vector3[points.Length];
            var triangles = new List<int>(9 * count);
            for (int i = 0; i < count; i++)
            {
                int corner = i / 4;
                float angle = (corner + i % 4 / 3f) * Mathf.PI * .5f;
                var normal = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var point = new Vector3((corner == 0 || corner == 3 ? .425f : -.425f) + .075f * normal.x, 0,
                    (corner < 2 ? .29f : -.29f) + .21f * normal.z);
                points[i] = point;
                points[i + count] = points[i + 2 * count] = point + Vector3.up;
                normals[i] = normals[i + count] = normal;
                normals[i + 2 * count] = Vector3.up;
                int next = (i + 1) % count;
                triangles.AddRange(new[] { i, i + count, next, next, i + count, next + count,
                    3 * count, next + 2 * count, i + 2 * count });
            }
            points[3 * count] = normals[3 * count] = Vector3.up;
            var mesh = new Mesh { name = "Fiesta pad base", vertices = points, normals = normals };
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }

        internal static Material BaseFinish(bool ghost)
        {
            var finishes = AssetDatabase.LoadAllAssetsAtPath("Assets/Resources/Fourteen Night Fiesta.asset").OfType<Material>();
            var material = finishes.Single(m => m.name == (ghost ? "Fiesta shadow basin" : "Fiesta cymbal basin"));
            material.SetFloat("_MetalTintReference", 83f / 255f);
            EditorUtility.SetDirty(material);
            return material;
        }

        [MenuItem("YARG/Elite Drums/Bake Fiesta pads")]
        public static void Bake()
        {
            if (!AssetDatabase.IsValidFolder(DIRECTORY))
                AssetDatabase.CreateFolder("Assets/Resources", "FiestaPads");

            var colors = AssetDatabase.LoadAllAssetsAtPath("Assets/Resources/Fourteen Night Fiesta.asset").OfType<Material>();
            var candy = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/FiestaCandy.mat");
            if (!candy) throw new System.IO.FileNotFoundException("FiestaCandy.mat is required to bake Fiesta pads.");
            var ink = colors.Single(m => m.name == "Fiesta ink");
            var accent = colors.Single(m => m.name == "Fiesta accent rail");
            var theme = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/Gameplay/Visual/Themes/RectangularTheme.prefab").GetComponent<ThemeComponent>();
            var sources = theme.GetNoteModelsForVisualStyle(VisualStyle.EliteDrums, false);
            foreach (var type in new[] { ThemeNoteType.Normal, ThemeNoteType.Ghost, ThemeNoteType.Accent })
            {
                var bounds = BoundsInNoteSpace(sources[type]);
                bool ghost = type == ThemeNoteType.Ghost;
                bool marked = type == ThemeNoteType.Accent;
                var split = ghost ? new[] { .35f, .65f } : marked ? new[] { .15f, .174f, .826f, .85f } : System.Array.Empty<float>();
                var slots = ghost ? new[] { 0, 1, 0 } : marked ? new[] { 1, 2, 0, 2, 1 } : new[] { 0 };
                var mesh = BuildPrism(bounds.size, split, slots, marked);
                string path = $"{DIRECTORY}/{type}.asset";
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                mesh.name = "Fiesta " + type;
                if (existing)
                {
                    EditorUtility.CopySerialized(mesh, existing);
                    Object.DestroyImmediate(mesh);
                    EditorUtility.SetDirty(existing);
                    mesh = existing;
                }
                else AssetDatabase.CreateAsset(mesh, path);

                foreach (var style in new[] { VisualStyle.EliteDrums, VisualStyle.FourLaneDrums, VisualStyle.FiveLaneDrums })
                {
                    Bounds target = style == VisualStyle.EliteDrums ? bounds :
                        BoundsInNoteSpace(theme.GetNoteModelsForVisualStyle(style, false)[type]);
                    SavePrefab(style, type, mesh, bounds, target,
                        ghost ? new[] { candy, ink } : marked ? new[] { candy, accent, ink } : new[] { candy });
                }
            }
            AssetDatabase.SaveAssets();
        }

        private static void SavePrefab(VisualStyle style, ThemeNoteType type, Mesh mesh, Bounds bounds, Bounds target,
            Material[] materials)
        {
            var root = new GameObject("Fiesta " + type);
            try
            {
                var note = root.AddComponent<ThemeNote>();
                var body = new GameObject("Prism");
                body.transform.SetParent(root.transform, false);
                body.transform.localPosition = new Vector3(target.center.x, target.min.y, target.center.z);
                body.transform.localScale = new Vector3(target.size.x / bounds.size.x,
                    target.size.y / bounds.size.y, target.size.z / bounds.size.z);
                body.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = body.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = materials;
                var so = new SerializedObject(note);
                so.FindProperty("<NoteType>k__BackingField").intValue = (int)type;
                VolumeHiHatAuthoring.SetSlots(so, "_coloredMaterials", new List<MeshEmissionMaterialIndex>
                    { new() { Mesh = renderer, MaterialIndex = 0, EmissionMultiplier = 1 } });
                var foot = AddBase(root, BaseFinish(type == ThemeNoteType.Ghost));
                VolumeHiHatAuthoring.SetSlots(so, "_coloredMetalMaterials", new List<MeshEmissionMaterialIndex>
                    { new() { Mesh = foot } });
                so.ApplyModifiedPropertiesWithoutUndo();
                SaveLaneGem(root, $"{DIRECTORY}/{style} {type}.prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }

        internal static Bounds BoundsInNoteSpace(GameObject model)
        {
            // The note pool copies root rotation and scale, and puts its local origin on the lane.
            var points = model.GetComponentsInChildren<MeshFilter>(true).SelectMany(filter =>
            {
                var relative = model.transform.parent.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                return filter.sharedMesh.vertices.Select(vertex => relative.MultiplyPoint3x4(vertex) - model.transform.localPosition);
            }).ToArray();
            var bounds = new Bounds(points[0], Vector3.zero);
            foreach (var point in points) bounds.Encapsulate(point);
            return bounds;
        }
    }
}
