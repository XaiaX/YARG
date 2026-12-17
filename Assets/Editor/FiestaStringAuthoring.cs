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
    public static class FiestaStringAuthoring
    {
        private const string DIRECTORY = "Assets/Resources/FiestaStrings";

        [MenuItem("YARG/Themes/Bake Fiesta guitar and keys")]
        public static void Bake()
        {
            if (!AssetDatabase.IsValidFolder(DIRECTORY))
                AssetDatabase.CreateFolder("Assets/Resources", "FiestaStrings");
            var sources = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Gameplay/Visual/Themes/RectangularTheme.prefab")
                .GetComponent<ThemeComponent>().GetNoteModelsForVisualStyle(VisualStyle.FiveFretGuitar, false);
            var bounds = FiestaPadAuthoring.BoundsInNoteSpace(sources[ThemeNoteType.Normal]);
            var candy = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/FiestaCandy.mat");
            var palette = AssetDatabase.LoadAllAssetsAtPath("Assets/Resources/Fourteen Night Fiesta.asset").OfType<Material>();
            var ink = palette.Single(m => m.name == "Fiesta ink");
            var rail = palette.Single(m => m.name == "Fiesta accent rail");
            var metal = FiestaPadAuthoring.BaseFinish(false);
            foreach (var type in new[] { ThemeNoteType.Normal, ThemeNoteType.HOPO, ThemeNoteType.Tap })
            {
                bool hopo = type == ThemeNoteType.HOPO;
                bool tap = type == ThemeNoteType.Tap;
                var size = bounds.size;
                if (hopo || tap) size.x *= .71f;
                var cuts = hopo ? new[] { .24f, .29f, .71f, .76f } : tap ? new[] { .29f, .71f } : Array.Empty<float>();
                var slots = hopo ? new[] { 0, 2, 1, 2, 0 } : tap ? new[] { 0, 1, 0 } : new[] { 0 };
                var materials = hopo ? new[] { candy, rail, ink } : tap ? new[] { candy, ink } : new[] { candy };
                var mesh = FiestaPadAuthoring.BuildPrism(size, cuts, slots);
                mesh = FiestaKickAuthoring.SaveMesh(DIRECTORY, type.ToString(), mesh, "Fiesta guitar " + type);

                var root = new GameObject(type.ToString());
                try
                {
                    var note = root.AddComponent<ThemeNote>();
                    var body = new GameObject("Fiesta guitar " + type);
                    body.transform.SetParent(root.transform, false);
                    body.transform.localPosition = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                    body.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = body.AddComponent<MeshRenderer>();
                    renderer.sharedMaterials = materials;
                    var colored = new List<MeshEmissionMaterialIndex> { new() { Mesh = renderer, EmissionMultiplier = 1 } };
                    if (tap) colored.Add(new() { Mesh = renderer, MaterialIndex = 1, EmissionMultiplier = 0, ColorMultiplier = .50f });
                    var fields = new SerializedObject(note);
                    fields.FindProperty("<NoteType>k__BackingField").intValue = (int)type;
                    VolumeHiHatAuthoring.SetSlots(fields, "_coloredMaterials", colored);
                    var foot = FiestaPadAuthoring.AddBase(root, metal);
                    body.transform.localScale = new Vector3(1f, 1f - foot.transform.localScale.y / size.y, 1f);
                    VolumeHiHatAuthoring.SetSlots(fields, "_coloredMetalMaterials", new List<MeshEmissionMaterialIndex>
                        { new() { Mesh = foot } });
                    fields.ApplyModifiedPropertiesWithoutUndo();
                    FiestaPadAuthoring.SaveLaneGem(root, $"{DIRECTORY}/{type}.prefab");
                }
                finally { Object.DestroyImmediate(root); }
            }

            // Share the curved, flat-bottom kick bar mesh and give guitar its own role and color bindings.
            foreach (var type in new[] { ThemeNoteType.Open, ThemeNoteType.OpenHOPO })
            {
                string kick = type == ThemeNoteType.OpenHOPO ? "HighwayAccent" : "HighwayNormal";
                var source = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Resources/FiestaKicks/{kick}.prefab");
                var bar = (GameObject)PrefabUtility.InstantiatePrefab(source);
                try
                {
                    bar.name = type.ToString();
                    var renderer = bar.GetComponentInChildren<MeshRenderer>();
                    var face = renderer.sharedMaterial;
                    bool hopo = type == ThemeNoteType.OpenHOPO;
                    var filter = renderer.GetComponent<MeshFilter>();
                    var size = filter.sharedMesh.bounds.size;
                    float radius = size.z * .5f;
                    var geometry = new FiestaKickMesh();
                    geometry.AddBeam(-size.x / 2, size.x / 2, size.z, size.y, false, hopo,
                        radius, radius, 1f, -size.x / 2, size.x, openNote: true);
                    var mesh = new Mesh();
                    geometry.Write(mesh, !hopo, hopo);
                    filter.sharedMesh = FiestaKickAuthoring.SaveMesh(DIRECTORY, type.ToString(), mesh);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
                    renderer.sharedMaterials = hopo ? new[] { face, metal, ink } : new[] { face, metal };
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                    var fields = new SerializedObject(bar.GetComponent<ThemeNote>());
                    fields.FindProperty("<NoteType>k__BackingField").intValue = (int)type;
                    VolumeHiHatAuthoring.SetSlots(fields, "_coloredMetalMaterials", new List<MeshEmissionMaterialIndex>
                        { new() { Mesh = renderer, MaterialIndex = 1 } });
                    fields.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.RecordPrefabInstancePropertyModifications(bar.GetComponent<ThemeNote>());
                    PrefabUtility.SaveAsPrefabAsset(bar, $"{DIRECTORY}/{type}.prefab");
                }
                finally { Object.DestroyImmediate(bar); }
            }
            AssetDatabase.SaveAssets();
        }
    }
}
