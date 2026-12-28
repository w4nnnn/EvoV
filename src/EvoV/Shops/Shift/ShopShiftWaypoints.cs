using System;
using System.Collections.Generic;
using EvoV.Inventory;

namespace EvoV.Shops
{
    public readonly struct ShopShiftPoint
    {
        public ShopShiftPoint(float x, float y, float z, float heading)
        {
            X = x;
            Y = y;
            Z = z;
            Heading = heading;
        }

        public float X { get; }

        public float Y { get; }

        public float Z { get; }

        public float Heading { get; }
    }

    /// <summary>
    /// Pure-C# interior navigation waypoints (door entrance, shelf browse spots, and 2-slot counter queue)
    /// computed from each store's brand geometry and clerk orientation so shoppers enter from the door,
    /// browse a shelf, queue behind the active customer, and walk back out after checkout.
    /// </summary>
    public sealed class ShopShiftWaypoints
    {
        public ShopShiftWaypoints(
            ShopShiftPoint entranceSpawn,
            ShopShiftPoint doorThreshold,
            ShopShiftPoint corridorHub,
            ShopShiftPoint counterSlot,
            ShopShiftPoint queueSlot2,
            ShopShiftPoint queueSlot3,
            IReadOnlyList<ShopShiftPoint> browseSpots)
        {
            EntranceSpawn = entranceSpawn;
            DoorThreshold = doorThreshold;
            CorridorHub = corridorHub;
            CounterSlot = counterSlot;
            QueueSlot2 = queueSlot2;
            QueueSlot3 = queueSlot3;
            BrowseSpots = browseSpots ?? Array.Empty<ShopShiftPoint>();
        }

        public ShopShiftPoint EntranceSpawn { get; }

        public ShopShiftPoint DoorThreshold { get; }

        public ShopShiftPoint CorridorHub { get; }

        public ShopShiftPoint CounterSlot { get; }

        public ShopShiftPoint QueueSlot2 { get; }

        public ShopShiftPoint QueueSlot3 { get; }

        public IReadOnlyList<ShopShiftPoint> BrowseSpots { get; }

