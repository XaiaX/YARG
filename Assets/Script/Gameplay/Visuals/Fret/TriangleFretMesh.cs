using System.Collections.Generic;
using UnityEngine;

namespace YARG.Gameplay.Visuals
{
    internal static class TriangleFretMesh
    {
        private static readonly Mesh[,] _faces = new Mesh[2, 2];
        private static readonly Texture2D[] _finishes = new Texture2D[2];

        internal static Mesh For(bool triangle, bool candy)
        {
            ref var face = ref _faces[triangle ? 1 : 0, candy ? 1 : 0];
            if (face == null) face = Build(triangle, candy);
            return face;
        }

        internal static Texture2D Finish(bool candy)
        {
            ref var texture = ref _finishes[candy ? 1 : 0];
            if (texture != null) return texture;
            texture = new Texture2D(1, 32, TextureFormat.RGBA32, false, true)
            {
                name = "Triangle fret finish",
                wrapMode = TextureWrapMode.Clamp
            };
            for (int i = 0; i < texture.height; i++)
            {
                float t = i / (texture.height - 1f);
                float shine = candy ? .48f + .35f * t + .48f * Mathf.Exp(-110f * (t - .77f) * (t - .77f)) : .86f + .14f * t;
                texture.SetPixel(0, i, Color.white * shine);
            }
            texture.Apply(false, true);
            return texture;
        }

        private static Mesh Build(bool triangle, bool candy)
        {
            var points = triangle
                ? new[] { new Vector2(-.5f, -.5f), new Vector2(0, .5f), new Vector2(.5f, -.5f) }
                : new[] { new Vector2(-.5f, -.5f), new Vector2(-.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, -.5f) };
            var vertices = new List<Vector3>();
            var rim = new List<int>();
            var bevel = new List<int>();
            var face = new List<int>();
            int steps = candy ? 6 : 2;
            int count = points.Length * (steps + 1);
            var center = triangle ? new Vector2(0, -.14f) : Vector2.zero;
            float radius = candy ? .19f : .065f;

            void Layer(float inset, float height)
            {
                for (int i = 0; i < points.Length; i++)
                {
                    var tip = points[i];
                    var start = Vector2.Lerp(tip, points[(i + points.Length - 1) % points.Length], radius);
                    var end = Vector2.Lerp(tip, points[(i + 1) % points.Length], radius);
                    for (int j = 0; j <= steps; j++)
                    {
                        float t = j / (float) steps;
                        var edge = Vector2.Lerp(Vector2.Lerp(start, tip, t), Vector2.Lerp(tip, end, t), t);
                        var point = Vector2.Lerp(edge, center, inset);
                        vertices.Add(new Vector3(point.x, height, point.y));
                    }
                }
            }

            void Join(int layer, List<int> triangles)
            {
                for (int i = 0; i < count; i++)
                {
                    int a = layer * count + i;
                    int b = layer * count + (i + 1) % count;
                    triangles.AddRange(new[] { a, b, a + count, b, b + count, a + count });
                }
            }

            Layer(0, -.5f);
            Layer(.015f, .36f);
            Layer(triangle ? (candy ? .17f : .155f) : .09f, .5f);
            Layer(triangle ? (candy ? .26f : .23f) : .15f, candy ? .32f : .06f);
            Join(0, bevel);
            Join(1, rim);
            Join(2, bevel);
            vertices.Add(new Vector3(0, candy ? .47f : .06f, center.y));
            for (int i = 0; i < count; i++)
                face.AddRange(new[] { 3 * count + i, 3 * count + (i + 1) % count, 4 * count });

            var mesh = new Mesh { name = triangle ? "Split triangle" : "Full fret", subMeshCount = 3 };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, vertices.ConvertAll(v => new Vector2(.5f, .5f + v.z)));
            mesh.SetTriangles(rim, 0);
            mesh.SetTriangles(bevel, 1);
            mesh.SetTriangles(face, ThinBandMesh.CENTER);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
