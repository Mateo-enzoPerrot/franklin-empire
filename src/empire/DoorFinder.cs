using GTA.Math;
using GTA.Native;
using System;
using System.Collections.Generic;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — finds the street side of real doors near a position.
    /// A door is a thin, upright, person-sized object at street level (or a wide one for garages).
    /// Used for hideout entrances and for war points "in front of houses".
    /// The area must be loaded (player nearby).
    /// </summary>
    public static class DoorFinder
    {
        public class DoorFront
        {
            public Vector3 position;
            /// <summary>horizontal direction from the spot in front of the door towards the door</summary>
            public Vector3 toDoor;
            public bool wide;
            public float distance;
            /// <summary>the door object itself (zero for an open doorway): model and centre, to find it again once re-streamed</summary>
            public int doorModel;
            public Vector3 doorCentre;
        }

        /// <summary>
        /// true if Franklin can really stand there: on the walkable ground outside, nothing solid where his body would be,
        /// and open around (not shut in between walls). snapped is the spot on the ground to use.
        /// </summary>
        public static bool IsGoodEntrance(Vector3 p, out Vector3 snapped)
        {
            snapped = Vector3.Zero;
            Vector3 safe;
            if (!World.GetSafePositionForPed(p + new Vector3(0, 0, 0.5f), out safe, GetSafePositionFlags.NotInterior | GetSafePositionFlags.NotWater)) return false;
            if (safe.DistanceTo2D(p) > 1.6f || System.Math.Abs(safe.Z - p.Z) > 2f) return false;   // walkable ground right there

            float gz;
            if (!World.GetGroundHeight(safe + new Vector3(0, 0, 1.5f), out gz, GetGroundHeightMode.Normal)) gz = safe.Z;
            Vector3 g = new Vector3(safe.X, safe.Y, gz);
            if (Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, g.X, g.Y, g.Z) != 0) return false;

            // nothing solid where the body stands
            if (World.RaycastCapsule(g + new Vector3(0, 0, 0.4f), g + new Vector3(0, 0, 1.7f), 0.35f, IntersectFlags.Map).DidHit) return false;

            // open around: at least 4 of 8 directions free for 3 m (a closed room or a gap in a wall fails this)
            int open = 0;
            for (int a = 0; a < 360; a += 45)
            {
                double r = a * System.Math.PI / 180;
                Vector3 from = g + new Vector3(0, 0, 1f);
                Vector3 to = from + new Vector3((float)System.Math.Cos(r) * 3f, (float)System.Math.Sin(r) * 3f, 0);
                if (!World.Raycast(from, to, IntersectFlags.Map).DidHit) open++;
            }
            if (open < 4) return false;

            snapped = g;
            return true;
        }

        public static List<DoorFront> FindDoorFronts(Vector3 centre, float radius, bool allowWide, Func<Vector3, bool> accept)
        {
            var result = new List<DoorFront>();

            foreach (Prop prop in World.GetNearbyProps(centre, radius))
            {
                if (prop == null || !prop.Exists()) continue;
                var dims = prop.Model.Dimensions;
                Vector3 size = dims.Item2 - dims.Item1;
                float width = System.Math.Max(size.X, size.Y), depth = System.Math.Min(size.X, size.Y), height = size.Z;

                bool personDoor = depth < 0.45f && height >= 1.9f && height <= 3.3f && width >= 0.7f && width <= 1.9f;
                bool wideDoor = allowWide && depth < 0.6f && height >= 2.0f && height <= 5.5f && width >= 2.4f && width <= 7f;
                if (!personDoor && !wideDoor) continue;
                if (prop.UpVector.Z < 0.9f) continue;

                Vector3 doorCentre = prop.GetOffsetPosition((dims.Item1 + dims.Item2) * 0.5f);
                float ground;
                if (!World.GetGroundHeight(doorCentre + new Vector3(0, 0, 1.0f), out ground, GetGroundHeightMode.Normal)) continue;
                if (System.Math.Abs((doorCentre.Z - height / 2f) - ground) > 1.0f) continue;

                Vector3 normal = size.X < size.Y ? prop.RightVector : prop.ForwardVector;
                normal.Z = 0;
                if (normal.Length() < 0.01f) continue;
                normal.Normalize();

                foreach (float side in new[] { 1f, -1f })
                {
                    Vector3 front = doorCentre + normal * (1.3f * side);
                    float fz;
                    if (!World.GetGroundHeight(front + new Vector3(0, 0, 1.5f), out fz, GetGroundHeightMode.Normal)) continue;
                    front.Z = fz;
                    if (Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, front.X, front.Y, front.Z) != 0) continue;

                    // the open side: nothing blocks 5 m further out
                    RaycastResult outRay = World.Raycast(front + new Vector3(0, 0, 1f), front + normal * (5f * side) + new Vector3(0, 0, 1f), IntersectFlags.Map, prop);
                    if (outRay.DidHit) continue;
                    if (accept != null && !accept(front)) continue;
                    Vector3 good;
                    if (!IsGoodEntrance(front, out good)) continue; // reachable and visible, never inside a wall
                    front = good;
                    if (result.Exists(r => r.position.DistanceTo2D(front) < 3f)) continue;

                    result.Add(new DoorFront { position = front, toDoor = normal * -side, wide = wideDoor && !personDoor, distance = front.DistanceTo2D(centre),
                                               doorModel = prop.Model.Hash, doorCentre = doorCentre });
                }
            }

            result.Sort((a, b) => a.distance.CompareTo(b.distance));
            return result;
        }
    }
}
