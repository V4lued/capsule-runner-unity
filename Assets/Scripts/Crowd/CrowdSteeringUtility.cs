using System.Collections.Generic;
using UnityEngine;

public static class CrowdSteeringUtility
{
    // Phyllotaxis (golden-angle) circular cluster.
    // Unit 0 sits at the centre; subsequent units spiral outward filling a disc.
    // unitSpacing controls how tightly packed the disc is — smaller = denser crowd.
    public static Vector3 GetClusterOffset(int index, float unitSpacing)
    {
        if (index == 0) return Vector3.zero;

        const float goldenAngle = 2.39996323f; // 137.5° in radians
        float radius = Mathf.Sqrt(index) * unitSpacing;
        float angle  = index * goldenAngle;

        return new Vector3(
            Mathf.Cos(angle) * radius,
            0f,
            Mathf.Sin(angle) * radius
        );
    }

    public static void BuildClosestAssignments(
        List<Vector3> unitPositions,
        List<Vector3> opponentPositions,
        List<Vector3> assignedTargets)
    {
        assignedTargets.Clear();

        if (unitPositions == null)
            return;

        for (int i = 0; i < unitPositions.Count; i++)
            assignedTargets.Add(unitPositions[i]);

        if (opponentPositions == null || opponentPositions.Count == 0 || unitPositions.Count == 0)
            return;

        bool[] opponentUsed = new bool[opponentPositions.Count];

        for (int i = 0; i < unitPositions.Count; i++)
        {
            Vector3 unitPos = unitPositions[i];
            float bestSqr = float.MaxValue;
            int bestIndex = -1;

            for (int j = 0; j < opponentPositions.Count; j++)
            {
                if (opponentUsed[j]) continue;

                float distSqr = (opponentPositions[j] - unitPos).sqrMagnitude;
                if (distSqr < bestSqr)
                {
                    bestSqr = distSqr;
                    bestIndex = j;
                }
            }

            if (bestIndex >= 0)
            {
                opponentUsed[bestIndex] = true;
                assignedTargets[i] = opponentPositions[bestIndex];
            }
        }
    }

    public static Vector3 GetDynamicCombatTarget(
        Vector3 unitPosition,
        int unitIndex,
        List<Vector3> opponentPositions,
        Vector3 fallbackPosition,
        float standoffDistance,
        float surroundRadius)
    {
        Vector3 nearest = GetNearestPosition(unitPosition, opponentPositions, fallbackPosition);
        Vector3 surroundOffset = GetSurroundOffset(unitIndex, surroundRadius);
        Vector3 desiredPoint = nearest + surroundOffset;
        Vector3 toDesired = desiredPoint - unitPosition;
        toDesired.y = 0f;

        if (toDesired.sqrMagnitude <= 0.0001f)
            return unitPosition;

        return desiredPoint - toDesired.normalized * standoffDistance;
    }

    private static Vector3 GetNearestPosition(Vector3 sample, List<Vector3> positions, Vector3 fallback)
    {
        if (positions == null || positions.Count == 0)
            return fallback;

        Vector3 nearest = fallback;
        float nearestSqr = float.MaxValue;

        for (int i = 0; i < positions.Count; i++)
        {
            float distSqr = (positions[i] - sample).sqrMagnitude;
            if (distSqr < nearestSqr)
            {
                nearestSqr = distSqr;
                nearest = positions[i];
            }
        }

        return nearest;
    }

    private static Vector3 GetSurroundOffset(int unitIndex, float radius)
    {
        if (radius <= 0f)
            return Vector3.zero;

        const float goldenAngle = 2.39996323f;
        float ringRadius = radius * (0.65f + 0.35f * Mathf.Sin(unitIndex * 0.7f));
        float angle = unitIndex * goldenAngle;

        return new Vector3(
            Mathf.Cos(angle) * ringRadius,
            0f,
            Mathf.Sin(angle) * ringRadius
        );
    }
}
