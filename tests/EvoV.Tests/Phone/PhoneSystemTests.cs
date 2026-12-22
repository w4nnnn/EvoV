using System;
using System.IO;
using EvoV.Persistence;
using EvoV.Phone;
using Xunit;

namespace EvoV.Tests.Phone
{
    public class PhoneSystemTests
    {
        [Fact]
        public void PhoneState_OpenCloseAndSlideProgress_WorkAsExpected()
        {
            var state = new PhoneState();
            Assert.False(state.IsOpen);
            Assert.Equal(0f, state.GetSlideProgress(1000), 3);

            Assert.True(state.Toggle(1000));
            Assert.True(state.IsOpen);
            Assert.Equal(PhoneScreen.Home, state.CurrentScreen);
            Assert.Equal(0f, state.GetSlideProgress(1000), 3);
            Assert.True(state.GetSlideProgress(1100) > 0.5f);
            Assert.Equal(1f, state.GetSlideProgress(1000 + PhoneState.SlideDurationMs), 3);

            Assert.False(state.Toggle(2000));
            Assert.False(state.IsOpen);
            Assert.Equal(0f, state.GetSlideProgress(2000 + PhoneState.SlideDurationMs), 3);
        }

        [Fact]
        public void PhoneState_NavigationFlow_HomeMessagesDetailAndBack_UpdatesUnreadCount()
        {
            var state = new PhoneState();
            bool shouldRing = state.PushMessage("Fixer", "Spot ikan langka aktif di Dermaga Del Perro.", "14:20", 1000, hasWaypoint: true, waypointX: -1850.5f, waypointY: -1248.2f, waypointLabel: "Del Perro Pier");
            Assert.True(shouldRing);
            Assert.Equal(1, state.UnreadCount);
            Assert.NotNull(state.GetActiveBanner(1500));

            // Opening phone clears incoming banner and lands on Home
            state.Open(1600);
            Assert.Null(state.GetActiveBanner(1600));
            Assert.Equal((int)PhoneAppId.Messages, state.HomeSelectedIndex);

            // Enter Messages inbox
            PhoneActionResult openInbox = state.Activate();
            Assert.Equal(PhoneActionKind.UiClick, openInbox.Kind);
            Assert.Equal(PhoneScreen.MessagesInbox, state.CurrentScreen);

            // Open message detail -> marks read
            PhoneActionResult openDetail = state.Activate();
            Assert.Equal(PhoneActionKind.UiClick, openDetail.Kind);
            Assert.True(openDetail.DataChanged);
            Assert.Equal(PhoneScreen.MessageDetail, state.CurrentScreen);
            Assert.Equal(0, state.UnreadCount);

            // Activate inside message detail -> sets waypoint
            PhoneActionResult wp = state.Activate();
            Assert.Equal(PhoneActionKind.SetWaypoint, wp.Kind);
            Assert.Equal(-1850.5f, wp.WaypointX, 2);
            Assert.Equal(-1248.2f, wp.WaypointY, 2);
            Assert.Equal("Del Perro Pier", wp.WaypointLabel);

            // Back -> Inbox -> Home -> Closed
            Assert.Equal(PhoneActionKind.UiClick, state.GoBack(2000).Kind);
            Assert.Equal(PhoneScreen.MessagesInbox, state.CurrentScreen);
            Assert.Equal(PhoneActionKind.UiClick, state.GoBack(2100).Kind);
            Assert.Equal(PhoneScreen.Home, state.CurrentScreen);
            Assert.Equal(PhoneActionKind.Closed, state.GoBack(2200).Kind);
            Assert.False(state.IsOpen);
        }

        [Fact]
        public void PhoneState_Settings_RespectsSilentAndAirplaneModes()
        {
            var state = new PhoneState();
            state.Open(1000);
            state.NavigateRight(); // Bank (col 1)
            state.NavigateRight(); // Settings (col 2)
            Assert.Equal((int)PhoneAppId.Settings, state.HomeSelectedIndex);
            state.Activate();
            Assert.Equal(PhoneScreen.Settings, state.CurrentScreen);

            // Row 0: Toggle Silent Mode ON
            PhoneActionResult r0 = state.Activate();
            Assert.True(r0.DataChanged);
            Assert.True(state.Settings.SilentMode);

            // Row 1: Toggle Airplane Mode ON
            state.NavigateDown();
            PhoneActionResult r1 = state.Activate();
            Assert.True(r1.DataChanged);
            Assert.True(state.Settings.AirplaneMode);

            // Row 2: Cycle Wallpaper
            state.NavigateDown();
            PhoneActionResult r2 = state.Activate();
            Assert.True(r2.DataChanged);
            Assert.Equal(PhoneWallpaperId.MidnightPink, state.Settings.Wallpaper);

            // Row 3: Cycle Notification Tone (returns preview)
            state.NavigateDown();
            PhoneActionResult r3 = state.Activate();
            Assert.True(r3.DataChanged);
            Assert.Equal(PhoneActionKind.PlayTonePreview, r3.Kind);
            Assert.Equal(PhoneToneId.ClassicBeep, r3.PreviewTone);

            // Close phone: Airplane mode suppresses both banner and sound
            state.Close(2000);
            bool sound = state.PushMessage("System", "Test airplane", "15:00", 2100);
            Assert.False(sound);
            Assert.Null(state.GetActiveBanner(2200));

            // Turn Airplane off while keeping Silent on -> shows banner, no sound
            state.Settings.AirplaneMode = false;
            bool soundSilent = state.PushMessage("System", "Test silent", "15:05", 2300);
            Assert.False(soundSilent);
            Assert.NotNull(state.GetActiveBanner(2400));
            Assert.Null(state.GetActiveBanner(2300 + PhoneState.BannerDurationMs + 1));
        }

