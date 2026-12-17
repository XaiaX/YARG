using System.Collections.Generic;
using UnityEngine;

namespace YARG.Gameplay.Visuals
{
    // The same cross section is used for the baked kick and the visible sections of a sliced kick.
    public sealed class FiestaKickMesh
    {
        public const float CORNER = .022f;
        private const float CURVE_SPACING = .075f;
        private readonly List<Vector3> _vertices = new();
        private readonly List<Vector2> _uv = new();
        private readonly List<Vector2> _heightUV = new();
        private readonly List<int>[] _faces = { new(), new(), new() };

        public void Clear()
        {
            _vertices.Clear();
            _uv.Clear();
            _heightUV.Clear();
            foreach (var faces in _faces) faces.Clear();
        }

        // Radius zero gives a flush cut at the pedal.
        public void AddBeam(float left, float right, float depth, float height, bool ghost, bool accent,
            float leftRadius, float rightRadius, float xUnitsPerHighwayUnit, float uvOrigin, float uvWidth, bool whiteTop = false, bool openNote = false)
        {
            float width = right - left;
            if (width <= .00001f) return;
            float halfDepthX = .5f * depth * xUnitsPerHighwayUnit;
            bool roundLeft = Mathf.Approximately(leftRadius, halfDepthX);
            bool roundRight = Mathf.Approximately(rightRadius, halfDepthX);
            float radiusSum = leftRadius + rightRadius;
            if (radiusSum > width)
            {
                leftRadius *= width / radiusSum;
                rightRadius *= width / radiusSum;
            }
            float spacing = CURVE_SPACING * xUnitsPerHighwayUnit;
            int divisions = Mathf.Max(1, Mathf.CeilToInt(width / spacing));
            int ArcSteps(float radius) => radius <= 0f ? 0 :
                Mathf.Max(3, Mathf.CeilToInt(radius * (Mathf.PI * .5f) / spacing));
            int leftSteps = ArcSteps(leftRadius);
            int rightSteps = ArcSteps(rightRadius);
            int count = divisions + 1 + leftSteps + rightSteps;
            int loop = 2 * count;
            int outer = accent ? 2 : ghost || openNote ? 1 : 0;
            int first = _vertices.Count;

            void Layer(float inset, float y, int material, bool connect = true)
            {
                int start = _vertices.Count;
                for (int side = 0; side < 2; side++)
                for (int n = 0; n < count; n++)
                {
                    int i = side == 0 ? n : count - 1 - n;
                    bool roundEnd = (roundLeft && i <= leftSteps) || (roundRight && i >= leftSteps + divisions);
                    // Extrude the curved wall to full height, then lay the colored shoulder
                    // and its contrast border flat along the top of the same arc.
                    float edgeInset = roundEnd && y == 0f ? 0f : inset;
                    float vertexY = roundEnd && y >= height * .65f ? height : y;
                    float z = depth * .5f - edgeInset;
                    float x;
                    if (i < leftSteps || i > leftSteps + divisions)
                    {
                        bool atLeft = i < leftSteps;
                        float rx = atLeft ? leftRadius : rightRadius;
                        float rz = Mathf.Min(depth * .5f, rx / xUnitsPerHighwayUnit);
                        int arc = atLeft ? leftSteps - i : i - (leftSteps + divisions);
                        float angle = arc * (Mathf.PI * .5f / (atLeft ? leftSteps : rightSteps));
                        float arcX = Mathf.Sin(angle) * Mathf.Max(0f, rx - edgeInset * xUnitsPerHighwayUnit);
                        float center = whiteTop ? Mathf.Max(rx, Mathf.Min(width * .5f, edgeInset * xUnitsPerHighwayUnit)) : rx;
                        x = atLeft ? left + center - arcX : right - center + arcX;
                        z -= Mathf.Max(0f, rz - edgeInset) * (1f - Mathf.Cos(angle));
                    }
                    else
                    {
                        float innerLeft = left + leftRadius;
                        float innerRight = right - rightRadius;
                        if (whiteTop)
                        {
                            innerLeft = left + Mathf.Max(leftRadius, edgeInset*xUnitsPerHighwayUnit);
                            innerRight = right - Mathf.Max(rightRadius, edgeInset*xUnitsPerHighwayUnit);
                            if (innerLeft > innerRight) innerLeft = innerRight = (left + right)*.5f;
                        }
                        x = Mathf.Lerp(innerLeft, innerRight, (i - leftSteps) / (float)divisions);
                    }
                    if (side == 0) z = -z;
                    _vertices.Add(new Vector3(x, vertexY, z));
                    _uv.Add(new Vector2((x - uvOrigin) / uvWidth, .5f + z / depth));
                    _heightUV.Add(new Vector2(vertexY / height, 0f));
                }
                if (start == first || !connect) return;
                for (int i = 0; i < loop; i++)
                {
                    int a = start + i, b = start + (i + 1) % loop;
                    Quad(_faces[material], a - loop, a, b, b - loop);
                }
            }

            void Cap(int start, bool top)
            {
                for (int i = 0; i < count - 1; i++)
                {
                    int a = start + i, b = start + loop - 1 - i;
                    if (top) Quad(_faces[0], a + 1, a, b, b - 1);
                    else Quad(_faces[outer], b, a, a + 1, b - 1);
                }
            }

            Layer(.0012f, 0f, outer);
            Cap(first, false);
            Layer(0f, height * .09f, outer);
            if (openNote)
            {
                if (accent) Layer(0f, height * .60f, outer);
                Layer(0f, height, 1);
                Layer(0f, height, 0, connect: false);
                Cap(_vertices.Count - loop, true);
                return;
            }
            Layer(0f, height * .65f, outer);
            float shoulder = accent ? .010f : .004f;
            Layer(shoulder, height * .86f, outer);
            Layer(shoulder + (whiteTop ? .019f : accent ? .009f : .006f), height, accent || ghost ? 1 : 0);
            Cap(_vertices.Count - loop, true);
        }

        private static void Quad(List<int> faces, int a, int b, int c, int d)
        {
            faces.Add(a); faces.Add(b); faces.Add(c);
            faces.Add(a); faces.Add(c); faces.Add(d);
        }

        public void Write(Mesh mesh, bool ghost, bool accent)
        {
            mesh.Clear();
            mesh.SetVertices(_vertices);
            mesh.SetUVs(0, _uv);
            mesh.SetUVs(1, _heightUV);
            mesh.subMeshCount = accent ? 3 : ghost ? 2 : 1;
            for (int i = 0; i < mesh.subMeshCount; i++) mesh.SetTriangles(_faces[i], i, false);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }
    }
}
