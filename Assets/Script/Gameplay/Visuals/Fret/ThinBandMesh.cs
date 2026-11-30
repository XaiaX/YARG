using System.Collections.Generic;
using UnityEngine;

namespace YARG.Gameplay.Visuals
{
    internal enum ThinBandShape
    {
        Drum,
        Cymbal,
        Kick
    }

    internal static class ThinBandMesh
    {
        internal const int CENTER = 2;
        private static readonly Mesh[] _shapes = new Mesh[3];
        internal static Mesh For(ThinBandShape shape)
        {
            int index = (int) shape;
            if (_shapes[index] == null) _shapes[index] = Build(shape);
            return _shapes[index];
        }

        private static Texture2D _outwardShade;
        internal static Texture2D OutwardShade
        {
            get
            {
                if (_outwardShade != null) return _outwardShade;
                _outwardShade = new Texture2D(2, 1, TextureFormat.RGBA32, false, true)
                {
                    name = "Elite band outward shade", wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                _outwardShade.SetPixel(0, 0, Color.white);
                _outwardShade.SetPixel(1, 0, new Color(.70f, .70f, .70f, 1f));
                _outwardShade.Apply(false, true);
                return _outwardShade;
            }
        }

        private static Mesh Build(ThinBandShape shape)
        {
            var vertices = new List<Vector3>();
            var rim = new List<int>();
            var bevel = new List<int>();
            var floor = new List<int>();
            // Dimensions are local to the .394 × .105 receptor. The narrow lip
            // and bevel each take about .008 highway units along all four edges.
            var bottom = Corners(.5f, .5f, -.5f);
            var outside = Corners(.5f, .5f, .5f);
            var lip = Corners(.48f, .424f, .5f);
            var inside = Corners(.46f, .348f, .09f);
            for (int i = 0; i < outside.Length; i++)
            {
                int next = (i + 1) % outside.Length;
                AddQuad(rim, bottom[i], bottom[next], outside[next], outside[i]);
                AddQuad(rim, outside[i], outside[next], lip[next], lip[i]);
                AddQuad(bevel, lip[i], lip[next], inside[next], inside[i]);
            }
            int floorStart = vertices.Count;
            vertices.AddRange(inside);
            for (int i = 1; i < inside.Length - 1; i++)
            {
                floor.Add(floorStart);
                floor.Add(floorStart + i);
                floor.Add(floorStart + i + 1);
            }
            var mesh = new Mesh { name = $"Recessed Elite {shape} strike band", subMeshCount = 3 };
            mesh.SetVertices(vertices);
            // Interpolate between the two texel centers across the full depth.
            // The back receptor rotates this symmetric mesh to reverse the gradient.
            mesh.SetUVs(0, vertices.ConvertAll(v => new Vector2(.5f - .5f * v.z, .5f)));
            mesh.SetTriangles(rim, 0);
            mesh.SetTriangles(bevel, 1);
            mesh.SetTriangles(floor, CENTER);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;

            Vector3[] Corners(float x, float z, float y)
            {
                if (shape == ThinBandShape.Drum)
                    return new[] { new Vector3(-x, y, -z), new Vector3(-x, y, z),
                        new Vector3(x, y, z), new Vector3(x, y, -z) };

                // Keep the arc centers fixed across the lip and bevel so their thickness
                // follows the curved ends. One segment gives dedicated kicks clipped corners.
                int segments = shape == ThinBandShape.Cymbal ? 5 : 1;
                float radiusX = x - .37f;
                float radiusZ = z - .035f;
                var contour = new Vector3[4 * (segments + 1)];
                for (int corner = 0; corner < 4; corner++)
                {
                    float centerX = corner < 2 ? -.37f : .37f;
                    float centerZ = corner == 1 || corner == 2 ? .035f : -.035f;
                    for (int i = 0; i <= segments; i++)
                    {
                        float angle = (-90f - 90f * (corner + (float) i / segments)) * Mathf.Deg2Rad;
                        contour[corner * (segments + 1) + i] = new Vector3(
                            centerX + Mathf.Cos(angle) * radiusX, y, centerZ + Mathf.Sin(angle) * radiusZ);
                    }
                }
                return contour;
            }

            void AddQuad(List<int> indices, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int start = vertices.Count;
                vertices.Add(a);
                vertices.Add(b);
                vertices.Add(c);
                vertices.Add(d);
                indices.Add(start);
                indices.Add(start + 1);
                indices.Add(start + 2);
                indices.Add(start);
                indices.Add(start + 2);
                indices.Add(start + 3);
            }
        }
    }
}
