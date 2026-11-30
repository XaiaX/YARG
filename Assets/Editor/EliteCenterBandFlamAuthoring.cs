using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using YARG.Themes;
using Object = UnityEngine.Object;

namespace YARG.Editor
{
    public static class EliteCenterBandFlamAuthoring
    {
        private const string MODELS = "Assets/Resources/EliteCenterBand";
        private const string MESHES = "Assets/Art/Studies/EliteDrumDynamics/Flams/CenterBand";
        private const string MATERIALS = "Assets/Art/Materials/Gameplay/Notes/Rectangular/";
        private const string FLAMS = "Assets/Art/Studies/EliteDrumDynamics/Flams/";

        // All distances below are in the V flam's authored model coordinates.
        private static Mesh FittedSeatBlock(Vector3 size, float bevel)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            Vector3 half = size / 2;
            for (int face = 0; face < 6; face++)
            {
                int axis = face / 2, a = (axis + 1) % 3, b = (axis + 2) % 3;
                int sign = face % 2 == 0 ? 1 : -1;
                float Coordinate(int i, float extent) => i switch
                {
                    0 => -extent,
                    1 => -extent + bevel * .5f,
                    2 => -extent + bevel,
                    3 => extent - bevel,
                    4 => extent - bevel * .5f,
                    _ => extent
                };
                int first = vertices.Count;
                for (int j = 0; j < 6; j++)
                    for (int i = 0; i < 6; i++)
                    {
                        Vector3 point = Vector3.zero;
                        point[axis] = sign * half[axis];
                        point[a] = Coordinate(i, half[a]);
                        point[b] = Coordinate(j, half[b]);
                        Vector3 inside =
                            Vector3.Max(-half + Vector3.one * bevel, Vector3.Min(half - Vector3.one * bevel, point));
                        var normal = (point - inside).normalized;
                        vertices.Add(inside + bevel * normal);
                        normals.Add(normal);
                        uv.Add(new Vector2(.5f + .40f * point[a] / half[a], .5f + .40f * point[b] / half[b]));
                        if (i == 5 || j == 5)
                            continue;
                        int index = first + j * 6 + i;
                        triangles.AddRange(sign > 0 ? new[] { index, index + 1, index + 7, index, index + 7, index + 6 }
                                            : new[] { index, index + 7, index + 1, index, index + 6, index + 7 });
                    }
            }
            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.colors = Enumerable.Repeat(Color.white, vertices.Count).ToArray();
            mesh.RecalculateTangents();
            return mesh;
        }

