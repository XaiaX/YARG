using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using YARG.Settings;
using UnityEditor;
using UnityEngine;
using YARG.Themes;

namespace YARG.Editor
{
    public static class EliteCylinderAuthoring
    {
        private const string MODELS = "Assets/Resources/EliteCylinders";
        private const string ART = "Assets/Art/Meshes/Gameplay/Notes/EliteCylinders";
        private const string FINISHES = "Assets/Art/Materials/Gameplay/Notes/Rectangular/";

        [Serializable] private class Surface { public string role; public int[] indices; }
        [Serializable] private class Geometry
        {
            public float[] vertices, normals, uv;
            public Surface[] slots;
        }

        public static void Bake()
        {
            string source = Environment.GetEnvironmentVariable("YARG_ELITE_CYLINDER_SOURCE");
            if (!Directory.Exists(source)) throw new DirectoryNotFoundException("Set YARG_ELITE_CYLINDER_SOURCE to the Blender export.");
            Directory.CreateDirectory(MODELS);
            Directory.CreateDirectory(ART);
            AssetDatabase.Refresh();
            foreach (string form in new[] { "Single", "Flat", "Nonflat" })
            foreach (string dynamic in new[] { "Neutral", "Ghost", "Accent" })
            {
                string name = form + dynamic;
                var sourceMesh = JsonUtility.FromJson<Geometry>(File.ReadAllText(Path.Combine(source, name + ".json")));
                var mesh = new Mesh { name = name };
                int count = sourceMesh.vertices.Length / 3;
                var vertices = new Vector3[count];
                var normals = new Vector3[count];
                var uv = new Vector2[count];
                for (int i = 0; i < count; i++)
                {
                    vertices[i] = Vector(sourceMesh.vertices, i);
                    normals[i] = Vector(sourceMesh.normals, i);
                    uv[i] = new Vector2(sourceMesh.uv[2*i], sourceMesh.uv[2*i+1]);
                }
                mesh.vertices = vertices;
                mesh.normals = normals;
                mesh.uv = uv;
                mesh.subMeshCount = sourceMesh.slots.Length;
                for (int i = 0; i < sourceMesh.slots.Length; i++) mesh.SetTriangles(sourceMesh.slots[i].indices, i);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                mesh = Save(mesh, ART + "/" + name + ".asset");
                string type = (form == "Flat" ? "EliteFlatFlam" : form == "Nonflat" ? "EliteVFlam" : "") +
                    (dynamic == "Neutral" ? (form == "Single" ? "Normal" : "") : dynamic);
                SaveModel(name, mesh, sourceMesh.slots, Enum.Parse<ThemeNoteType>(type), false);
                if (form == "Flat") SaveModel("Compact" + name, mesh, sourceMesh.slots, Enum.Parse<ThemeNoteType>(type), true);
            }
            var palette = ScriptableObject.CreateInstance<EliteShellPalette>();
            palette.Cylinder = Finish("Shell", false);
            palette.CymbalRim = Finish("Metal", false);
            var bell = AssetDatabase.LoadAllAssetsAtPath("Assets/Resources/Fourteen Night Fiesta.asset")
                .OfType<Material>().Single(material => material.name == "Fiesta bell");
            Material Load(string path) => AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Gameplay/Notes/" + path + ".mat");
            palette.Choices = new EliteShellPalette.Entry[]
            {
                new() { Finish = EliteShellFinish.Candy, Material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/FiestaCandy.mat") },
                new() { Finish = EliteShellFinish.FiestaBell, Material = bell },
                new() { Finish = EliteShellFinish.Rectangular, Material = Load("Rectangular/NoteMiddle") },
                new() { Finish = EliteShellFinish.SixFret, Material = Load("Rectangular/SixFretNoteMiddle") },
                new() { Finish = EliteShellFinish.Circular, Material = Load("Circular/NoteInside") },
                new() { Finish = EliteShellFinish.CircularTap, Material = Load("Circular/TapNoteInside") },
                new() { Finish = EliteShellFinish.Cymbal, Material = Load("Rectangular/EliteCymbalMiddleStrongContrastDarker") },
                new() { Finish = EliteShellFinish.KickBeam, Material = Load("Rectangular/EliteKickFlamGhost") },
                new() { Finish = EliteShellFinish.PedalBeam, Material = Load("Rectangular/ElitePedalGlow") },
                new() { Finish = EliteShellFinish.WellGlass, Material = Load("Fiesta/Well glass") },
                new() { Finish = EliteShellFinish.OpenGlow, Material = Load("Rectangular/VolumeOpenHiHatPulse") },
                new() { Finish = EliteShellFinish.HopoGlow, Material = Load("Rectangular/EliteAccentHOPOGlow") },
                new() { Finish = EliteShellFinish.Wildcard, Material = Load("WildcardMiddle") },
            };
            if (palette.Choices.Any(entry => !entry.Material)) throw new InvalidOperationException("Missing drum shell finish");
            Save(palette, "Assets/Resources/EliteShellPalette.asset");
            AssetDatabase.SaveAssets();
        }

        private static Vector3 Vector(float[] a, int i) => new(a[3*i], a[3*i+1], a[3*i+2]);

        private static T Save<T>(T value, string path) where T : UnityEngine.Object
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!existing)
            {
                AssetDatabase.CreateAsset(value, path);
                return value;
            }
            EditorUtility.CopySerialized(value, existing);
            UnityEngine.Object.DestroyImmediate(value);
            return existing;
        }

