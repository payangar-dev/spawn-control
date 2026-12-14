using System;
using System.Collections.Generic;
using System.Numerics;

namespace SpawnControl.Core
{
    /// <summary>What the game measured at a candidate position for an inside nest.</summary>
    public sealed class NestCandidate
    {
        /// <summary>The floor point under the nest's pivot.</summary>
        public Vector3 Position { get; set; }

        /// <summary>Whether the position is inside the interior (closer to an inside AI node than to an outside one).</summary>
        public bool Inside { get; set; }

        /// <summary>Whether the enemy's agent can walk from the main entrance to the position.</summary>
        public bool Reachable { get; set; }

        /// <summary>Floor height under each point of the nest's footprint (centre and corners); NaN where no floor was found.</summary>
        public IReadOnlyList<float> FloorHeights { get; set; } = Array.Empty<float>();

        /// <summary>Distance from the position to the nearest edge of the enemy's navmesh.</summary>
        public float EdgeDistance { get; set; }

        /// <summary>Whether level geometry overlaps the nest model's box above the floor.</summary>
        public bool Obstructed { get; set; }
    }

    /// <summary>Distances and tolerances of the inside nest placement.</summary>
    public sealed class NestSpotLimits
    {
        /// <summary>Radius of the circle around the nest model's footprint, from its size.</summary>
        public float Radius { get; set; }

        /// <summary>Most a footprint point's floor may differ from the centre's: more is stairs, a ramp or a ledge.</summary>
        public float MaxFloorStep { get; set; } = 0.3f;

        /// <summary>Walkable floor left around the footprint, so the nest does not fill a corridor.</summary>
        public float EdgeMargin { get; set; } = 1.5f;

        /// <summary>Gap between the footprint and a door, a doorway between tiles or a vent.</summary>
        public float DoorMargin { get; set; } = 4f;

        /// <summary>Distance from an entrance of the building (the game keeps outside nests 16 m from its spawn denial points).</summary>
        public float EntranceDistance { get; set; } = 16f;

        /// <summary>Gap between two nests' footprints.</summary>
        public float NestMargin { get; set; } = 4f;
    }

    /// <summary>
    /// Whether a candidate position can hold an inside nest: on the inside navmesh the enemy walks, reachable, on a flat
    /// floor (not stairs), with room for the model and around it, away from entrances, doors, doorways, vents and the
    /// other nests. Vent ducts are left out before this, by the navmesh areas the enemy cannot use.
    /// </summary>
    public static class NestSpotRules
    {
        /// <returns>Why the position is refused, or null when it is accepted.</returns>
        public static string? Rejection(NestCandidate candidate, NestSpotLimits limits, IReadOnlyList<Vector3> entrances,
            IReadOnlyList<Vector3> doors, IReadOnlyList<Vector3> vents, IReadOnlyList<Vector3> nests)
        {
            if (!candidate.Inside)
            {
                return "outside the building";
            }
            if (!candidate.Reachable)
            {
                return "not reachable from the main entrance";
            }
            if (!IsFlat(candidate.Position.Y, candidate.FloorHeights, limits.MaxFloorStep))
            {
                return "not on a flat floor";
            }
            if (candidate.EdgeDistance < limits.Radius + limits.EdgeMargin)
            {
                return "too little floor around it";
            }
            if (candidate.Obstructed)
            {
                return "the model does not fit";
            }
            if (Near(candidate.Position, entrances, limits.EntranceDistance))
            {
                return "near an entrance";
            }
            if (Near(candidate.Position, doors, limits.Radius + limits.DoorMargin))
            {
                return "near a door";
            }
            if (Near(candidate.Position, vents, limits.Radius + limits.DoorMargin))
            {
                return "near a vent";
            }
            if (Near(candidate.Position, nests, 2f * limits.Radius + limits.NestMargin))
            {
                return "near another nest";
            }
            return null;
        }

        /// <summary>Whether every footprint point has a floor within <paramref name="maxStep"/> of the centre's height.</summary>
        public static bool IsFlat(float centre, IReadOnlyList<float> heights, float maxStep)
        {
            if (heights.Count == 0)
            {
                return false;
            }
            foreach (var height in heights)
            {
                if (float.IsNaN(height) || Math.Abs(height - centre) > maxStep)
                {
                    return false;
                }
            }
            return true;
        }

        private static bool Near(Vector3 position, IReadOnlyList<Vector3> points, float distance)
        {
            foreach (var point in points)
            {
                if (Vector3.DistanceSquared(position, point) < distance * distance)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