        // Extrude the snare shell section across the whole top. Only the exterior ends turn inward.
        // The marker boundary is an ordinary longitudinal station with identical positions and normals.
        private static Mesh FittedShell(float width, float height, float depth, float marker)
        {
            var profile = new List<Vector2>();
            foreach (var p in new[] { new Vector2(-.5f, 0), new Vector2(-.5f, .52f), new Vector2(-.49f, .73f),
                                      new Vector2(-.43f, .90f), new Vector2(-.31f, .985f), new Vector2(-.18f, 1),
                                      new Vector2(.18f, 1), new Vector2(.31f, .985f), new Vector2(.43f, .90f),
                                      new Vector2(.49f, .73f), new Vector2(.5f, .52f), new Vector2(.5f, 0) })
                profile.Add(new Vector2(p.x * depth, (p.y - .5f) * height));
            float half = width * .5f, r = .009f;
            var stations = new SortedDictionary<float, float>();
            for (int side = -1; side <= 1; side += 2)
            {
                for (int k = 0; k <= 4; k++)
                {
                    float a = k * Mathf.PI / 8;
                    stations[side * (half - r + r * Mathf.Sin(a))] = r * (1 - Mathf.Cos(a));
                }
                foreach (float ratio in new[] { .25f, .55f, .80f })
                    stations[side * half * ratio] = 0;
                if (marker > 0)
                    stations[side * (half - marker)] = 0;
            }
            var verts = new List<Vector3>();
            var uv = new List<Vector2>();
            var faces = new[] { new List<int>(), new List<int>() };
            var xs = stations.Keys.ToArray();
            int count = profile.Count;
            for (int i = 0; i < xs.Length; i++)
            {
                float x = xs[i], inset = stations[x];
                for (int j = 0; j < count; j++)
                {
                    var p = profile[j];
                    float y = p.y * (1 - 2 * inset / height), z = p.x * (1 - 2 * inset / depth);
                    verts.Add(new Vector3(x, y, z));
                    float t = y / height + .5f;
                    uv.Add(new Vector2(.502f - .47f * x / width,
                                       Mathf.Lerp(.458f + .16f * t, .898f - .16f * t, z / depth + .5f)));
                    if (i + 1 == xs.Length)
                        continue;
                    int a = i * count + j, b = i * count + (j + 1) % count;
                    var f = faces[Mathf.Abs((x + xs[i + 1]) * .5f) > half - marker ? 1 : 0];
                    f.AddRange(new[] { a, b, a + count, b, b + count, a + count });
                }
            }
            var ends = faces[marker > 0 ? 1 : 0];
            int last = (xs.Length - 1) * count;
            for (int j = 1; j < count - 1; j++)
                ends.AddRange(new[] { 0, j + 1, j, last, last + j, last + j + 1 });
            var mesh = new Mesh();
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uv);
            mesh.subMeshCount = marker > 0 ? 2 : 1;
            mesh.SetTriangles(faces[0], 0);
            if (marker > 0)
                mesh.SetTriangles(faces[1], 1);
            // Keep the flat-flam's baked outer fade and bottom-corner relief for the beat shader.
            mesh.colors =
                verts
                    .Select(p =>
                            {
                                float lateral = Mathf.InverseLerp(.25f, 1f, Mathf.Abs(p.x) / half);
                                float upper = Mathf.InverseLerp(-height / 2, height / 2, p.y);
                                float gain = 1f - .6f * Mathf.SmoothStep(0f, 1f, lateral) * Mathf.Lerp(.45f, 1f, upper);
                                return new Color(gain, gain, gain, 1f);
                            })
                    .ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            return mesh;
        }

        private static Mesh BuildBand(Mesh sourceRail, bool accent)
        {
            var railVertices = sourceRail.vertices;
            var whiteIndices = sourceRail.GetTriangles(0).Distinct().OrderBy(i => i).ToArray();
            float whiteStart = whiteIndices.Min(i => railVertices[i].x);
            float whiteWidth = whiteIndices.Max(i => railVertices[i].x) - whiteStart;
            // Trace the actual white snare rail from front foot, over the crown, to rear foot.
            var contour = whiteIndices.Where(i => Mathf.Abs(railVertices[i].x - whiteStart) < .00001f)
                              .Select(i => railVertices[i])
                              .ToArray();
            if (contour.Length != 16)
                throw new InvalidDataException("Expected the snare rail end contour to have 16 points.");
            // Each station is (x, height, depth). Consecutive materials meet on the same vertices.
            const float edge = .029f, metalHeight = .134f, metalDepth = .104f;
            float railHeight = sourceRail.bounds.size.y, railDepth = sourceRail.bounds.size.z;
            var stations = new List<Vector3>();
            var materials = new List<int>();
            void Station(float x, float height, float depth, int precedingMaterial)
            {
                stations.Add(new Vector3(x, height, depth));
                if (stations.Count > 1)
                    materials.Add(precedingMaterial);
            }
            // Slot 2 borders both sides of each white rail and shares its boundary with the metal.
            if (accent)
            {
                Station(-edge - whiteWidth - .006f, railHeight - .004f, railDepth - .004f, 2);
                Station(-edge - whiteWidth, railHeight, railDepth, 2);
                Station(-edge - .002f, railHeight, railDepth, 1);
            }
            Station(-edge, metalHeight - .002f, metalDepth - .002f, 2);
            Station(-edge + .003f, metalHeight, metalDepth, 0);
            Station(edge - .003f, metalHeight, metalDepth, 0);
            Station(edge, metalHeight - .002f, metalDepth - .002f, 0);
            if (accent)
            {
                Station(edge + .002f, railHeight, railDepth, 2);
                Station(edge + whiteWidth, railHeight, railDepth, 1);
                Station(edge + whiteWidth + .006f, railHeight - .004f, railDepth - .004f, 2);
            }
            int count = contour.Length;
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var faces = new[] { new List<int>(), new List<int>(), new List<int>() };
            for (int row = 0; row < stations.Count; row++)
                for (int column = 0; column < count; column++)
                {
                    Vector3 point = contour[column], station = stations[row];
                    vertices.Add(
                        new Vector3(station.x, .016f + (point.y - sourceRail.bounds.min.y) * station.y / railHeight, point.z * station.z / railDepth));
                    uv.Add(new Vector2(.134f + station.x * .6f, .535f + .23f * column / (count - 1f)));
                    if (row == 0 || column == 0)
                        continue;
                    int a = (row - 1) * count + column - 1;
                    faces[materials[row - 1]].AddRange(new[] { a, a + 1, a + count, a + 1, a + count + 1, a + count });
                }
            int last = (stations.Count - 1) * count;
            for (int column = 1; column < count - 1; column++)
                faces[accent ? 2 : 0].AddRange(new[] { 0, column + 1, column, last, last + column, last + column + 1 });
            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.subMeshCount = accent ? 3 : 1;
            for (int m = 0; m < mesh.subMeshCount; m++)
                mesh.SetTriangles(faces[m], m);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            return mesh;
        }

        private static Mesh SaveMesh(string name, Mesh mesh)
        {
            mesh.name = name;
            string path = MESHES + "/" + name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!existing)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            EditorUtility.CopySerialized(mesh, existing);
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static Mesh Seat(float width, float height, float depth, float bevel, bool dim)
        {
            var mesh = FittedSeatBlock(new Vector3(width, height, depth), bevel);
            var center = dim ? new Vector2(.5f, .5f) : new Vector2(.134f, .65f);
            var span = dim ? new Vector2(.39f, .31f) : new Vector2(.12f, .15f);
            mesh.uv = mesh.uv.Select(p => center + Vector2.Scale(p - Vector2.one * .5f, span)).ToArray();
            return mesh;
        }

        private static MeshRenderer Attach(GameObject root, string name, Mesh mesh, float centerY, params Material[] materials)
        {
            var part = new GameObject(name);
            part.transform.SetParent(root.transform, false);
            // The theme's strike anchor is at the front of the V flam.
            part.transform.localPosition = new Vector3(0f, centerY, .054f);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            return renderer;
        }

        [MenuItem("YARG/Elite Drums/Bake center-band flat flams")]
        public static void Bake()
        {
            if (!AssetDatabase.IsValidFolder(MODELS))
                AssetDatabase.CreateFolder("Assets/Resources", "EliteCenterBand");
            if (!AssetDatabase.IsValidFolder(MESHES))
                AssetDatabase.CreateFolder(FLAMS.TrimEnd('/'), "CenterBand");

            var rail = AssetDatabase.LoadAssetAtPath<Mesh>(FLAMS + "Edge aligned Left rail.asset");
            if (!rail) throw new FileNotFoundException("The reference accent rail is missing.");
            var clamp = SaveMesh("Center clamp", BuildBand(rail, false));
            var accentClamp = SaveMesh("Center clamp accent", BuildBand(rail, true));
            var gem = AssetDatabase.LoadAssetAtPath<Material>(FLAMS + "Flam gem.mat");
            var metal = AssetDatabase.LoadAssetAtPath<Material>(MATERIALS + "NoteMetal.mat");
            var dark = AssetDatabase.LoadAssetAtPath<Material>(MATERIALS + "EliteHiHatDark.mat");
            var dim = AssetDatabase.LoadAssetAtPath<Material>(MATERIALS + "EliteVolumeCymbalGhostBase.mat");
            var glow = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Art/Studies/EliteDrumDynamics/Trimmed/Accent rail glow.mat");
            if (!gem || !metal || !dark || !dim || !glow)
                throw new FileNotFoundException("A center-band flam source material is missing.");

            foreach (bool wide in new[] { true, false })
            {
                string width = wide ? "Wide" : "Regular";
                float scale = wide ? 1f : 2f / 3f;
                var foot = SaveMesh(width + " base", Seat(.5774f * scale, .017f, .1067f, .003f, false));
                var seat = SaveMesh(width + " ghost seat", Seat(.565f * scale, .0025f, .102f, .001f, true));
                var regularBody = SaveMesh(width + " gem", FittedShell(.542f * scale, .117f, .0974f, 0f));
                var ghostBody = SaveMesh(width + " ghost gem", FittedShell(.416f * scale, .102f, .0974f, .048f * scale));
                foreach (string dynamic in new[] { "Neutral", "Ghost", "Accent" })
                {
                    bool ghost = dynamic == "Ghost", accent = dynamic == "Accent";
                    var root = new GameObject(width + dynamic);
                    try
                    {
                        var note = root.AddComponent<ThemeNote>();
                        var baseRenderer = Attach(root, "Foot", foot, .0085f, metal);
                        var band = Attach(root, "Center clamp", accent ? accentClamp : clamp, 0f,
                            accent ? new[] { metal, glow, dark } : new[] { metal });
                        var shell = Attach(root, "Continuous gem", ghost ? ghostBody : regularBody,
                            .017f + (ghost ? .051f : .0585f), ghost ? new[] { gem, dark } : new[] { gem });
                        var metalSlots = new List<MeshEmissionMaterialIndex> {
                            new() { Mesh = baseRenderer }, new() { Mesh = band }
                        };
                        if (ghost)
                        {
                            var deck = Attach(root, "Darkened seat", seat, .01625f, dim);
                            metalSlots.Add(new MeshEmissionMaterialIndex { Mesh = deck });
                        }
                        var fields = new SerializedObject(note);
                        fields.FindProperty("<NoteType>k__BackingField").intValue = (int) (ghost ?
                            ThemeNoteType.EliteFlatFlamGhost : accent ? ThemeNoteType.EliteFlatFlamAccent : ThemeNoteType.EliteFlatFlam);
                        VolumeHiHatAuthoring.SetSlots(fields, "_coloredMaterials", new List<MeshEmissionMaterialIndex> {
                            new() { Mesh = shell, EmissionMultiplier = ghost ? 8f : 2.5f }
                        });
                        VolumeHiHatAuthoring.SetSlots(fields, "_coloredMetalMaterials", metalSlots);
                        fields.ApplyModifiedPropertiesWithoutUndo();
                        if (!PrefabUtility.SaveAsPrefabAsset(root, MODELS + "/" + root.name + ".prefab"))
                            throw new IOException($"Could not save the {root.name} flam prefab.");
                    }
                    finally { Object.DestroyImmediate(root); }
                }
            }
            AssetDatabase.SaveAssets();
        }
    }
}
