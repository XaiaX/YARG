using System;
using System.Linq;

namespace YARG.Gameplay.Visuals
{
    // Seam displacements are measured in mean fret widths. Eliminating the rails
    // and the center anchor leaves at most eight independent coordinates.
    internal sealed class EliteAnchoredFrets
    {
        private readonly int _count;
        private readonly double[] _rest, _width, _ordinaryTarget, _expandedTarget, _ordinaryMax, _expandedMax;
        private readonly float[] _ordinary, _expanded;
        private readonly Fit _ordinaryFit, _expandedFit;

        internal EliteAnchoredFrets(int count, float[] restingEdges)
        {
            _count = count;
            _rest = new double[count + 1];
            _width = new double[count];
            for (int i = 0; i <= count; i++)
                _rest[i] = restingEdges == null ? i : count * (double) restingEdges[i];
            for (int i = 0; i < count; i++) _width[i] = _rest[i + 1] - _rest[i];
            _ordinaryTarget = new double[count];
            _expandedTarget = new double[count];
            _ordinaryMax = new double[count];
            _expandedMax = new double[count];
            _ordinary = new float[count + 1];
            _expanded = new float[count + 1];
            _ordinaryFit = new Fit(_rest, _width);
            _expandedFit = new Fit(_rest, _width);
        }

        internal float OrdinaryWidth(int column) => _ordinary[column + 1] - _ordinary[column];

        internal void Apply(float[] edges, float[] activityWeights, double total, double cap, int hat, double activity)
        {
            bool hasExpansion = false;
            for (int i = 0; i < _count; i++)
            {
                _ordinaryTarget[i] = _count * activityWeights[i] / total;
                _expandedTarget[i] = _count * ((double) edges[i + 1] - edges[i]);
                // Keeping the configured home layout feasible also covers uneven fret presets.
                _ordinaryMax[i] = cap > 0 ? Math.Max(_width[i], _count * cap) : _count;
                double extra = _expandedTarget[i] - _ordinaryTarget[i];
                _expandedMax[i] = _ordinaryMax[i] + Math.Max(0, extra);
                hasExpansion |= Math.Abs(extra) > 1e-5;
            }

            _ordinaryFit.Solve(_ordinaryTarget, _ordinaryMax, hat, activity, _ordinary);
            if (hasExpansion) _expandedFit.Solve(_expandedTarget, _expandedMax, hat, activity, _expanded);
            Array.Copy(hasExpansion ? _expanded : _ordinary, edges, edges.Length);
        }

        private sealed class Fit
        {
            private readonly double[] _rest, _home, _bounds, _diagonal, _solution, _dual, _previousTarget;
            private readonly double[][] _seams, _rules, _correction, _targetResponse;
            private bool _cached;

            private static double[][] Matrix(int rows, int columns) =>
                Enumerable.Range(0, rows).Select(_ => new double[columns]).ToArray();

            private static double Dot(double[] a, double[] b)
            {
                double sum = 0;
                for (int i = 0; i < a.Length; i++) sum += a[i] * b[i];
                return sum;
            }