        private static Material Finish(string role, bool ghost)
        {
            string stock = role switch
            {
                "Base" => ghost ? "EliteVolumeCymbalGhostBase" : "EliteVolumeCymbalBase",
                "Ghost" => "EliteHiHatDark",
                "GemRing" => "NoteMiddle",
                "Accent" => "EliteAccentHOPOGlow",
                _ => null
            };
            if (stock != null) return AssetDatabase.LoadAssetAtPath<Material>(FINISHES + stock + ".mat");
            string path = ART + "/" + role + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("YARG/Elite/Cylinder")) { name = role };
                material.SetFloat("_Finish", role switch { "Shell" => 1, "Head" => 2, "Hoop" => 3, "Metal" => 4, _ => throw new ArgumentException(role) });
                if (role is "Hoop" or "Metal") material.SetFloat("_MetalTintReference", 83f / 255f);
                AssetDatabase.CreateAsset(material, path);
            }
            return material;
        }

        private static void SaveModel(string name, Mesh mesh, Surface[] slots, ThemeNoteType type, bool compact)
        {
            var root = new GameObject(name);
            try
            {
                var note = root.AddComponent<ThemeNote>();
                var body = new GameObject("Drum");
                body.transform.SetParent(root.transform, false);
                // The front of the foot sits at -.00648. Clear the .039-high accent kick.
                // Bring the lifted foot toward the player so its projected front edge
                // meets the kick at the same point as the adjacent cymbal.
                body.transform.localPosition = new Vector3(0, .046f, -.046f);
                if (compact) body.transform.localScale = new Vector3(2f/3f, 1, 1);
                body.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = body.AddComponent<MeshRenderer>();
                var colors = new List<MeshEmissionMaterialIndex>();
                var metal = new List<MeshEmissionMaterialIndex>();
                var materials = new Material[slots.Length];
                for (int i = 0; i < slots.Length; i++)
                {
                    string role = slots[i].role;
                    materials[i] = Finish(role, name.EndsWith("Ghost", StringComparison.Ordinal));
                    if (!materials[i]) throw new InvalidOperationException("Missing Elite finish " + role);
                    var slot = new MeshEmissionMaterialIndex { Mesh = renderer, MaterialIndex = i };
                    if (role is "Shell" or "Head" or "GemRing") { slot.EmissionMultiplier = 1; colors.Add(slot); }
                    if (role is "Hoop" or "Base" or "Metal") metal.Add(slot);
                }
                renderer.sharedMaterials = materials;
                int ring = Array.FindIndex(slots, s => s.role == "GemRing");
                if (ring >= 0)
                    body.AddComponent<EliteHeadZones>().Configure(Array.FindIndex(slots, s => s.role == "Head"), ring);
                var config = new SerializedObject(note);
                config.FindProperty("<NoteType>k__BackingField").intValue = (int)type;
                VolumeHiHatAuthoring.SetSlots(config, "_coloredMaterials", colors);
                VolumeHiHatAuthoring.SetSlots(config, "_coloredMetalMaterials", metal);
                config.ApplyModifiedPropertiesWithoutUndo();
                if (!PrefabUtility.SaveAsPrefabAsset(root, MODELS + "/" + name + ".prefab"))
                    throw new IOException("Failed to save " + name);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}
