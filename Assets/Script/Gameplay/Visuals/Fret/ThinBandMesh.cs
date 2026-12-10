using System.Collections.Generic;
using UnityEngine;

namespace YARG.Gameplay.Visuals
{
    internal enum ThinBandShape
    {
        Drum,
        Cymbal,
        Kick,
        SingleRow
    }

    internal static class ThinBandMesh
    {
        internal const int CENTER = 2;
        private static readonly Mesh[] _shapes = new Mesh[4];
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
            // X and Z have different scales in the scene. Insets here give the single row
            // a roughly .012-wide lip and bevel on each side of the face.
            bool singleRow = shape == ThinBandShape.SingleRow;
            var bottom = Corners(.5f, .5f, -.5f);
            var outside = Corners(.5f, .5f, .5f);
            float lipDepth = singleRow ? .06f : .076f;
            float lipWidth = singleRow ? .032f : .02f;
            var lip = Corners(.5f - lipWidth, .5f - lipDepth, .5f);
            var inside = Corners(.5f - 2 * lipWidth, .5f - 2 * lipDepth, .09f);
            for (int i = 0; i < outside.Length; i++)
            {
                int next = (i + 1) % outside.Length;
                AddQuad(rim, bottom[i], bottom[next], outside[next], outside[i]);
                AddQuad(rim, outside[i], outside[next], lip[next], lip[i]);
                AddQuad(bevel, lip[i], lip[next], inside[next], inside[i]);
            }
            int floorStart = vertices.Count;
            vertices.AddRange(inside);
            // Pair the back and front vertices at each X so the recessed face bends
            // at the same points as the lip, even on the rectangular drum frets.
            for (int i = 0; i < inside.Length / 2 - 1; i++)
            {
                int back = floorStart + i, front = floorStart + inside.Length - 1 - i;
                floor.Add(back);
                floor.Add(back + 1);
                floor.Add(front);
                floor.Add(back + 1);
                floor.Add(front - 1);
                floor.Add(front);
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
                const int widthSegments = 8;
                int arcSegments = shape switch
                {
                    ThinBandShape.Drum => 0,
                    ThinBandShape.Kick => 1,
                    _ => 5
                };
                float arcX = arcSegments == 0 ? x : singleRow ? .375f : .37f;
                float arcZ = singleRow ? .265f : .035f;
                int half = widthSegments + 1 + 2 * arcSegments;
                var contour = new Vector3[2 * half];
                for (int i = 0; i < half; i++)
                {
                    float px, pz;
                    if (i < arcSegments || i >= half - arcSegments)
                    {
                        bool left = i < arcSegments;
                        int step = left ? arcSegments - i : i - (half - 1 - arcSegments);
                        float angle = step * Mathf.PI / (2 * arcSegments);
                        px = arcX + Mathf.Sin(angle) * (x - arcX);
                        if (left) px = -px;
                        pz = arcZ + Mathf.Cos(angle) * (z - arcZ);
                    }
                    else
                    {
                        px = Mathf.Lerp(-arcX, arcX, (i - arcSegments) / (float)widthSegments);
                        pz = z;
                    }
                    contour[i] = new Vector3(px, y, pz);
                    contour[contour.Length - 1 - i] = new Vector3(px, y, -pz);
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
