using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using YARG.Themes;
using Object = UnityEngine.Object;

namespace YARG.Editor
{
    public static class FiestaCymbalAuthoring
    {
        private const string OUTPUT = "Assets/Resources/FiestaCymbals";
        private const string SOURCE = "Assets/Prefabs/Gameplay/Visual/EliteDrums/HiHats";
        private const string MESHES = "Assets/Art/Meshes/Gameplay/Notes/Fiesta";

        [MenuItem("YARG/Elite Drums/Bake Fiesta cymbals")]
        public static void Bake()
        {
            if (!AssetDatabase.IsValidFolder(OUTPUT)) AssetDatabase.CreateFolder("Assets/Resources", "FiestaCymbals");
            if (!AssetDatabase.IsValidFolder(MESHES)) AssetDatabase.CreateFolder("Assets/Art/Meshes/Gameplay/Notes", "Fiesta");
            var palette = AssetDatabase.LoadAllAssetsAtPath("Assets/Resources/Fourteen Night Fiesta.asset").OfType<Material>().ToArray();
            var bell = palette.Single(m => m.name == "Fiesta bell");
            var closedBell = palette.Single(m => m.name == "Fiesta closed bell");
            var ink = palette.Single(m => m.name == "Fiesta ink");
            var geometries = new Dictionary<string, Mesh>();
            var reduced = new Dictionary<Mesh, Mesh>();
            var theme = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/Gameplay/Visual/Themes/RectangularTheme.prefab").GetComponent<ThemeComponent>();
            foreach (string form in new[] { "Cymbal", "ClosedHiHat", "OpenHiHat" })
            foreach (string pair in new[] { "", "Flam" })
            foreach (string dynamic in new[] { "", "Ghost", "Accent" })
            {
                bool shallow = form == "ClosedHiHat";
                string family = (shallow ? "Cymbal" : form) + pair + dynamic;
                var source = AssetDatabase.LoadAssetAtPath<GameObject>($"{SOURCE}/Volume{family}.prefab");
                var root = Object.Instantiate(source);
                try
                {
                    var type = (ThemeNoteType)Enum.Parse(typeof(ThemeNoteType), form + pair + dynamic);
                    root.name = "Fiesta " + type;
                    var note = root.GetComponent<ThemeNote>();
                    var fields = new SerializedObject(note);
                    fields.FindProperty("<NoteType>k__BackingField").intValue = (int)type;
                    var top = root.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "Top");
                    bool accented = dynamic == "Accent";
                    float crownRise = shallow ? .29f : accented ? 1.05f : 1.0f;
                    var section = new DomeProfile(top.sharedMesh, crownRise, accented ? .42f : .07f);
                    foreach (var part in top.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (part.name != "Top" && part.name != "Spine" && part.name != "Accent ring") continue;
                        string name = (shallow ? "Low" : "High") + pair + dynamic + " " + part.name;
                        if (!geometries.TryGetValue(name, out var mesh))
                        {
                            var matrix = top.transform.worldToLocalMatrix * part.transform.localToWorldMatrix;
                            mesh = section.Bake(part.sharedMesh, matrix);
                            mesh.name = name;
                            string path = $"{MESHES}/{name}.asset";
                            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                            if (existing)
                            {
                                EditorUtility.CopySerialized(mesh, existing);
                                EditorUtility.SetDirty(existing);
                                Object.DestroyImmediate(mesh);
                                mesh = existing;
                            }
                            else AssetDatabase.CreateAsset(mesh, path);
                            geometries.Add(name, mesh);
                        }
                        part.sharedMesh = mesh;
                    }

                    if (dynamic != "Ghost")
                    {
                        // The outer lip and neutral crown share the lane color through Star Power.
                        var skin = top.GetComponent<MeshRenderer>();
                        var materials = skin.sharedMaterials;
                        var colors = note.ColoredMaterials.ToList();
                        var metal = note.ColoredMetalMaterials.ToList();
                        void ColorSlot(int slot)
                        {
                            materials[slot] = shallow ? closedBell : bell;
                            metal.RemoveAll(s => s.Mesh == skin && s.MaterialIndex == slot);
                            colors.Add(new MeshEmissionMaterialIndex { Mesh = skin, MaterialIndex = slot, EmissionMultiplier = .7f });
                        }
                        ColorSlot(0);
                        if (dynamic == "") ColorSlot(2);
                        else if (shallow) materials[2] = ink;
                        skin.sharedMaterials = materials;
                        VolumeHiHatAuthoring.SetSlots(fields, "_coloredMaterials", colors);
                        VolumeHiHatAuthoring.SetSlots(fields, "_coloredMetalMaterials", metal);
                    }
                    if (shallow)
                    {
                        var skin = top.GetComponent<MeshRenderer>();
                        var materials = skin.sharedMaterials;
                        materials[1] = closedBell;
                        skin.sharedMaterials = materials;
                    }
                    fields.ApplyModifiedPropertiesWithoutUndo();
                    if (form == "OpenHiHat") FitGlassWell(note, pair == "Flam");

                    if (shallow) UseReducedCrown(top, reduced, pair == "Flam" ? "Low" + dynamic : null);
                    Save(root, type, VisualStyle.EliteDrums);
                    if (form != "Cymbal" || pair != "") continue;
                    var geometry = top.transform.parent;
                    Vector3 baseScale = geometry.localScale;
                    float width = Width(root);
                    foreach (var part in top.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (part != top && part.name != "Accent ring") continue;
                        string path = $"{MESHES}/High{dynamic} {part.name} Reduced.asset";
                        part.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(path)
                            ?? throw new InvalidOperationException($"Missing authored Fiesta cymbal mesh at {path}");
                    }
                    foreach (var style in new[] { VisualStyle.FourLaneDrums, VisualStyle.FiveLaneDrums })
                    {
                        var originals = theme.GetNoteModelsForVisualStyle(style, false);
                        var reference = type == ThemeNoteType.CymbalGhost ? ThemeNoteType.Cymbal : type;
                        var original = originals.GetValueOrDefault(reference) ?? originals.GetValueOrDefault(ThemeNoteType.Cymbal);
                        geometry.localScale = original ? baseScale * (Width(original) / width) : baseScale;
                        Save(root, type, style);
                    }
                }
                finally { Object.DestroyImmediate(root); }
            }
            AssetDatabase.SaveAssets();
        }

