using System;
using System.Collections.Generic;
using System.Globalization;

namespace EvoV.Diagnostics
{
    /// <summary>
    /// Snapshot of a scanned world prop/door candidate for MLO door lock configuration.
    /// </summary>
    public readonly struct DoorScanCandidate
    {
        public int ModelHash { get; }
        public float X { get; }
        public float Y { get; }
        public float Z { get; }
        public float Heading { get; }
        public float Distance { get; }
        public float Width { get; }
        public float Depth { get; }
        public float Height { get; }
        public int InteriorId { get; }
        public bool IsAimed { get; }
        public bool IsLikelyDoor { get; }

        public DoorScanCandidate(
            int modelHash,
            float x,
            float y,
            float z,
            float heading,
            float distance,
            float width,
            float depth,
            float height,
            int interiorId,
            bool isAimed)
        {
            ModelHash = modelHash;
            X = x;
            Y = y;
            Z = z;
            Heading = heading;
            Distance = distance;
            Width = width;
            Depth = depth;
            Height = height;
            InteriorId = interiorId;
            IsAimed = isAimed;
            IsLikelyDoor = DoorScanFormatter.IsLikelyDoor(width, depth, height);
        }
    }

    /// <summary>
    /// Pure C# ranking and log/toast formatting for the Dev MLO Door & Prop Scanner.
    /// </summary>
    public static class DoorScanFormatter
    {
        public const int DefaultMaxResults = 5;

        public static bool IsLikelyDoor(float width, float depth, float height)
        {
            if (float.IsNaN(width) || float.IsInfinity(width) ||
                float.IsNaN(depth) || float.IsInfinity(depth) ||
                float.IsNaN(height) || float.IsInfinity(height))
            {
                return false;
            }

            float w = Math.Abs(width);
            float d = Math.Abs(depth);
            float h = Math.Abs(height);
            float majorHoriz = Math.Max(w, d);
            float minorHoriz = Math.Min(w, d);

            // Standard GTA V doors (single leaf, double leaf, security/sliding doors):
            // tall upright slab with thin thickness.
            return h >= 1.40f && h <= 3.80f &&
                   majorHoriz >= 0.55f && majorHoriz <= 3.50f &&
                   minorHoriz <= 0.45f;
        }

        public static string FormatHashHex(int modelHash)
        {
            return string.Format(CultureInfo.InvariantCulture, "0x{0:X8}", unchecked((uint)modelHash));
        }

        public static List<DoorScanCandidate> SelectTopCandidates(
            IReadOnlyList<DoorScanCandidate> candidates,
            int maxCount = DefaultMaxResults)
        {
            var result = new List<DoorScanCandidate>();
            if (candidates == null || candidates.Count == 0 || maxCount <= 0)
            {
                return result;
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                result.Add(candidates[i]);
            }

            result.Sort(CompareCandidates);

            if (result.Count > maxCount)
            {
                result.RemoveRange(maxCount, result.Count - maxCount);
            }

            return result;
        }

        private static int CompareCandidates(DoorScanCandidate a, DoorScanCandidate b)
        {
            int aimedCmp = b.IsAimed.CompareTo(a.IsAimed);
            if (aimedCmp != 0)
            {
                return aimedCmp;
            }

            int doorCmp = b.IsLikelyDoor.CompareTo(a.IsLikelyDoor);
            if (doorCmp != 0)
            {
                return doorCmp;
            }

            int distCmp = a.Distance.CompareTo(b.Distance);
            if (distCmp != 0)
            {
                return distCmp;
            }

            return a.ModelHash.CompareTo(b.ModelHash);
        }

        public static string FormatTag(DoorScanCandidate candidate)
        {
            if (candidate.IsAimed && candidate.IsLikelyDoor)
            {
                return "[AIM|DOOR]";
            }

            if (candidate.IsAimed)
            {
                return "[AIM]";
            }

            if (candidate.IsLikelyDoor)
            {
                return "[DOOR]";
            }

            return "[PROP]";
        }

        public static List<string> FormatLogLines(
            float playerX,
            float playerY,
            float playerZ,
            int playerInteriorId,
            IReadOnlyList<DoorScanCandidate> topCandidates,
            int totalFound)
        {
            int shown = topCandidates != null ? topCandidates.Count : 0;
            var lines = new List<string>(shown * 2 + 1);

            lines.Add(string.Format(
                CultureInfo.InvariantCulture,
                "[DoorScan] Player=({0:0.0000}f, {1:0.0000}f, {2:0.0000}f) InteriorId={3} Found={4} Showing={5}",
                playerX, playerY, playerZ, playerInteriorId, totalFound, shown));

            if (topCandidates == null)
            {
                return lines;
            }

            for (int i = 0; i < topCandidates.Count; i++)
            {
                DoorScanCandidate c = topCandidates[i];
                string hex = FormatHashHex(c.ModelHash);
                string tag = FormatTag(c);

                lines.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "[DoorScan] #{0} {1} Hash={2} ({3}) Pos=({4:0.0000}f, {5:0.0000}f, {6:0.0000}f) H={7:0.0}f Dist={8:0.00}m Size={9:0.00}x{10:0.00}x{11:0.00}m Interior={12}",
                    i + 1,
                    tag,
                    c.ModelHash,
                    hex,
                    c.X, c.Y, c.Z,
                    c.Heading,
                    c.Distance,
                    c.Width, c.Depth, c.Height,
                    c.InteriorId));

                if (i == 0 || c.IsAimed || c.IsLikelyDoor)
                {
                    lines.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "[DoorScan] JSON #{0}: {{\"modelHash\": {1}, \"hashHex\": \"{2}\", \"x\": {3:0.0000}, \"y\": {4:0.0000}, \"z\": {5:0.0000}, \"heading\": {6:0.0}, \"interiorId\": {7}}}",
                        i + 1,
                        c.ModelHash,
                        hex,
                        c.X, c.Y, c.Z,
                        c.Heading,
                        c.InteriorId));
                }
            }

            return lines;
        }

        public static string FormatShortSummary(
            IReadOnlyList<DoorScanCandidate> topCandidates,
            int totalFound)
        {
            if (topCandidates == null || topCandidates.Count == 0)
            {
                return null;
            }

            DoorScanCandidate top = topCandidates[0];
            string prefix = top.IsAimed
                ? "[AIM] "
                : (top.IsLikelyDoor ? "[DOOR] " : string.Empty);
            string extra = totalFound > 1
                ? string.Format(CultureInfo.InvariantCulture, " (+{0} di log)", totalFound - 1)
                : string.Empty;

            return string.Format(
                CultureInfo.InvariantCulture,
                "{0}{1} ({2}) {3:0.0}m{4}",
                prefix,
                top.ModelHash,
                FormatHashHex(top.ModelHash),
                top.Distance,
                extra);
        }
    }
}