        [Fact]
        public void PhoneState_EnforcesMessageAndTransactionCapsAndDeletion()
        {
            var state = new PhoneState();
            for (int i = 0; i < PhoneState.MaxMessages + 10; i++)
            {
                state.PushMessage("Sender", $"Msg {i}", "12:00", 1000 + i);
            }

            Assert.Equal(PhoneState.MaxMessages, state.Messages.Count);
            Assert.Equal($"Msg {PhoneState.MaxMessages + 9}", state.Messages[0].Body);

            for (int i = 0; i < PhoneState.MaxTransactions + 5; i++)
            {
                state.RecordTransaction($"Tx {i}", i % 2 == 0 ? 100 : -50, isBankAccount: false, "12:00");
            }

            Assert.Equal(PhoneState.MaxTransactions, state.Transactions.Count);

            // Delete top message from inbox
            state.Open(5000);
            state.Activate(); // MessagesInbox
            Assert.True(state.DeleteSelectedOrOpenMessage());
            Assert.Equal(PhoneState.MaxMessages - 1, state.Messages.Count);
        }

        [Fact]
        public void PhoneState_HomeGridNavigation_HandlesSingleAndMultiRowGrids()
        {
            var state = new PhoneState();
            state.Open(1000);

            // 3-column single row: Left/Right wraps across columns 0..2
            Assert.Equal(0, state.HomeSelectedIndex);
            state.NavigateLeft();
            Assert.Equal(2, state.HomeSelectedIndex);
            state.NavigateRight();
            Assert.Equal(0, state.HomeSelectedIndex);
            state.NavigateRight();
            Assert.Equal(1, state.HomeSelectedIndex);

            // Up/Down on 4-app 3-column grid ([0,1,2] and [3]): moves to row 1 col 0 (Dynasty 8) and back
            state.NavigateDown();
            Assert.Equal((int)PhoneAppId.Property, state.HomeSelectedIndex);
            state.NavigateUp();
            Assert.Equal(0, state.HomeSelectedIndex);

            // Multi-row 3-column grid (e.g. 5 apps: [0,1,2] and [3,4])
            Assert.Equal(3, PhoneState.ComputeGridMove(0, count: 5, columns: 3, dRow: 1, dCol: 0));
            Assert.Equal(4, PhoneState.ComputeGridMove(2, count: 5, columns: 3, dRow: 1, dCol: 0)); // clamped to row 1 end
            Assert.Equal(4, PhoneState.ComputeGridMove(3, count: 5, columns: 3, dRow: 0, dCol: -1)); // wrap within partial row
            Assert.Equal(3, PhoneState.ComputeGridMove(4, count: 5, columns: 3, dRow: 0, dCol: 1));  // wrap within partial row
            Assert.Equal(1, PhoneState.ComputeGridMove(4, count: 5, columns: 3, dRow: -1, dCol: 0));
        }

        [Fact]
        public void PhoneService_And_PhoneStore_PersistAndReloadRoundTrip()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "evov_phone_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var store = new PhoneStore(tempDir);
                var state = new PhoneState();
                int dirtyCalls = 0;
                int toneCalls = 0;

                var service = new PhoneService(
                    state,
                    clockProvider: () => "09:45",
                    nowMsProvider: () => 5000L,
                    onDirty: () => dirtyCalls++,
                    onPlayTone: _ => toneCalls++);

                service.PushMessage("Maze Bank", "Selamat datang di layanan mobile.", hasWaypoint: true, waypointX: 100f, waypointY: -200f, waypointLabel: "Maze ATM");
                service.RecordTransaction("Penjualan Ikan", 450, isBankAccount: false);

                Assert.Equal(2, dirtyCalls);
                Assert.Equal(1, toneCalls);

                store.Save("slot_01", state.ExportSaveData());

                PhoneSaveData loaded = store.Load("slot_01");
                var reloaded = new PhoneState();
                reloaded.LoadSaveData(loaded);

                Assert.Single(reloaded.Messages);
                Assert.Equal("Maze Bank", reloaded.Messages[0].Sender);
                Assert.True(reloaded.Messages[0].HasWaypoint);
                Assert.Equal("Maze ATM", reloaded.Messages[0].WaypointLabel);

                Assert.Single(reloaded.Transactions);
                Assert.Equal("Penjualan Ikan", reloaded.Transactions[0].Title);
                Assert.Equal(450, reloaded.Transactions[0].Delta);
                Assert.Equal("09:45", reloaded.Transactions[0].TimestampText);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        }
    }
}