        public static ShopShiftWaypoints BuildForStore(ShopLocation store)
        {
            if (store == null)
            {
                throw new ArgumentNullException(nameof(store));
            }

            double rad = store.ClerkHeading * (Math.PI / 180.0);
            float fwdX = -(float)Math.Sin(rad);
            float fwdY = (float)Math.Cos(rad);
            float rightX = (float)Math.Cos(rad);
            float rightY = (float)Math.Sin(rad);
            float faceCounterHeading = (store.ClerkHeading + 180f) % 360f;
            float faceRightHeading = (store.ClerkHeading + 270f) % 360f;
            float faceLeftHeading = (store.ClerkHeading + 90f) % 360f;

            ShopShiftPoint Local(float fwd, float right, float heading)
            {
                return new ShopShiftPoint(
                    store.CounterX + fwdX * fwd + rightX * right,
                    store.CounterY + fwdY * fwd + rightY * right,
                    store.CounterZ,
                    heading);
            }

            ShopShiftPoint counterSlot = Local(0f, 0f, faceCounterHeading);
            ShopShiftPoint queueSlot2;
            ShopShiftPoint queueSlot3;
            ShopShiftPoint entranceSpawn;
            ShopShiftPoint doorThreshold;
            ShopShiftPoint corridorHub;
            List<ShopShiftPoint> browseSpots;

            switch (store.Brand)
            {
                case ShopBrand.Store247:
                    // 24/7 Supermarket: calibrated from live interior scans (all 9 branches share the same MLO shell).
                    // Glass entrance sits to clerk's right; all 6 verified shelf/cooler spots sit forward/left of the counter.
                    entranceSpawn = Local(3.35f, 2.60f, faceLeftHeading);
                    doorThreshold = Local(3.35f, 0.30f, faceLeftHeading);
                    corridorHub = Local(2.20f, -0.50f, faceCounterHeading);
                    queueSlot2 = Local(1.45f, -0.35f, faceCounterHeading);
                    queueSlot3 = Local(2.75f, -0.65f, faceCounterHeading);
                    browseSpots = new List<ShopShiftPoint>(6)
                    {
                        Local(2.60f, -2.50f, faceCounterHeading), // Aisle 1 (middle rack)
                        Local(5.60f, -3.95f, faceCounterHeading), // Aisle 2 (deep rack & back wall)
                        Local(6.75f, -0.60f, store.ClerkHeading), // Far front-right shelf / cooler
                        Local(0.50f, -2.50f, store.ClerkHeading), // Front rack near counter
                        Local(0.10f, -4.50f, faceLeftHeading),    // Side/back display rack
                        Local(-1.90f, -4.30f, faceCounterHeading) // Back-left cooler & coffee area
                    };
                    break;

                case ShopBrand.LtdGasoline:
                    // LTD Gasoline: calibrated from live interior scans (all 5 branches share the same MLO shell).
                    // Double glass doors sit forward-left (fwd=+4.31, right=-1.71); 9 verified racks/coolers span up to 11.4m deep.
                    entranceSpawn = Local(5.45f, -1.70f, faceCounterHeading);
                    doorThreshold = Local(3.15f, -1.70f, faceCounterHeading);
                    corridorHub = Local(2.35f, -0.35f, faceCounterHeading);
                    queueSlot2 = Local(1.45f, -0.35f, faceCounterHeading);
                    queueSlot3 = Local(2.65f, -0.80f, faceCounterHeading);
                    browseSpots = new List<ShopShiftPoint>(9)
                    {
                        Local(7.89f, -0.53f, faceLeftHeading),    // Front-left window display
                        Local(6.80f, 2.38f, store.ClerkHeading),  // Middle aisle 1
                        Local(10.22f, 1.62f, faceRightHeading),   // Deep front-left aisle
                        Local(10.38f, 4.64f, faceRightHeading),   // Back-left wall rack
                        Local(8.79f, 5.89f, faceRightHeading),    // Back-center cooler wall
                        Local(5.50f, 5.79f, faceRightHeading),    // Back-right cooler aisle
                        Local(2.61f, 2.91f, faceCounterHeading),  // Near-right rack
                        Local(3.50f, 1.12f, faceRightHeading),    // Center-front display
                        Local(1.83f, 4.45f, faceRightHeading)     // Right wall coffee/drink machine
                    };
                    break;

                case ShopBrand.RobsLiquor:
                    // Rob's Liquor: calibrated from live interior scans (all 5 branches share the same MLO shell).
                    // Single glass door sits forward-left (fwd=+5.45, right=-1.00); main open aisle runs along right=-0.8.
                    entranceSpawn = Local(6.60f, -1.00f, faceCounterHeading);
                    doorThreshold = Local(4.30f, -1.00f, faceCounterHeading);
                    corridorHub = Local(2.60f, -0.80f, faceCounterHeading);
                    queueSlot2 = Local(1.40f, -0.45f, faceCounterHeading);
                    queueSlot3 = Local(2.70f, -0.85f, faceCounterHeading);
                    browseSpots = new List<ShopShiftPoint>(5)
                    {
                        Local(0.28f, -3.10f, faceRightHeading),   // Left-side bottle rack near back
                        Local(2.79f, -3.18f, faceLeftHeading),    // Front-left wall cooler / rack
                        Local(3.45f, 1.81f, store.ClerkHeading),  // Front-right bottle wall
                        Local(1.36f, 2.30f, faceRightHeading),    // Far-right shelf / cooler
                        Local(2.13f, 1.60f, faceLeftHeading)      // Central bottle island
                    };
                    break;

                default:
                    // Ace Liquor (Sandy Shores) & fallback retail shell: calibrated from live interior scans.
                    // Double v_ilev_ml_door1 entrance sits straight ahead (fwd=+5.02); 5 verified coolers/racks span both wings.
                    entranceSpawn = Local(6.15f, -0.20f, faceCounterHeading);
                    doorThreshold = Local(3.85f, -0.20f, faceCounterHeading);
                    corridorHub = Local(2.40f, -0.20f, faceCounterHeading);
                    queueSlot2 = Local(1.45f, -0.20f, faceCounterHeading);
                    queueSlot3 = Local(2.75f, -0.30f, faceCounterHeading);
                    browseSpots = new List<ShopShiftPoint>(5)
                    {
                        Local(0.41f, 3.85f, faceRightHeading),    // Right/west wall cooler
                        Local(2.85f, 2.99f, faceRightHeading),    // Front-right cooler
                        Local(2.70f, -6.36f, faceLeftHeading),    // Far-left/east display wall
                        Local(-1.13f, -5.27f, faceCounterHeading),// Back-left bottle rack
                        Local(-0.22f, -6.15f, faceCounterHeading) // Back-left cooler wall
                    };
                    break;
            }

            return new ShopShiftWaypoints(
                entranceSpawn,
                doorThreshold,
                corridorHub,
                counterSlot,
                queueSlot2,
                queueSlot3,
                browseSpots);
        }