        private static void UseReducedCrown(MeshFilter top, Dictionary<Mesh, Mesh> baked, string singlePrefix = null)
        {
            foreach (var filter in top.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter != top && filter.name != "Accent ring") continue;
                var source = filter.sharedMesh;
                if (!baked.TryGetValue(source, out var reduced))
                {
                    Mesh mesh;
                    if (singlePrefix == null) mesh = ReduceCrown(source);
                    else
                    {
                        // Cut the simplified bells against the original spine planes.
                        // Simplifying an already joined pair can nick the straight seam.
                        var single = AssetDatabase.LoadAssetAtPath<Mesh>($"{MESHES}/{singlePrefix} {filter.name}.asset");
                        mesh = PillCymbalFlamMesh.JoinReducedBells(baked[single], source);
                    }
                    mesh.name = source.name + " Reduced";
                    string path = $"{MESHES}/{mesh.name}.asset";
                    reduced = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    if (reduced)
                    {
                        EditorUtility.CopySerialized(mesh, reduced);
                        EditorUtility.SetDirty(reduced);
                        Object.DestroyImmediate(mesh);
                    }
                    else
                    {
                        AssetDatabase.CreateAsset(mesh, path);
                        reduced = mesh;
                    }
                    baked.Add(source, reduced);
                }
                filter.sharedMesh = reduced;
            }
        }

        // Bake one fixed detail level so scrolling never switches the silhouette.
        private static Mesh ReduceCrown(Mesh source)
        {
            var working = Object.Instantiate(source);
            try
            {
                MeshLodUtility.GenerateMeshLods(working, 1);
                var slots = new int[working.subMeshCount][];
                using var data = Mesh.AcquireReadOnlyMeshData(working);
                var indices = data[0].GetIndexData<ushort>();
                for (int slot = 0; slot < slots.Length; slot++)
                {
                    var sub = working.GetSubMesh(slot);
                    var range = working.GetLod(slot, working.lodCount - 1);
                    // A shallow chrome tip or a thin contrast wall can disappear
                    // entirely at the next level. Keep its authored triangles.
                    if (range.indexCount < working.GetLod(slot, 0).indexCount / 4)
                        range = working.GetLod(slot, 0);
                    int start = sub.indexStart + (int)range.indexStart;
                    slots[slot] = Enumerable.Range(start, (int)range.indexCount)
                        .Select(i => indices[i] + sub.baseVertex).ToArray();
                }

                // Compact every attribute used by the cymbal shaders, including the
                // second UV channel on the playing surface.
                var used = slots.SelectMany(indices => indices).Distinct().ToArray();
                var remap = new int[working.vertexCount];
                for (int i = 0; i < used.Length; i++) remap[used[i]] = i;
                T[] Compact<T>(T[] values) => values.Length == 0 ? values : used.Select(i => values[i]).ToArray();
                var reduced = new Mesh
                {
                    vertices = Compact(working.vertices),
                    normals = Compact(working.normals),
                    tangents = Compact(working.tangents),
                    colors32 = Compact(working.colors32),
                    uv = Compact(working.uv),
                    uv2 = Compact(working.uv2),
                    subMeshCount = slots.Length
                };
                for (int slot = 0; slot < slots.Length; slot++)
                    reduced.SetTriangles(slots[slot].Select(i => remap[i]).ToArray(), slot);
                reduced.bounds = source.bounds;
                return reduced;
            }
            finally { Object.DestroyImmediate(working); }
        }

        private static void FitGlassWell(ThemeNote note, bool joined)
        {
            var renderers = note.GetComponentsInChildren<MeshRenderer>(true);
            var glass = renderers.Single(r => r.name == "Interior");
            var noise = renderers.Single(r => r.name == "Base Glow");
            var lamp = renderers.Single(r => r.name == "Light");
            var mesh = glass.GetComponent<MeshFilter>().sharedMesh;
            var bounds = mesh.bounds;

            const string directory = "Assets/Art/Materials/Gameplay/Notes/Fiesta";
            if (!AssetDatabase.IsValidFolder(directory))
                AssetDatabase.CreateFolder("Assets/Art/Materials/Gameplay/Notes", "Fiesta");
            string path = directory + (joined ? "/Joined well glass.mat" : "/Well glass.mat");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("YARG/Fourteen Night Fiesta/Well Glass"));
                AssetDatabase.CreateAsset(material, path);
            }
            float radius = bounds.extents.x;
            if (joined)
            {
                var single = AssetDatabase.LoadAssetAtPath<GameObject>($"{SOURCE}/VolumeOpenHiHat.prefab");
                radius = single.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "Interior").sharedMesh.bounds.extents.x;
            }
            material.SetVector("_Well", new Vector4(bounds.center.x, bounds.center.z, 1f / radius, 1f / bounds.extents.z));
            material.SetFloat("_HalfBridge", Mathf.Max(0f, bounds.extents.x / radius - 1f));
            EditorUtility.SetDirty(material);
            glass.sharedMaterial = material;

            // Keep the role-specific tint on the glass and the existing separate pulse mask.
            var colors = note.ColoredMaterials.Where(s => s.Mesh != lamp && s.Mesh != noise).ToList();
            var fields = new SerializedObject(note);
            VolumeHiHatAuthoring.SetSlots(fields, "_coloredMaterials", colors);
            fields.ApplyModifiedPropertiesWithoutUndo();
            Object.DestroyImmediate(noise.gameObject);
            Object.DestroyImmediate(lamp.gameObject);
        }

        private static float Width(GameObject root)
        {
            var toParent = root.transform.parent ? root.transform.parent.worldToLocalMatrix : Matrix4x4.identity;
            var values = root.GetComponentsInChildren<MeshFilter>(true).SelectMany(f => {
                var matrix = toParent * f.transform.localToWorldMatrix;
                return f.sharedMesh.vertices.Select(p => matrix.MultiplyPoint3x4(p).x);
            }).ToArray();
            return values.Max() - values.Min();
        }

        private static void Save(GameObject root, ThemeNoteType type, VisualStyle style)
        {
            FiestaPadAuthoring.SaveLaneGem(root, $"{OUTPUT}/{style} {type}.prefab");
        }

        private sealed class DomeProfile
        {
            private readonly Vector3 _origin;
            private readonly float _slopeX, _slopeZ, _crownHeight, _gain, _roundness, _footDepth;

            public DomeProfile(Mesh top, float gain, float roundness)
            {
                var positions = top.vertices;
                var uv = top.uv;
                var face = top.GetTriangles(1);
                float Radius(int index) => (uv[index] - Vector2.one * .5f).magnitude;
                float outer = face.Max(Radius);
                var ring = face.Where(i => Radius(i) > outer - .0001f).Select(i => positions[i]).ToArray();
                // The playing surface is pitched relative to its base. Preserve the entire seating plane.
                _origin = ring.OrderBy(v => v.x).First();
                var end = ring.OrderByDescending(v => v.x).First();
                var front = ring.OrderBy(v => v.z).First();
                var normal = Vector3.Cross(end - _origin, front - _origin);
                _slopeX = -normal.x / normal.y;
                _slopeZ = -normal.z / normal.y;
                _crownHeight = positions.Max(p => p.y - Rim(p));
                _footDepth = -positions.Min(p => p.y - Rim(p));
                _roundness = roundness;
                _gain = gain;
                if (!float.IsFinite(_crownHeight) || _crownHeight < .001f)
                    throw new InvalidOperationException("Invalid seating plane on " + top.name);
            }

            private float Rim(Vector3 point) => _origin.y + _slopeX * (point.x - _origin.x)
                + _slopeZ * (point.z - _origin.z);

            public Mesh Bake(Mesh source, Matrix4x4 toTop)
            {
                var mesh = Object.Instantiate(source);
                var positions = mesh.vertices;
                var normals = mesh.normals;
                var fromTop = toTop.inverse;
                var normalToTop = fromTop.transpose;
                var normalFromTop = toTop.transpose;
                for (int i = 0; i < positions.Length; i++)
                {
                    Vector3 p = toTop.MultiplyPoint3x4(positions[i]);
                    float rim = Rim(p);
                    float elevation = p.y - rim;
                    float derivative;
                    if (elevation < 0)
                    {
                        // Pull the lowest loop to the original contact plane. The outer
                        // wall meets this flat bottom on a narrow edge instead of a rolled toe.
                        float lower = -_footDepth;
                        derivative = elevation < lower * .5f ? .06f : 1.94f;
                        p.y = rim + (elevation < lower * .5f ? lower + .06f * (elevation - lower) : derivative * elevation);
                    }
                    else
                    {
                        float t = elevation / _crownHeight;
                        float falloff = Mathf.Max(0, 1 - t);
                        float rounded = Mathf.Lerp(t, 1 - Mathf.Pow(falloff, 1.6f), _roundness);
                        derivative = _gain * Mathf.Lerp(1f, 1.6f * Mathf.Pow(falloff, .6f), _roundness);
                        p.y = rim + _gain * _crownHeight * rounded;
                    }
                    positions[i] = fromTop.MultiplyPoint3x4(p);
                    if (normals.Length == 0) continue;
                    var normal = normalToTop.MultiplyVector(normals[i]);
                    float correction = normal.y * (1f / derivative - 1f);
                    normal = new Vector3(normal.x - _slopeX * correction, normal.y / derivative, normal.z - _slopeZ * correction);
                    normals[i] = normalFromTop.MultiplyVector(normal).normalized;
                }
                mesh.vertices = positions;
                if (normals.Length != 0) mesh.normals = normals;
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
