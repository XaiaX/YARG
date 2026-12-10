using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using YARG.Themes;
using Object = UnityEngine.Object;

namespace YARG.Editor
{
    public static class FiestaPadFlamAuthoring
    {
        private const string MODELS = "Assets/Resources/FiestaPadFlams";
        private const string MESHES = "Assets/Art/Meshes/Gameplay/Notes/FiestaPadFlams";
        private const string PALETTE = "Assets/Resources/Fourteen Night Fiesta.asset";

        [MenuItem("YARG/Elite Drums/Bake Fiesta pad flams")]
        public static void Bake()
        {
            if (!AssetDatabase.IsValidFolder(MODELS))
                AssetDatabase.CreateFolder("Assets/Resources", "FiestaPadFlams");
            if (!AssetDatabase.IsValidFolder(MESHES))
                AssetDatabase.CreateFolder("Assets/Art/Meshes/Gameplay/Notes", "FiestaPadFlams");

            var finishes = AssetDatabase.LoadAllAssetsAtPath(PALETTE).OfType<Material>().ToDictionary(m => m.name);
            var single = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/FiestaCandy.mat");
            if (!single || !single.HasProperty("_FlamVertexTint"))
                throw new InvalidOperationException("The Fiesta candy pad material must support flam vertex shading.");
            var paired = new Material(single) { name = "Fiesta paired candy" };
            paired.SetFloat("_FlamVertexTint", 1f);
            var candy = SaveAsset(paired, MESHES + "/Paired candy.mat");
            foreach (bool flat in new[] { true, false })
            foreach (bool regularWidth in flat ? new[] { true, false } : new[] { false })
            foreach (var dynamic in new[] { ThemeNoteType.Normal, ThemeNoteType.Ghost, ThemeNoteType.Accent })
            {
                bool ghost = dynamic == ThemeNoteType.Ghost;
                var shape = flat ? "Flat" : "V";
                var name = (regularWidth ? "Regular" : "Wide") + shape +
                    (dynamic == ThemeNoteType.Normal ? "Neutral" : dynamic.ToString());
                float width = (regularWidth ? .3849f : .5774f) * (ghost ? .84f : 1f);
                float height = ghost ? .105f : .133f;
                float depth = ghost ? .095f : .107f;
                float jointWidth = width * (flat ? .057f : .085f);

                var root = new GameObject(name);
                try
                {
                    var slots = new List<MeshEmissionMaterialIndex>();
                    var note = root.AddComponent<ThemeNote>();
                    var joinSize = new Vector3(jointWidth + .002f, height * (flat ? .78f : .72f), depth * .95f);
                    var joint = AddPart(root, "Center join", name, FiestaPadAuthoring.BuildPrism(joinSize,
                        Array.Empty<float>(), new[] { 0 }), finishes["Fiesta dark anodized frame"]);
                    foreach (bool right in new[] { false, true })
                    {
                        float halfWidth = (width - jointWidth) * .5f;
                        var half = BuildHalf(new Vector3(halfWidth, height, depth), jointWidth, flat, dynamic, right);
                        string label = right ? "Right pad" : "Left pad";
                        var renderer = dynamic switch
                        {
                            ThemeNoteType.Accent => AddPart(root, label, name, half, candy,
                                finishes["Fiesta accent rail"], finishes["Fiesta ink"]),
                            ThemeNoteType.Ghost => AddPart(root, label, name, half, candy, finishes["Fiesta ink"]),
                            _ => AddPart(root, label, name, half, candy)
                        };
                        slots.Add(new MeshEmissionMaterialIndex { Mesh = renderer, EmissionMultiplier = 1f });
                    }
                    var foot = FiestaPadAuthoring.AddBase(root, FiestaPadAuthoring.BaseFinish(ghost));
                    var config = new SerializedObject(note);
                    config.FindProperty("<NoteType>k__BackingField").intValue =
                        (int) Enum.Parse(typeof(ThemeNoteType), "Elite" + shape + "Flam" +
                            (dynamic == ThemeNoteType.Normal ? "" : dynamic.ToString()));
                    VolumeHiHatAuthoring.SetSlots(config, "_coloredMaterials", slots);
                    VolumeHiHatAuthoring.SetSlots(config, "_coloredMetalMaterials", new List<MeshEmissionMaterialIndex>
                    {
                        new() { Mesh = joint },
                        new() { Mesh = foot }
                    });
                    config.ApplyModifiedPropertiesWithoutUndo();
                    FiestaPadAuthoring.SaveLaneGem(root, MODELS + "/" + name + ".prefab");
                }
                finally { Object.DestroyImmediate(root); }
            }
            AssetDatabase.SaveAssets();
        }