            internal Fit(double[] rest, double[] home)
            {
                _rest = rest;
                _home = home;
                int count = home.Length, dimensions = count - 2;
                _seams = Matrix(count + 1, dimensions);
                int anchor = (count + 1) / 2, variable = 0;
                for (int i = 1; i < count; i++)
                {
                    if (i != anchor) _seams[i][variable++] = 1;
                    else if (count % 2 != 0) _seams[i][variable - 1] = -1;
                }

                var widths = Matrix(count, dimensions);
                _rules = Matrix(4 * count, dimensions);
                var hessian = Matrix(dimensions, 2 * dimensions);
                for (int i = 0; i < count; i++)
                {
                    var center = _rules[4 * i];
                    var width = widths[i];
                    for (int k = 0; k < dimensions; k++)
                    {
                        center[k] = .5 * (_seams[i + 1][k] + _seams[i][k]);
                        width[k] = _seams[i + 1][k] - _seams[i][k];
                        _rules[4 * i + 1][k] = -center[k];
                        _rules[4 * i + 2][k] = width[k];
                        _rules[4 * i + 3][k] = -width[k];
                    }
                    for (int k = 0; k < dimensions; k++)
                        for (int m = 0; m < dimensions; m++)
                            hessian[k][m] += width[k] * width[m] + center[k] * center[m];
                }

                // Precompute inverse-Hessian responses once. The width terms already span the
                // free coordinates, so the reduced Hessian is positive definite.
                for (int k = 0; k < dimensions; k++) hessian[k][dimensions + k] = 1;
                for (int k = 0; k < dimensions; k++)
                {
                    double pivot = hessian[k][k];
                    for (int m = 0; m < 2 * dimensions; m++) hessian[k][m] /= pivot;
                    for (int r = 0; r < dimensions; r++)
                    {
                        if (r == k) continue;
                        double factor = hessian[r][k];
                        for (int m = 0; m < 2 * dimensions; m++) hessian[r][m] -= factor * hessian[k][m];
                    }
                }

                double[][] Responses(double[][] rows)
                {
                    var result = Matrix(rows.Length, dimensions);
                    for (int r = 0; r < rows.Length; r++)
                        for (int k = 0; k < dimensions; k++)
                            for (int m = 0; m < dimensions; m++)
                                result[r][k] += hessian[k][dimensions + m] * rows[r][m];
                    return result;
                }
                _correction = Responses(_rules);
                _targetResponse = Responses(widths);
                _bounds = new double[_rules.Length];
                _dual = new double[_rules.Length];
                _diagonal = new double[_rules.Length];
                _solution = new double[dimensions];
                _previousTarget = new double[count];
                for (int r = 0; r < _rules.Length; r++) _diagonal[r] = Dot(_rules[r], _correction[r]);
                for (int i = 0; i < count; i++)
                {
                    bool left = 2 * i + 1 < count;
                    _bounds[4 * i] = home[i] / (left ? 3 : 6);
                    _bounds[4 * i + 1] = home[i] / (left ? 6 : 3);
                }
            }

            internal void Solve(double[] target, double[] maximum, int hat, double activity, float[] edges)
            {
                bool same = _cached;
                for (int i = 0; i < target.Length; i++)
                {
                    double growth = maximum[i] - _home[i];
                    double shrink = .95 * _home[i] * (i == hat ? 1 - activity : 1);
                    same &= _previousTarget[i] == target[i] && _bounds[4 * i + 2] == growth && _bounds[4 * i + 3] == shrink;
                    _previousTarget[i] = target[i];
                    _bounds[4 * i + 2] = growth;
                    _bounds[4 * i + 3] = shrink;
                }
                if (same) return;
                _cached = true;
                Array.Clear(_solution, 0, _solution.Length);
                Array.Clear(_dual, 0, _dual.Length);
                for (int i = 0; i < target.Length; i++)
                    for (int k = 0; k < _solution.Length; k++)
                        _solution[k] += _targetResponse[i][k] * (target[i] - _home[i]);

                // Coordinate descent on the dual projects the desired layout onto the travel
                // and width limits. A uniformly scaled displacement stays feasible even if
                // a very narrow custom preset exhausts the iteration budget.
                for (int sweep = 0; sweep < 160; sweep++)
                {
                    double maxChange = 0;
                    for (int r = 0; r < _rules.Length; r++)
                    {
                        if (_diagonal[r] < 1e-12) continue;
                        double error = Dot(_rules[r], _solution) - _bounds[r];
                        double next = Math.Max(0, _dual[r] + error / _diagonal[r]);
                        double delta = next - _dual[r];
                        if (delta == 0) continue;
                        _dual[r] = next;
                        maxChange = Math.Max(maxChange, Math.Abs(delta));
                        for (int k = 0; k < _solution.Length; k++) _solution[k] -= delta * _correction[r][k];
                    }
                    if (maxChange < 1e-7) break;
                }

                double scale = 1;
                for (int r = 0; r < _rules.Length; r++)
                {
                    double displacement = Dot(_rules[r], _solution);
                    if (displacement > _bounds[r] + 1e-5)
                        scale = Math.Min(scale, _bounds[r] / displacement);
                }
                for (int i = 0; i < edges.Length; i++)
                    edges[i] = (float)((_rest[i] + scale * Dot(_seams[i], _solution)) / _home.Length);
            }
        }
    }
}
