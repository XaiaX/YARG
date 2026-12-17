using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using YARG.Gameplay.Visuals;
using YARG.Themes;

namespace YARG.Editor
{
    public static class FiestaKickAuthoring
    {
        private const string DIRECTORY = "Assets/Resources/FiestaKicks";
        private const float FRONT_Z = 0f;

        [MenuItem("YARG/Elite Drums/Bake Fiesta kick bars")]
        public static void Bake() => Bake(false);
        public static void BakeEliteAccents() => Bake(true);

        private static void Bake(bool whiteTop)
        {
            string directory = whiteTop ? "Assets/Resources/EliteAccentKicks" : DIRECTORY;
            if (!AssetDatabase.IsValidFolder(directory))
                AssetDatabase.CreateFolder("Assets/Resources", whiteTop ? "EliteAccentKicks" : "FiestaKicks");
            var candy = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/FiestaCandy.mat");
            var palette = AssetDatabase.LoadAllAssetsAtPath("Assets/Resources/Fourteen Night Fiesta.asset").OfType<Material>();
            var ink = palette.Single(m => m.name == "Fiesta ink");
            var rail = palette.Single(m => m.name == "Fiesta accent rail");
            foreach (bool dedicated in new[] { false, true })
            foreach (bool flam in new[] { false, true })
            foreach (var dynamic in new[] { "Normal", "Ghost", "Accent" })
            {
                bool ghost = dynamic == "Ghost", accent = dynamic == "Accent";
                if (whiteTop && !accent) continue;
                var type = EliteKickAppearance.Select(accent, ghost, flam, dedicated);
                string stem = (dedicated ? "Lane" : "Highway") + (flam ? "Flam" : "") + dynamic;
                var material = GetBeamMaterial(ghost ? "Ghost" : "Normal", candy);
                var glow = whiteTop ? AssetDatabase.LoadAssetAtPath<Material>(
                    "Assets/Art/Materials/Gameplay/Notes/Rectangular/EliteAccentHOPOGlow.mat") : null;
                var materials = whiteTop ? new[] { glow, ink, material } : accent ? new[] { material, ink, rail } : ghost ? new[] { material, ink } : new[] { material };
                float width = dedicated ? .4f : flam ? .56f : 2f;
                float depth = ghost ? .094f : .128f;
                float height = ghost ? .014f : accent ? .036f : .021f;
                var geometry = new FiestaKickMesh();
                geometry.AddBeam(-width * .5f, width * .5f, depth, height, ghost, accent,
                    FiestaKickMesh.CORNER, FiestaKickMesh.CORNER, 1f, -width * .5f, width, whiteTop);
                var mesh = new Mesh();
                geometry.Write(mesh, ghost, accent);
                mesh = SaveMesh(directory, stem, mesh);
                var root = new GameObject(stem);
                try
                {
                    var note = root.AddComponent<ThemeNote>();
                    var fields = new SerializedObject(note);
                    fields.FindProperty("<NoteType>k__BackingField").intValue = (int)type;
                    MeshFilter MakeBar(string name, Vector3 offset, string property)
                    {
                        var body = new GameObject(name);
                        body.transform.SetParent(root.transform, false);
                        body.transform.localPosition = offset + new Vector3(0f, .003f, FRONT_Z + depth * .5f);
                        var filter = body.AddComponent<MeshFilter>();
                        filter.sharedMesh = mesh;
                        var renderer = body.AddComponent<MeshRenderer>();
                        renderer.sharedMaterials = materials;
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                        VolumeHiHatAuthoring.SetSlots(fields, property,
                            new List<MeshEmissionMaterialIndex> { new() { Mesh = renderer, MaterialIndex = whiteTop ? 2 : 0, EmissionMultiplier = 1 } });
                        return filter;
                    }
                    if (flam)
                    {
                        float x = dedicated ? 0f : 1f - width * .5f;
                        var primary = MakeBar("Primary beam", new Vector3(x, 0f, 0f), "_coloredMaterials");
                        var secondary = MakeBar("Secondary beam", dedicated ? new Vector3(0f, height + .006f, .015f) :
                            new Vector3(-x, 0f, 0f), "_coloredKick2Materials");
                        fields.FindProperty("_kickFlamSwapForLefty").boolValue = !dedicated;
                        if (!dedicated)
                        {
                            root.AddComponent<ClassicKickFlamVisual>().SetAuthoredParts(new[] { secondary, primary });
                            root.AddComponent<FiestaKickSlices>().SetBeams(secondary, primary, whiteTop);
                        }
                    }
                    else
                    {
                        var beam = MakeBar("Bevelled beam", Vector3.zero, "_coloredMaterials");
                        if (!dedicated) root.AddComponent<FiestaKickSlices>().SetBeams(beam, null, whiteTop);
                    }
                    fields.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.SaveAsPrefabAsset(root, $"{directory}/{stem}.prefab");
                }
                finally { Object.DestroyImmediate(root); }
            }
            AssetDatabase.SaveAssets();
        }

        internal static Mesh SaveMesh(string directory, string stem, Mesh mesh, string meshName = null)
        {
            mesh.name = meshName ?? stem;
            string path = $"{directory}/{stem}.asset";
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!saved)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            EditorUtility.CopySerialized(mesh, saved);
            EditorUtility.SetDirty(saved);
            Object.DestroyImmediate(mesh);
            return saved;
        }

        private static Material GetBeamMaterial(string name, Material candy)
        {
            string path = $"{DIRECTORY}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(candy);
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetFloat("_KickBeam", 1f);
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
