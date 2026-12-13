using System.Collections.Generic;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public class ThirdEyeSpecTests
    {
        private static ThirdEyeTargetSnapshot Snapshot(
            int handle = 7,
            bool isCop = false,
            bool isWounded = false,
            bool isSurrendered = false,
            bool isDead = false,
            bool isBeingCarried = false,
            NpcBehaviorState state = NpcBehaviorState.Idle,
            long recentRobberyUntilMs = 0,
            float distance = 1.5f)
        {
            return new ThirdEyeTargetSnapshot(
                handle,
                isCop,
                isWounded,
                isSurrendered,
                isDead,
                isBeingCarried,
                state,
                recentRobberyUntilMs,
                distance);
        }

        [Fact]
        public void DirectionFromCameraRotation_ForwardIsPlusY()
        {
            ThirdEyeSpec.DirectionFromCameraRotation(0f, 0f, out float x, out float y, out float z);
            Assert.Equal(0f, x, 4);
            Assert.Equal(1f, y, 4);
            Assert.Equal(0f, z, 4);
        }

        [Fact]
        public void DirectionFromCameraRotation_Yaw90FacesMinusX()
        {
            // GTA headings increase counterclockwise from north (+Y): 90 deg faces west (-X).
            ThirdEyeSpec.DirectionFromCameraRotation(0f, 90f, out float x, out float y, out float z);
            Assert.Equal(-1f, x, 4);
            Assert.Equal(0f, y, 4);
            Assert.Equal(0f, z, 4);
        }

        [Fact]
        public void DirectionFromCameraRotation_PitchUpFacesPlusZ()
        {
            ThirdEyeSpec.DirectionFromCameraRotation(90f, 0f, out float x, out float y, out float z);
            Assert.Equal(0f, x, 4);
            Assert.Equal(0f, y, 4);
            Assert.Equal(1f, z, 4);
        }

        [Fact]
        public void DirectionFromCameraRotation_PitchDownFacesMinusZ()
        {
            ThirdEyeSpec.DirectionFromCameraRotation(-45f, 0f, out _, out _, out float z);
            Assert.Equal(-0.7071f, z, 3);
        }

        [Fact]
        public void BuildOptions_IdleCloseNpc_OffersRampasAndAncam()
        {
            List<ThirdEyeOptionKind> options = ThirdEyeSpec.BuildOptions(
                Snapshot(distance: 1.5f), nowMs: 1000, gendongDistanceMeters: 1.8f);

            Assert.Equal(2, options.Count);
            Assert.Equal(ThirdEyeOptionKind.Extort, options[0]);
            Assert.Equal(ThirdEyeOptionKind.Threaten, options[1]);
        }

        [Fact]
        public void BuildOptions_SurrenderedNpc_OffersRampasAndGendong()
        {
            List<ThirdEyeOptionKind> options = ThirdEyeSpec.BuildOptions(
                Snapshot(state: NpcBehaviorState.Surrendered, isSurrendered: true, distance: 1.0f),
                nowMs: 1000,
                gendongDistanceMeters: 1.8f);

            Assert.Equal(2, options.Count);
            Assert.Equal(ThirdEyeOptionKind.Extort, options[0]);
            Assert.Equal(ThirdEyeOptionKind.Carry, options[1]);
        }

        [Fact]
        public void BuildOptions_ActiveRobberyLatch_HidesRampasAndAncam()
        {
            List<ThirdEyeOptionKind> options = ThirdEyeSpec.BuildOptions(
                Snapshot(recentRobberyUntilMs: 5000, distance: 1.0f),
                nowMs: 1000,
                gendongDistanceMeters: 1.8f);

            // ThreatenPed rejects latched targets, so Ancam must be hidden too.
            Assert.Empty(options);
        }

        [Fact]
        public void BuildOptions_CarryDisabled_HidesGendong()
        {
            List<ThirdEyeOptionKind> surrendered = ThirdEyeSpec.BuildOptions(
                Snapshot(state: NpcBehaviorState.Surrendered, isSurrendered: true, distance: 1.0f),
                nowMs: 1000,
                gendongDistanceMeters: 1.8f,
                isCarryEnabled: false);
            Assert.Equal(new[] { ThirdEyeOptionKind.Extort }, surrendered);

            List<ThirdEyeOptionKind> dead = ThirdEyeSpec.BuildOptions(
                Snapshot(isDead: true, distance: 1.0f),
                nowMs: 1000,
                gendongDistanceMeters: 1.8f,
                isCarryEnabled: false);
            Assert.Empty(dead);
        }

        [Fact]
        public void BuildOptions_DeadNpc_OffersOnlyGendong()
        {
            List<ThirdEyeOptionKind> options = ThirdEyeSpec.BuildOptions(
                Snapshot(isDead: true, distance: 1.0f),
                nowMs: 1000,
                gendongDistanceMeters: 1.8f);

            Assert.Equal(new[] { ThirdEyeOptionKind.Carry }, options);
        }

        [Fact]
        public void BuildOptions_WoundedNpc_OffersGendongOnly()
        {
            List<ThirdEyeOptionKind> options = ThirdEyeSpec.BuildOptions(
                Snapshot(isWounded: true, distance: 1.0f),
                nowMs: 1000,
                gendongDistanceMeters: 1.8f);

            Assert.Equal(new[] { ThirdEyeOptionKind.Carry }, options);
        }

        [Fact]
        public void BuildOptions_BeingCarried_OffersNothing()
        {
            List<ThirdEyeOptionKind> options = ThirdEyeSpec.BuildOptions(
                Snapshot(isSurrendered: true, isBeingCarried: true, distance: 1.0f),
                nowMs: 1000,
                gendongDistanceMeters: 1.8f);

            Assert.Empty(options);
        }

        [Fact]
        public void BuildOptions_Cop_OffersNothing()
        {
            List<ThirdEyeOptionKind> options = ThirdEyeSpec.BuildOptions(
                Snapshot(isCop: true, distance: 1.0f),
                nowMs: 1000,
                gendongDistanceMeters: 1.8f);

            Assert.Empty(options);
        }

        [Fact]
        public void BuildOptions_DistanceBeyondLimit_HidesRampasAndAncam()
        {
            List<ThirdEyeOptionKind> options = ThirdEyeSpec.BuildOptions(
                Snapshot(distance: 2.5f),
                nowMs: 1000,
                gendongDistanceMeters: 1.8f);

            Assert.Empty(options);
        }

        [Fact]
        public void BuildOptions_GendongDistanceBeyondLimit_HidesGendong()
        {
            List<ThirdEyeOptionKind> options = ThirdEyeSpec.BuildOptions(
                Snapshot(isDead: true, distance: 1.7f),
                nowMs: 1000,
                gendongDistanceMeters: 1.5f);

            Assert.Empty(options);
        }

        [Fact]
        public void BuildOptions_HandleZero_OffersNothing()
        {
            List<ThirdEyeOptionKind> options = ThirdEyeSpec.BuildOptions(
                Snapshot(handle: 0, distance: 1.0f),
                nowMs: 1000,
                gendongDistanceMeters: 1.8f);

            Assert.Empty(options);
        }

        [Fact]
        public void BuildOptions_NaNDistance_IsTreatedAsUnlimited()
        {
            List<ThirdEyeOptionKind> options = ThirdEyeSpec.BuildOptions(
                Snapshot(distance: float.NaN),
                nowMs: 1000,
                gendongDistanceMeters: 1.8f);

            Assert.Empty(options);
        }

        [Fact]
        public void LabelFor_MatchesSpecWording()
        {
            Assert.Equal("[Rampas]", ThirdEyeSpec.LabelFor(ThirdEyeOptionKind.Extort));
            Assert.Equal("[Ancam]", ThirdEyeSpec.LabelFor(ThirdEyeOptionKind.Threaten));
            Assert.Equal("[Gendong]", ThirdEyeSpec.LabelFor(ThirdEyeOptionKind.Carry));
        }

        [Fact]
        public void LayoutRows_EmptyOptions_ReturnsEmpty()
        {
            Assert.Empty(ThirdEyeSpec.LayoutRows(new List<ThirdEyeOptionKind>(), 1920f));
            Assert.Empty(ThirdEyeSpec.LayoutRows(null, 1920f));
        }

        [Fact]
        public void LayoutRows_CentersVerticallyAtScreenCenter()
        {
            List<ThirdEyeOptionRow> rows = ThirdEyeSpec.LayoutRows(
                new List<ThirdEyeOptionKind> { ThirdEyeOptionKind.Extort, ThirdEyeOptionKind.Threaten },
                1920f);

            Assert.Equal(2, rows.Count);
            float totalH = 2 * ThirdEyeSpec.OptionRowHeight + ThirdEyeSpec.OptionRowGap;
            float expectedStart = 540f - totalH * 0.5f;

            Assert.Equal(expectedStart, rows[0].Y, 3);
            Assert.Equal(expectedStart + ThirdEyeSpec.OptionRowHeight + ThirdEyeSpec.OptionRowGap, rows[1].Y, 3);
            Assert.Equal(1920f * 0.5f + ThirdEyeSpec.OptionListOffsetX, rows[0].X, 3);
        }

        [Fact]
        public void HitTest_ReturnsRowIndexInsideBounds()
        {
            var rows = ThirdEyeSpec.LayoutRows(
                new List<ThirdEyeOptionKind> { ThirdEyeOptionKind.Extort, ThirdEyeOptionKind.Threaten, ThirdEyeOptionKind.Carry },
                1920f);

            Assert.Equal(0, ThirdEyeSpec.HitTest(rows, rows[0].X + 10f, rows[0].Y + 10f));
            Assert.Equal(2, ThirdEyeSpec.HitTest(rows, rows[2].X + ThirdEyeSpec.OptionRowWidth - 1f, rows[2].Y + 1f));
        }

        [Fact]
        public void HitTest_OutsideRows_ReturnsMinusOne()
        {
            var rows = ThirdEyeSpec.LayoutRows(
                new List<ThirdEyeOptionKind> { ThirdEyeOptionKind.Extort },
                1920f);

            Assert.Equal(-1, ThirdEyeSpec.HitTest(rows, rows[0].X + ThirdEyeSpec.OptionRowWidth + 5f, rows[0].Y + 5f));
            Assert.Equal(-1, ThirdEyeSpec.HitTest(rows, rows[0].X + 5f, rows[0].Y + ThirdEyeSpec.OptionRowHeight + 5f));
            Assert.Equal(-1, ThirdEyeSpec.HitTest(null, 5f, 5f));
        }
    }
}
