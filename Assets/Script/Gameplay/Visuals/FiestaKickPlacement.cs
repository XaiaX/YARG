using UnityEngine;

namespace YARG.Gameplay.Visuals
{
    internal static class FiestaKickPlacement
    {
        internal static bool FindFlamGap(int laneCount, float[] boundaries, float highwayWidth, bool lefty,
            int occupiedHandMask, bool hasPedal, float pedalLeft, float pedalRight,
            out float gapLeft, out float gapRight)
        {
            if (laneCount > 0 && occupiedHandMask == 0 && !hasPedal)
            {
                gapRight = highwayWidth / 6f;
                gapLeft = -gapRight;
                return true;
            }

            // Iterate in logical order so mirrored layouts also mirror a center tie.
            float bestLeft = 0, bestRight = 0, bestDistance = float.PositiveInfinity;
            int bestRank = int.MaxValue;
            for (int logical = 0; logical < laneCount; logical++)
            {
                int column = lefty ? laneCount - 1 - logical : logical;
                float left = Edge(column, laneCount, boundaries, highwayWidth);
                float right = Edge(column + 1, laneCount, boundaries, highwayWidth);
                bool occupied = (occupiedHandMask & (1 << column)) != 0;
                // Moving staggered feet can end within a fret. Prefer a full exposed fret,
                // using a partial one only when no entire fret is available.
                if (hasPedal && pedalRight > left + .00001f && pedalLeft < right - .00001f)
                {
                    Consider(left, Mathf.Min(right, pedalLeft), 2);
                    Consider(Mathf.Max(left, pedalRight), right, 2);
                }
                else Consider(left, right, occupied ? 1 : 0);
            }
            float inset = (bestRight - bestLeft) * .25f;
            gapLeft = bestLeft + inset;
            gapRight = bestRight - inset;
            return bestRank != int.MaxValue;

            void Consider(float left, float right, int rank)
            {
                if (right <= left + .00001f) return;
                float distance = Mathf.Abs((left + right) * .5f);
                if (rank > bestRank || (rank == bestRank && distance >= bestDistance - .00001f)) return;
                bestRank = rank;
                bestDistance = distance;
                bestLeft = left;
                bestRight = right;
            }
        }

        internal static float Edge(int index, int laneCount, float[] boundaries, float highwayWidth) =>
            ((boundaries == null ? (float)index / laneCount : boundaries[index]) - .5f) * highwayWidth;
    }
}