        private static Mesh BuildHalf(Vector3 size, float jointWidth, bool flat, ThemeNoteType dynamic, bool right)
        {
            bool marked = dynamic != ThemeNoteType.Normal;
            // The flat swaps inner and outer marks so its dynamics remain legible beside the V.
            bool markAtJoin = flat == (dynamic == ThemeNoteType.Accent);
            bool markAtLeft = right == markAtJoin;
            float marker = dynamic == ThemeNoteType.Ghost ? .30f : .21f;
            var boundaries = new List<float> { .40f, .65f };
            bool accent = dynamic == ThemeNoteType.Accent;
            if (marked) boundaries.Add(markAtLeft ? marker : 1f - marker);
            if (accent)
            {
                float inkWidth = Mathf.Min(.008f / size.x, .065f);
                boundaries.Add(markAtLeft ? marker + inkWidth : 1f - marker - inkWidth);
            }
            boundaries.Sort();
            var slices = new int[boundaries.Count + 1];
            if (marked) slices[markAtLeft ? 0 : slices.Length - 1] = 1;
            if (accent) slices[markAtLeft ? 1 : slices.Length - 2] = 2;
            var mesh = FiestaPadAuthoring.BuildPrism(size, boundaries.ToArray(), slices, accent);
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            var tints = new Color[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var point = vertices[i];
                float fromJoin = .5f + (right ? point.x : -point.x) / size.x;
                float elevation = point.y / size.y;
                if (!flat)
                {
                    // A central valley and two outer shoulders read equally from either side of the kit.
                    float slope = (right ? 1 : -1) * .36f * size.y / size.x;
                    float heightScale = .64f + .36f * fromJoin;
                    float ny = normals[i].y / heightScale;
                    normals[i] = new Vector3(normals[i].x - slope * elevation * ny, ny, normals[i].z).normalized;
                    point.y *= heightScale;
                }
                point.x += (right ? 1 : -1) * (size.x + jointWidth) * .5f;
                point.z += .054f;
                vertices[i] = point;
                float shade = flat ? .60f * Mathf.SmoothStep(0, 1, fromJoin) * Mathf.Lerp(.52f, 1, elevation)
                    : .65f * (1 - Mathf.SmoothStep(0, 1, fromJoin));
                tints[i] = Color.Lerp(Color.white, Color.black, shade);
            }
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.colors = tints;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static MeshRenderer AddPart(GameObject root, string label, string modelName, Mesh mesh, params Material[] materials)
        {
            mesh.name = modelName + " " + label;
            var child = new GameObject(label);
            child.transform.SetParent(root.transform, false);
            // The halves are baked in the same coordinate system for the beat-synced shader.
            if (label == "Center join") child.transform.localPosition = new Vector3(0f, 0f, .054f);
            child.AddComponent<MeshFilter>().sharedMesh = SaveAsset(mesh, MESHES + "/" + mesh.name + ".asset");
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            return renderer;
        }

        private static T SaveAsset<T>(T source, string path) where T : Object
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!existing)
            {
                AssetDatabase.CreateAsset(source, path);
                return source;
            }
            EditorUtility.CopySerialized(source, existing);
            Object.DestroyImmediate(source);
            EditorUtility.SetDirty(existing);
            return existing;
        }
    }
}
