using System;
using System.Collections.Generic;
using UnityEngine;

namespace YARG.Themes
{
    internal sealed class FiestaNoteAppearance : ScriptableObject
    {
        [Serializable]
        private struct Finish
        {
            public Material Material;
            public string[] Sources;
        }

        [SerializeField] private Finish[] _finishes;
        private Dictionary<string, Material> _replacements;

        internal static void Apply(GameObject assembledTemplate, bool feetOnly = false)
        {
            var palette = Resources.Load<FiestaNoteAppearance>("Fourteen Night Fiesta");
            if (palette == null)
                throw new InvalidOperationException("Missing Fourteen Night Fiesta note palette.");

            palette.ApplyFinishes(assembledTemplate, feetOnly);
        }

        private void ApplyFinishes(GameObject assembledTemplate, bool feetOnly)
        {
            // Theme bundles can contain independent instances of the same authored material.
            if (_replacements == null)
            {
                _replacements = new Dictionary<string, Material>(StringComparer.Ordinal);
                foreach (var finish in _finishes)
                    foreach (var source in finish.Sources)
                        _replacements.Add(source, finish.Material);
            }

            foreach (var renderer in assembledTemplate.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (feetOnly)
                {
                    var note = renderer.GetComponentInParent<ThemeNote>(true);
                    if (!note || !EliteThemeModels.UsesFiestaFoot(note.NoteType)) continue;
                }
                var materials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null || !_replacements.TryGetValue(materials[i].name, out var replacement))
                        continue;

                    materials[i] = replacement;
                    changed = true;
                }

                if (changed)
                    renderer.sharedMaterials = materials;
            }
        }
    }
}
