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
        public Entry[] Choices;
        private static EliteShellPalette _instance;

        internal static Material Get(EliteShellFinish finish)
        {
            if (!_instance) _instance = Resources.Load<EliteShellPalette>("EliteShellPalette");
            foreach (var entry in _instance.Choices)
                if (entry.Finish == finish) return entry.Material;
            return _instance.Cylinder;
        }
    }
}