        /// <summary>
        /// Refines EntranceSpawn and DoorThreshold from a live pair of double glass entrance doors
        /// (midpoint + outward perpendicular normal facing away from the counter).
        /// </summary>
        public ShopShiftWaypoints WithDetectedDoubleDoor(
            float leftX,
            float leftY,
            float rightX,
            float rightY)
        {
            float midX = (leftX + rightX) * 0.5f;
            float midY = (leftY + rightY) * 0.5f;
            float toDoorX = midX - CounterSlot.X;
            float toDoorY = midY - CounterSlot.Y;
            float doorDistSq = toDoorX * toDoorX + toDoorY * toDoorY;
            if (doorDistSq < 3.0f * 3.0f || doorDistSq > 16.0f * 16.0f)
            {
                return this;
            }

            float tx = rightX - leftX;
            float ty = rightY - leftY;
            float tLen = (float)Math.Sqrt(tx * tx + ty * ty);

            float nx;
            float ny;
            float passX = midX;
            float passY = midY;
            if (tLen >= 0.25f && tLen <= 4.0f)
            {
                float ux = tx / tLen;
                float uy = ty / tLen;
                // Aim ~0.38m onto one swinging door leaf instead of the center seam/mullion
                // so shoppers push one door open cleanly without getting wedged between both leaves.
                float leafOffset = Math.Min(0.38f, tLen * 0.28f);
                passX = midX + ux * leafOffset;
                passY = midY + uy * leafOffset;

                nx = -uy;
                ny = ux;
                if (nx * toDoorX + ny * toDoorY < 0f)
                {
                    nx = -nx;
                    ny = -ny;
                }
            }
            else
            {
                float dLen = (float)Math.Sqrt(doorDistSq);
                nx = toDoorX / dLen;
                ny = toDoorY / dLen;
            }

            float inwardHeading = HeadingFromDirection(-nx, -ny);
            var entrance = new ShopShiftPoint(passX + nx * 1.15f, passY + ny * 1.15f, CounterSlot.Z, inwardHeading);
            var threshold = new ShopShiftPoint(passX - nx * 1.15f, passY - ny * 1.15f, CounterSlot.Z, inwardHeading);
            return new ShopShiftWaypoints(entrance, threshold, CorridorHub, CounterSlot, QueueSlot2, QueueSlot3, BrowseSpots);
        }

        /// <summary>
        /// Refines EntranceSpawn and DoorThreshold from a single live entrance door prop.
        /// </summary>
        public ShopShiftWaypoints WithDetectedSingleDoor(float doorX, float doorY)
        {
            float toDoorX = doorX - CounterSlot.X;
            float toDoorY = doorY - CounterSlot.Y;
            float doorDistSq = toDoorX * toDoorX + toDoorY * toDoorY;
            if (doorDistSq < 3.0f * 3.0f || doorDistSq > 16.0f * 16.0f)
            {
                return this;
            }

            float dLen = (float)Math.Sqrt(doorDistSq);
            float nx = toDoorX / dLen;
            float ny = toDoorY / dLen;
            float inwardHeading = HeadingFromDirection(-nx, -ny);
            var entrance = new ShopShiftPoint(doorX + nx * 1.15f, doorY + ny * 1.15f, CounterSlot.Z, inwardHeading);
            var threshold = new ShopShiftPoint(doorX - nx * 1.15f, doorY - ny * 1.15f, CounterSlot.Z, inwardHeading);
            return new ShopShiftWaypoints(entrance, threshold, CorridorHub, CounterSlot, QueueSlot2, QueueSlot3, BrowseSpots);
        }

        /// <summary>
        /// Plans a sequence of unique browse spot indices matching the number of distinct item types
        /// in a shopper's basket (e.g. 2x Snack + 1x Water = 2 distinct items -> 2 distinct racks),
        /// prioritizing spots not currently occupied by another shopper and avoiding repeating the
        /// immediately previous shopper's starting rack when possible.
        /// </summary>
        public static List<int> SelectBrowseRouteIndices(
            int distinctItemCount,
            int spotCount,
            int avoidStartIndex,
            IReadOnlyCollection<int> occupiedIndices,
            Random rng)
        {
            var route = new List<int>();
            if (spotCount <= 0)
            {
                return route;
            }

            int targetCount = Math.Max(1, Math.Min(distinctItemCount, spotCount));
            var occupied = occupiedIndices != null
                ? new HashSet<int>(occupiedIndices)
                : new HashSet<int>();

            var preferred = new List<int>(spotCount);
            var secondary = new List<int>(spotCount);
            var fallback = new List<int>(spotCount);

            for (int i = 0; i < spotCount; i++)
            {
                bool isOccupied = occupied.Contains(i);
                bool isAvoided = i == avoidStartIndex;
                if (!isOccupied && !isAvoided)
                {
                    preferred.Add(i);
                }
                else if (!isOccupied)
                {
                    secondary.Add(i);
                }
                else
                {
                    fallback.Add(i);
                }
            }

            ShuffleIndices(preferred, rng);
            ShuffleIndices(secondary, rng);
            ShuffleIndices(fallback, rng);

            void AppendFrom(List<int> bucket)
            {
                for (int i = 0; i < bucket.Count && route.Count < targetCount; i++)
                {
                    route.Add(bucket[i]);
                }
            }

            AppendFrom(preferred);
            AppendFrom(secondary);
            AppendFrom(fallback);
            return route;
        }

        private static void ShuffleIndices(List<int> list, Random rng)
        {
            if (rng == null || list.Count <= 1)
            {
                return;
            }

            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                int tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }

        private static float HeadingFromDirection(float dx, float dy)
        {
            float deg = (float)(Math.Atan2(-dx, dy) * (180.0 / Math.PI));
            deg %= 360f;
            return deg < 0f ? deg + 360f : deg;
        }
    }

}
