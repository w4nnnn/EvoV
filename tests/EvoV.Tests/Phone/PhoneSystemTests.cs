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
            state.NavigateLeft(); // Settings (dock col 3)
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
                state.PushMessage($"Sender {i}", $"Msg {i}", "12:00", 1000 + i);
            }

            Assert.Equal(PhoneState.MaxMessages, state.Messages.Count);
            Assert.Equal($"Msg {PhoneState.MaxMessages + 9}", state.Messages[0].Body);

            for (int i = 0; i < PhoneState.MaxTransactions + 5; i++)
            {
                state.RecordTransaction($"Tx {i}", i % 2 == 0 ? 100 : -50, isBankAccount: true, "12:00");
            }

            // Non-bank (cash) transactions are excluded from Maze Bank history.
            state.RecordTransaction("Cash Ignored", 500, isBankAccount: false, "12:05");

            Assert.Equal(PhoneState.MaxTransactions, state.Transactions.Count);
            Assert.All(state.Transactions, tx => Assert.True(tx.IsBankAccount));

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

            // Bottom 4-icon iOS dock: [Messages, Contacts, Bank, Settings]
            Assert.Equal((int)PhoneAppId.Messages, state.HomeSelectedIndex);
            state.NavigateLeft();
            Assert.Equal((int)PhoneAppId.Settings, state.HomeSelectedIndex);
            state.NavigateRight();
            Assert.Equal((int)PhoneAppId.Messages, state.HomeSelectedIndex);
            state.NavigateRight();
            Assert.Equal((int)PhoneAppId.Contacts, state.HomeSelectedIndex);

            // Up/Down toggles between bottom dock (col 1 = Contacts) and top 3-app row (col 1 = RetailPortal)
            state.NavigateUp();
            Assert.Equal((int)PhoneAppId.RetailPortal, state.HomeSelectedIndex);
            state.NavigateLeft();
            Assert.Equal((int)PhoneAppId.Property, state.HomeSelectedIndex);
            state.NavigateDown();
            Assert.Equal((int)PhoneAppId.Messages, state.HomeSelectedIndex);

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
                service.RecordTransaction("Setor ATM Maze Bank", 450, isBankAccount: true);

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
                Assert.Equal("Setor ATM Maze Bank", reloaded.Transactions[0].Title);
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

        [Fact]
        public void PhoneState_GetOrderedProperties_PlacesOwnedAndRentedFirst()
        {
            var raw = EvoV.Interiors.InteriorCatalog.GetManagedProperties();
            Assert.True(raw.Count >= 3);

            string ownedId = raw[raw.Count - 1].Id;
            string rentedId = raw[raw.Count - 2].Id;

            var state = new PhoneState
            {
                PropertyStatusResolver = id =>
                {
                    if (id == ownedId)
                    {
                        return EvoV.Interiors.PropertyAccessStatus.Owned;
                    }

                    if (id == rentedId)
                    {
                        return EvoV.Interiors.PropertyAccessStatus.Rented;
                    }

                    return EvoV.Interiors.PropertyAccessStatus.Locked;
                }
            };

            var ordered = state.GetOrderedProperties();
            Assert.Equal(raw.Count, ordered.Count);
            Assert.Equal(ownedId, ordered[0].Id);
            Assert.Equal(rentedId, ordered[1].Id);

            // Navigating to Dynasty 8 and activating index 0 opens the owned property at the top.
            state.Open(1000);
            state.NavigateDown(); // Dynasty 8
            state.Activate();     // PropertyList
            state.Activate();     // PropertyDetail on index 0
            Assert.Equal(PhoneScreen.PropertyDetail, state.CurrentScreen);
            Assert.Equal(ownedId, state.OpenPropertyId);

            // Owned property only exposes the GPS waypoint action (no dead rent/buy buttons).
            var ownedActions = state.GetAvailablePropertyDetailActions();
            Assert.Single(ownedActions);
            Assert.Equal(PhoneActionKind.PropertyViewOrWaypoint, ownedActions[0]);
        }

        [Fact]
        public void PhoneState_ContactsApp_UpsertCallDeleteAndPersistRoundTrip()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "evov_phone_contacts_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var store = new PhoneStore(tempDir);
                var state = new PhoneState();
                var service = new PhoneService(state, () => "10:30", () => 1000L, null, null);

                var contact = new PhoneNpcContact
                {
                    Id = "npc_01",
                    Name = "Raka",
                    Occupation = "Mekanik Bengkel",
                    PhoneNumber = "555-0142",
                    ModelHash = 0x123456u,
                    TrustScore = 45,
                    Mood = 1,
                    MemorySummary = "Pemain memberi kopi",
                    InventorySnapshot = "water:2,coffee:1"
                };

                service.UpsertNpcContact(contact);
                Assert.Single(state.Contacts);
                Assert.NotNull(service.FindNpcContact("npc_01"));

                // Open Contacts app (dock col 1 -> index 4) and call the contact
                state.Open(1000);
                state.NavigateRight(); // Contacts (dock col 1)
                Assert.Equal((int)PhoneAppId.Contacts, state.HomeSelectedIndex);

                state.Activate();
                Assert.Equal(PhoneScreen.ContactsList, state.CurrentScreen);

                // First Enter opens ContactDetail instead of calling immediately
                PhoneActionResult detailResult = state.Activate();
                Assert.Equal(PhoneActionKind.UiClick, detailResult.Kind);
                Assert.Equal(PhoneScreen.ContactDetail, state.CurrentScreen);
                Assert.Equal(0, state.ContactDetailActionIndex);

                // Right switches to Pesan (index 1) -> Enter opens SmsCompose -> Back returns to ContactDetail
                state.NavigateRight();
                Assert.Equal(1, state.ContactDetailActionIndex);
                PhoneActionResult smsResult = state.Activate();
                Assert.Equal(PhoneActionKind.StartSmsCompose, smsResult.Kind);
                Assert.Equal(PhoneScreen.SmsCompose, state.CurrentScreen);
                state.GoBack(1200);
                Assert.Equal(PhoneScreen.ContactDetail, state.CurrentScreen);

                // Left returns to Telepon (index 0) -> Enter calls the contact
                state.NavigateLeft();
                Assert.Equal(0, state.ContactDetailActionIndex);
                PhoneActionResult callResult = state.Activate();
                Assert.Equal(PhoneActionKind.CallNpcContact, callResult.Kind);
                Assert.Equal("npc_01", callResult.ContactId);

                // Save and reload contacts round-trip
                store.Save("slot_01", state.ExportSaveData());
                var reloaded = new PhoneState();
                reloaded.LoadSaveData(store.Load("slot_01"));

                Assert.Single(reloaded.Contacts);
                Assert.Equal("Raka", reloaded.Contacts[0].Name);
                Assert.Equal("Pemain memberi kopi", reloaded.Contacts[0].MemorySummary);
                Assert.Equal("water:2,coffee:1", reloaded.Contacts[0].InventorySnapshot);
                Assert.Equal(45, reloaded.Contacts[0].TrustScore);

                // Remove contact from ContactsList (dock col 1)
                reloaded.Open(2000);
                reloaded.NavigateRight();
                reloaded.Activate();
                Assert.True(reloaded.RemoveSelectedContact());
                Assert.Empty(reloaded.Contacts);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        }

        [Fact]
        public void PhoneState_ActiveCallFlow_RingConnectActionsChatAndHangup()
        {
            var state = new PhoneState();
            var contact = new PhoneNpcContact
            {
                Id = "npc_call_1",
                Name = "Budi",
                Occupation = "Sopir Taksi",
                PhoneNumber = "555-0199",
                TrustScore = 35
            };
            state.UpsertContact(contact);
            state.Open(1000);

            Assert.True(state.StartCall("npc_call_1", 1000));
            Assert.Equal(PhoneScreen.ActiveCall, state.CurrentScreen);
            Assert.Equal(PhoneCallPhase.Ringing, state.ActiveCallPhase);

            state.SetCallConnected(3200, "Halo, Budi di sini!");
            Assert.Equal(PhoneCallPhase.Connected, state.ActiveCallPhase);
            Assert.Equal("Halo, Budi di sini!", state.ActiveCallLastNpcLine);
            Assert.Equal(0, state.ActiveCallActionIndex);

            // Action 0: Meet
            PhoneActionResult meet = state.Activate();
            Assert.Equal(PhoneActionKind.CallActionMeet, meet.Kind);
            Assert.Equal("npc_call_1", meet.ContactId);
            state.MarkCallMeetRequested("Oke saya jalan ke situ!");
            Assert.True(state.ActiveCallMeetRequested);

            // Action 1: Chat typing
            state.NavigateDown();
            Assert.Equal(1, state.ActiveCallActionIndex);
            PhoneActionResult chat = state.Activate();
            Assert.Equal(PhoneActionKind.CallActionChat, chat.Kind);
            Assert.True(state.IsTypingInput);

            state.AppendInputChar('H');
            state.AppendInputChar('i');
            state.AppendInputChar('!');
            state.BackspaceInput();
            Assert.Equal("Hi", state.InputBuffer);
            Assert.Equal("Hi", state.CompleteTypingAndTakeText());
            Assert.False(state.IsTypingInput);

            // Action 2: Hangup returns to ContactsList
            state.NavigateDown();
            Assert.Equal(2, state.ActiveCallActionIndex);
            PhoneActionResult hangup = state.Activate();
            Assert.Equal(PhoneActionKind.CallActionHangup, hangup.Kind);
            Assert.Equal(PhoneScreen.ContactsList, state.CurrentScreen);
            Assert.Equal(PhoneCallPhase.Idle, state.ActiveCallPhase);
        }

        [Fact]
        public void PhoneState_EvaluateCallAnswer_RespectsTrustMoodAndLateNight()
        {
            Assert.False(PhoneState.EvaluateCallAnswer(trustScore: -25, mood: 0, hourOfDay: 14, roll0To99: 99, out string lowTrustReason));
            Assert.False(string.IsNullOrWhiteSpace(lowTrustReason));

            Assert.False(PhoneState.EvaluateCallAnswer(trustScore: 15, mood: 0, hourOfDay: 2, roll0To99: 20, out string lateReason));
            Assert.Contains("larut malam", lateReason, StringComparison.OrdinalIgnoreCase);

            Assert.True(PhoneState.EvaluateCallAnswer(trustScore: 55, mood: 1, hourOfDay: 2, roll0To99: 20, out string okLate));
            Assert.Equal(string.Empty, okLate);

            Assert.True(PhoneState.EvaluateCallAnswer(trustScore: 25, mood: 0, hourOfDay: 15, roll0To99: 50, out string okDay));
            Assert.Equal(string.Empty, okDay);
        }

        [Fact]
        public void PhoneState_TwoWaySmsComposeAndReply_LinksContactIdAndSuppressesOutgoingNotification()
        {
            var state = new PhoneState();
            state.UpsertContact(new PhoneNpcContact
            {
                Id = "npc_sms_1",
                Name = "Sari",
                Occupation = "Barista",
                PhoneNumber = "555-0188",
                TrustScore = 40
            });

            // Incoming SMS with ContactId
            bool incomingSound = state.PushMessage("Sari", "Lagi di mana?", "11:00", 1000, contactId: "npc_sms_1");
            Assert.True(incomingSound);
            Assert.Equal(1, state.UnreadCount);

            // Open Messages -> MessageDetail immediately activates inline reply for contact threads
            state.Open(1500);
            state.Activate(); // MessagesInbox
            state.Activate(); // MessageDetail
            Assert.Equal(PhoneScreen.MessageDetail, state.CurrentScreen);
            Assert.True(state.IsTypingInput);
            Assert.Equal("npc_sms_1", state.SmsComposeContactId);

            state.AppendInputChar('O');
            state.AppendInputChar('k');
            string typed = state.CompleteTypingAndTakeText();
            Assert.Equal("Ok", typed);
            Assert.Equal(PhoneScreen.MessageDetail, state.CurrentScreen);
            Assert.True(state.IsTypingInput);
            Assert.Equal(string.Empty, state.InputBuffer);

            // Outgoing SMS suppresses notification & starts as read
            bool outSound = state.PushMessage("Kamu -> Sari", typed, "11:01", 1600, contactId: "npc_sms_1", suppressNotification: true);
            Assert.False(outSound);
            Assert.Equal(0, state.UnreadCount);
            Assert.Equal("npc_sms_1", state.Messages[0].ContactId);
            Assert.NotNull(state.FindContactForMessage(state.Messages[0]));

            // ESC clears draft first, then returns to MessagesInbox
            state.AppendInputChar('X');
            state.CancelTyping();
            Assert.Equal(PhoneScreen.MessageDetail, state.CurrentScreen);
            Assert.Equal(string.Empty, state.InputBuffer);
            Assert.True(state.IsTypingInput);

            state.CancelTyping();
            Assert.Equal(PhoneScreen.MessagesInbox, state.CurrentScreen);
            Assert.False(state.IsTypingInput);
        }

        [Fact]
        public void NpcInteractionEngine_GenerateSpontaneousContactSms_ReturnsContextualNonEmptyMessage()
        {
            string rainMsg = EvoV.AI.NpcInteractionEngine.GenerateSpontaneousContactSms(
                "Raka", "Mekanik", "Vinewood", "RAIN", 14, 45, "Bantu dorong mobil", 10);
            Assert.Contains("Hujan", rainMsg, StringComparison.OrdinalIgnoreCase);

            string nightMsg = EvoV.AI.NpcInteractionEngine.GenerateSpontaneousContactSms(
                "Raka", "Mekanik", "Del Perro", "CLEAR", 23, 60, string.Empty, 50);
            Assert.False(string.IsNullOrWhiteSpace(nightMsg));
        }

        [Fact]
        public void HasUnreadMessageFromContact_TracksUnreadPerContact()
        {
            var state = new PhoneState();
            Assert.False(state.HasUnreadMessageFromContact("npc_budi"));

            state.PushMessage("Budi", "Halo, lagi dimana?", "12:00", 1000L, contactId: "npc_budi");
            Assert.True(state.HasUnreadMessageFromContact("npc_budi"));
            Assert.False(state.HasUnreadMessageFromContact("npc_siti"));

            // Outgoing message from player is marked read or doesn't affect other contacts
            state.Messages[0].IsRead = true;
            Assert.False(state.HasUnreadMessageFromContact("npc_budi"));
        }

        [Fact]
        public void PhoneState_MessageThreads_GroupsIncomingAndOutgoingWithoutDuplicates()
        {
            var state = new PhoneState();
            state.UpsertContact(new PhoneNpcContact
            {
                Id = "npc_sari",
                Name = "Sari",
                PhoneNumber = "555-0188"
            });
            state.UpsertContact(new PhoneNpcContact
            {
                Id = "npc_gita",
                Name = "Gita",
                PhoneNumber = "555-7777"
            });

            state.PushMessage("Kamu -> Sari", "mau ketemuan gak?", "19:50", 1000, contactId: "npc_sari", suppressNotification: true);
            state.PushMessage("Sari", "Tentu sayang, aku lagi di Rockford Hills...", "19:53", 1100, contactId: "npc_sari");
            state.PushMessage("Kamu -> Sari", "oke aku tunggu ya", "19:57", 1200, contactId: "npc_sari", suppressNotification: true);
            state.PushMessage("Sari", "Iya sayang, jangan lama-lama ya", "19:59", 1300, contactId: "npc_sari");
            state.PushMessage("Gita", "Nomor saya 555-7777 sudah tersimpan.", "15:55", 1400, contactId: "npc_gita");

            var threads = state.GetMessageThreads();
            Assert.Equal(2, threads.Count);
            Assert.Equal("Gita", threads[0].DisplayName);
            Assert.Equal("G", threads[0].Initials);
            Assert.Equal(1, threads[0].UnreadCount);
            Assert.Equal(1, threads[0].MessageCount);

            Assert.Equal("Sari", threads[1].DisplayName);
            Assert.Equal("S", threads[1].Initials);
            Assert.Equal(2, threads[1].UnreadCount);
            Assert.Equal(4, threads[1].MessageCount);
            Assert.Equal("Iya sayang, jangan lama-lama ya", threads[1].LatestMessage.Body);

            // Opening Sari's thread marks ALL messages in Sari's thread as read, leaving only Gita unread
            state.Open(2000);
            state.Activate(); // MessagesInbox
            state.NavigateDown(); // Select Sari (index 1)
            PhoneActionResult openSari = state.Activate();
            Assert.Equal(PhoneActionKind.UiClick, openSari.Kind);
            Assert.True(openSari.DataChanged);
            Assert.Equal(PhoneScreen.MessageDetail, state.CurrentScreen);
            Assert.Equal(1, state.UnreadCount);
            Assert.False(state.HasUnreadMessageFromContact("npc_sari"));
            Assert.True(state.HasUnreadMessageFromContact("npc_gita"));
        }

        [Fact]
        public void PhoneState_MessageThreads_DeletesEntireConversationAndFindsThreadWaypoint()
        {
            var state = new PhoneState();
            state.PushMessage("Mr. Clean", "Datang ke titik temu.", "10:00", 1000, hasWaypoint: true, waypointX: 120f, waypointY: -45f, waypointLabel: "Gudang Utara");
            state.PushMessage("Kamu -> Mr. Clean", "Siap otw", "10:02", 1100, suppressNotification: true);
            state.PushMessage("Maze Bank", "Saldo masuk $500", "10:05", 1200);

            var threads = state.GetMessageThreads();
            Assert.Equal(2, threads.Count);
            Assert.Equal("Maze Bank", threads[0].DisplayName);
            Assert.Equal("MB", threads[0].Initials);
            Assert.Equal("Mr. Clean", threads[1].DisplayName);
            Assert.Equal("MC", threads[1].Initials);
            Assert.True(threads[1].HasWaypoint);

            // Open Mr. Clean thread -> even though latest message is outgoing without waypoint, Activate triggers thread waypoint
            state.Open(2000);
            state.Activate(); // MessagesInbox
            state.NavigateDown(); // Mr. Clean
            state.Activate(); // MessageDetail
            PhoneActionResult wp = state.Activate();
            Assert.Equal(PhoneActionKind.SetWaypoint, wp.Kind);
            Assert.Equal("Gudang Utara", wp.WaypointLabel);

            // Back to inbox and delete Mr. Clean thread -> removes both messages, keeps Maze Bank
            state.GoBack(2100);
            Assert.True(state.DeleteSelectedOrOpenMessage());
            Assert.Single(state.Messages);
            Assert.Equal("Maze Bank", state.Messages[0].Sender);
        }
    }
}
