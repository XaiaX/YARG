using System;
using UnityEngine;
using YARG.Settings;

namespace YARG.Themes
{
    public sealed class EliteShellPalette : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public EliteShellFinish Finish;
            public Material Material;
        }

        public Material Cylinder;
        public Material CymbalRim;
        public Entry[] Choices;
        private static EliteShellPalette _instance;

        internal static void ApplyCymbalRims(GameObject template)
        {
            if (!_instance) _instance = Resources.Load<EliteShellPalette>("EliteShellPalette");
            foreach (var note in template.GetComponentsInChildren<ThemeNote>(true))
            foreach (var slot in note.ColoredMetalMaterials)
            {
                if (slot.MaterialIndex != 0 || slot.Mesh.name != "Top") continue;
                var materials = slot.Mesh.sharedMaterials;
                if (materials[0].name != "CymbalMetal") continue;
                materials[0] = _instance.CymbalRim;
                slot.Mesh.sharedMaterials = materials;
            }
        }

        internal static Material Get(EliteShellFinish finish)
        {
            if (!_instance) _instance = Resources.Load<EliteShellPalette>("EliteShellPalette");
            foreach (var entry in _instance.Choices)
                if (entry.Finish == finish) return entry.Material;
            return _instance.Cylinder;
        }
    }
}
