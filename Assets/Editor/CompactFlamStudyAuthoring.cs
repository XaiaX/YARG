using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace YARG.Editor
{
    public static class CompactFlamStudyAuthoring
    {
        [MenuItem("YARG/Elite Drums/Bake compact flat flam surfaces")]
        public static void Bake()
        {
            foreach (string name in new[] { "Flat flam colored surface", "Flat flam ghost surface" })
            {
                var source = AssetDatabase.LoadAssetAtPath<Mesh>(
                    $"Assets/Art/Studies/EliteDrumDynamics/Flams/{name}.asset");
                var mesh = Object.Instantiate(source);
                mesh.name = "Compact " + name;
                AddShoulderTabs(mesh);
                string path = $"Assets/Resources/{mesh.name}.asset";
                if (File.Exists(path))
                {
                    EditorUtility.CopySerialized(mesh, AssetDatabase.LoadAssetAtPath<Mesh>(path));
                    Object.DestroyImmediate(mesh);
                }
                else
                    AssetDatabase.CreateAsset(mesh, path);
            }
            AssetDatabase.SaveAssets();
        }

        private static void AddShoulderTabs(Mesh mesh)
        {
            var positions = new List<Vector3>(mesh.vertices);
            var normals = new List<Vector3>(mesh.normals);
            var tangents = new List<Vector4>(mesh.tangents);
            var colors = new List<Color>(mesh.colors);
            var uv = new List<Vector2>(mesh.uv);
            var metal = new List<int>(mesh.GetTriangles(1));
            var center = mesh.bounds.center;

            // Trace the shoulder from the trapezoid's upper lip. Each row gives
            // distance from the lens midpoint, height, and half-width of the tab.
            var profile = new[]
            {
                new Vector3(.0530f, .0930f, .060f),
                new Vector3(.0500f, .1120f, .056f),
                new Vector3(.0440f, .1290f, .049f),
                new Vector3(.0335f, .1395f, .044f),
                new Vector3(.0210f, .1415f, .039f),
                new Vector3(.0180f, .1365f, .035f)
            };
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 Point(Vector3 row, int edge)
                {
                    bool bevel = edge == 0 || edge == 3;
                    float across = edge < 2 ? -1f : 1f;
                    return new Vector3(center.x + across * (row.z - (bevel ? 0f : .008f)),
                        row.y - (bevel ? .005f : 0f), center.z + side * row.x);
                }

                for (int row = 0; row < profile.Length - 1; row++)
                for (int edge = 0; edge < 3; edge++)
                {
                    var a = Point(profile[row], edge);
                    var b = Point(profile[row + 1], edge);
                    var c = Point(profile[row + 1], edge + 1);
                    var d = Point(profile[row], edge + 1);
                    if (side > 0f) (b, d) = (d, b);
                    var normal = Vector3.Cross(b - a, c - a).normalized;
                    var tangent = Vector3.ProjectOnPlane(Vector3.right, normal).normalized;
                    int first = positions.Count;
                    foreach (var p in new[] { a, b, c, d })
                    {
                        positions.Add(p);
                        normals.Add(normal);
                        tangents.Add(new Vector4(tangent.x, tangent.y, tangent.z, 1f));
                        colors.Add(Color.white);
                        uv.Add(new Vector2(.15f + p.x * .19f, .55f + p.z * 1.6f));
                    }
                    metal.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
                }
            }
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetTangents(tangents);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(metal, 1);
        }
    }
}
