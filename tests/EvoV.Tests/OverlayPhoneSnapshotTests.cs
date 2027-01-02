using System;
using System.IO;
using System.Text.Json;
using EvoV.Gangs;
using EvoV.Interiors;
using EvoV.Overlay;
using EvoV.Persistence;
using EvoV.Phone;
using EvoV.Shops;
using Xunit;

namespace EvoV.Tests
{
    public sealed class OverlayPhoneSnapshotTests
    {
        [Fact]
        public void BuildHiddenJson_ProducesValidPayload()
        {
            string json = OverlayPhoneSnapshot.BuildHiddenJson(true);
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            Assert.Equal("phone_state", root.GetProperty("type").GetString());
            Assert.True(root.GetProperty("sandbox").GetBoolean());
            Assert.False(root.GetProperty("visible").GetBoolean());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("banner").ValueKind);
        }

        [Fact]
        public void IsStage1Screen_MatchesExpectedScreens()
        {
            Assert.True(OverlayPhoneSnapshot.IsStage1Screen(PhoneScreen.Home));
            Assert.True(OverlayPhoneSnapshot.IsStage1Screen(PhoneScreen.MessagesInbox));
            Assert.True(OverlayPhoneSnapshot.IsStage1Screen(PhoneScreen.MessageDetail));
            Assert.True(OverlayPhoneSnapshot.IsStage1Screen(PhoneScreen.SmsCompose));
            Assert.True(OverlayPhoneSnapshot.IsStage1Screen(PhoneScreen.Bank));
            Assert.True(OverlayPhoneSnapshot.IsStage1Screen(PhoneScreen.Settings));

            Assert.False(OverlayPhoneSnapshot.IsStage1Screen(PhoneScreen.ContactsList));
            Assert.False(OverlayPhoneSnapshot.IsStage1Screen(PhoneScreen.ActiveCall));
            Assert.False(OverlayPhoneSnapshot.IsStage1Screen(PhoneScreen.PropertyList));
            Assert.False(OverlayPhoneSnapshot.IsStage1Screen(PhoneScreen.GangsHub));
        }

        [Fact]
        public void BuildJson_SerializesHomeAndIncomingBanner()
        {
            var state = new PhoneState();
            state.PushMessage("Maze Bank", "Saldo masuk \"$2,500\" ke rekening.", "09:15", 1000);

            string bannerJson = OverlayPhoneSnapshot.BuildJson(true, state, 1200, "09:15", "Senin", 12500, 450);
            using (JsonDocument doc = JsonDocument.Parse(bannerJson))
            {
                JsonElement root = doc.RootElement;
                Assert.False(root.GetProperty("visible").GetBoolean());
                Assert.Equal("Maze Bank", root.GetProperty("banner").GetProperty("sender").GetString());
                Assert.Contains("\"$2,500\"", root.GetProperty("banner").GetProperty("preview").GetString());
            }

            state.Open(1500);
            string homeJson = OverlayPhoneSnapshot.BuildJson(true, state, 1500, "09:15", "Senin", 12500, 450);
            using (JsonDocument doc = JsonDocument.Parse(homeJson))
            {
                JsonElement root = doc.RootElement;
                Assert.True(root.GetProperty("visible").GetBoolean());
                Assert.Equal("home", root.GetProperty("screen").GetString());
                Assert.Equal(12500, root.GetProperty("bankBalance").GetInt32());
                Assert.Equal(450, root.GetProperty("cashBalance").GetInt32());
                Assert.Equal(1, root.GetProperty("home").GetProperty("badges").GetProperty("messages").GetInt32());
            }
        }

        [Fact]
        public void BuildJson_SerializesInboxDetailBankAndSettings()
        {
            var state = new PhoneState();
            state.PushMessage("Budi", "Ketemu di dermaga.", "14:20", 1000, hasWaypoint: true, waypointX: 10f, waypointY: 20f, waypointLabel: "Del Perro Pier");
            state.RecordTransaction("Gaji Kasir", 850, true, "14:00");
            state.Open(2000);

            // Open MessagesInbox (index 0)
            state.Activate();
            string inboxJson = OverlayPhoneSnapshot.BuildJson(true, state, 2100, "14:22", "Selasa", 5000, 300);
            using (JsonDocument doc = JsonDocument.Parse(inboxJson))
            {
                JsonElement inbox = doc.RootElement.GetProperty("inbox");
                Assert.Equal(1, inbox.GetProperty("totalCount").GetInt32());
                Assert.Equal("Budi", inbox.GetProperty("threads")[0].GetProperty("displayName").GetString());
                Assert.True(inbox.GetProperty("threads")[0].GetProperty("hasWaypoint").GetBoolean());
            }

            // Open MessageDetail
            state.Activate();
            string detailJson = OverlayPhoneSnapshot.BuildJson(true, state, 2200, "14:22", "Selasa", 5000, 300);
            using (JsonDocument doc = JsonDocument.Parse(detailJson))
            {
                JsonElement detail = doc.RootElement.GetProperty("detail");
                Assert.True(detail.GetProperty("found").GetBoolean());
                Assert.True(detail.GetProperty("hasWaypoint").GetBoolean());
                Assert.Equal("Del Perro Pier", detail.GetProperty("waypointLabel").GetString());
                Assert.Equal(1, detail.GetProperty("messages").GetArrayLength());
            }

            // Navigate back to Home -> Bank (dock col 2)
            state.GoBack(2300);
            state.GoBack(2300);
            state.NavigateRight();
            state.NavigateRight();
            state.Activate();
            string bankJson = OverlayPhoneSnapshot.BuildJson(true, state, 2400, "14:22", "Selasa", 5000, 300);
            using (JsonDocument doc = JsonDocument.Parse(bankJson))
            {
                JsonElement bank = doc.RootElement.GetProperty("bank");
                Assert.Equal(1, bank.GetProperty("totalCount").GetInt32());
                Assert.Equal("Gaji Kasir", bank.GetProperty("transactions")[0].GetProperty("title").GetString());
                Assert.Equal(850, bank.GetProperty("transactions")[0].GetProperty("delta").GetInt32());
            }

            // Navigate back to Home -> Settings (index 2)
            state.GoBack(2500);
            state.NavigateRight();
            state.Activate();
            string settingsJson = OverlayPhoneSnapshot.BuildJson(true, state, 2600, "14:22", "Selasa", 5000, 300);
            using (JsonDocument doc = JsonDocument.Parse(settingsJson))
            {
                JsonElement settings = doc.RootElement.GetProperty("settings");
                Assert.Equal("Matcha Noir", settings.GetProperty("wallpaperName").GetString());
                Assert.Equal("Soft Chime", settings.GetProperty("toneName").GetString());
            }
        }

        [Fact]
        public void IsOverlaySupportedScreen_CoversAllTwelvePhoneScreens()
        {
            Assert.True(OverlayPhoneSnapshot.IsOverlaySupportedScreen(PhoneScreen.Home));
            Assert.True(OverlayPhoneSnapshot.IsOverlaySupportedScreen(PhoneScreen.MessagesInbox));
            Assert.True(OverlayPhoneSnapshot.IsOverlaySupportedScreen(PhoneScreen.MessageDetail));
            Assert.True(OverlayPhoneSnapshot.IsOverlaySupportedScreen(PhoneScreen.SmsCompose));
            Assert.True(OverlayPhoneSnapshot.IsOverlaySupportedScreen(PhoneScreen.Bank));
            Assert.True(OverlayPhoneSnapshot.IsOverlaySupportedScreen(PhoneScreen.Settings));
            Assert.True(OverlayPhoneSnapshot.IsOverlaySupportedScreen(PhoneScreen.ContactsList));
            Assert.True(OverlayPhoneSnapshot.IsOverlaySupportedScreen(PhoneScreen.ActiveCall));
            Assert.True(OverlayPhoneSnapshot.IsOverlaySupportedScreen(PhoneScreen.PropertyList));
            Assert.True(OverlayPhoneSnapshot.IsOverlaySupportedScreen(PhoneScreen.PropertyDetail));
            Assert.True(OverlayPhoneSnapshot.IsOverlaySupportedScreen(PhoneScreen.RetailPortal));
            Assert.True(OverlayPhoneSnapshot.IsOverlaySupportedScreen(PhoneScreen.GangsHub));
        }

        [Fact]
        public void BuildJson_SerializesStage2ContactsCallPropertyRetailAndGangs()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "evov_phone_snap_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var state = new PhoneState();
                var propertyService = new PropertyService();
                var businessService = new ShopBusinessService();
                var gangService = new GangService(new GangStore(tempDir));
                state.GangServiceProvider = () => gangService;
                state.UpsertContact(new PhoneNpcContact
                {
                    Id = "npc_siti",
                    Name = "Siti Rahma",
                    Occupation = "Barista",
                    PhoneNumber = "555-0148",
                    RelationshipStage = 2,
                    TrustScore = 30,
                    AffectionScore = 75,
                    MemorySummary = "Suka kopi susu"
                });
                state.Open(1000);

                // ContactsList (dock col 1)
                state.NavigateRight();
                state.Activate();
                string contactsJson = OverlayPhoneSnapshot.BuildJson(true, state, 1100, "15:00", "Rabu", 10000, 500);
                using (JsonDocument doc = JsonDocument.Parse(contactsJson))
                {
                    Assert.True(doc.RootElement.GetProperty("visible").GetBoolean());
                    Assert.Equal("contacts_list", doc.RootElement.GetProperty("screen").GetString());
                    JsonElement contacts = doc.RootElement.GetProperty("contacts");
                    Assert.Equal(1, contacts.GetProperty("totalCount").GetInt32());
                    Assert.Equal("Siti Rahma", contacts.GetProperty("items")[0].GetProperty("name").GetString());
                }

                // ActiveCall
                state.StartCall("npc_siti", 1200);
                state.SetCallConnected(1300, "Halo, lagi di mana?");
                string callJson = OverlayPhoneSnapshot.BuildJson(true, state, 6300, "15:01", "Rabu", 10000, 500);
                using (JsonDocument doc = JsonDocument.Parse(callJson))
                {
                    Assert.Equal("active_call", doc.RootElement.GetProperty("screen").GetString());
                    JsonElement call = doc.RootElement.GetProperty("call");
                    Assert.Equal("connected", call.GetProperty("phase").GetString());
                    Assert.Equal(5, call.GetProperty("elapsedSeconds").GetInt64());
                    Assert.Equal("Halo, lagi di mana?", call.GetProperty("npcLine").GetString());
                }

                // PropertyList & PropertyDetail (top col 0)
                state.GoBack(6400);
                state.GoBack(6400);
                state.NavigateUp();
                state.NavigateLeft();
                state.Activate();
                string propListJson = OverlayPhoneSnapshot.BuildJson(true, state, 6500, "15:01", "Rabu", 10000, 500, propertyService, businessService, gangService);
                using (JsonDocument doc = JsonDocument.Parse(propListJson))
                {
                    Assert.Equal("property_list", doc.RootElement.GetProperty("screen").GetString());
                    Assert.False(doc.RootElement.GetProperty("landscape").GetBoolean());
                    Assert.False(doc.RootElement.GetProperty("interactiveOpen").GetBoolean());
                    JsonElement pl = doc.RootElement.GetProperty("propertyList");
                    Assert.Equal(0, pl.GetProperty("tabIndex").GetInt32());
                    Assert.True(pl.GetProperty("totalCount").GetInt32() > 0);
                    Assert.True(pl.GetProperty("selectedProperty").ValueKind == JsonValueKind.Object);
                }

                // PropertyDetail
                state.Activate();
                string propDetailJson = OverlayPhoneSnapshot.BuildJson(true, state, 6600, "15:01", "Rabu", 10000, 500, propertyService, businessService, gangService);
                using (JsonDocument doc = JsonDocument.Parse(propDetailJson))
                {
                    Assert.Equal("property_detail", doc.RootElement.GetProperty("screen").GetString());
                    Assert.True(doc.RootElement.GetProperty("propertyDetail").GetProperty("found").GetBoolean());
                    Assert.True(doc.RootElement.GetProperty("propertyDetail").GetProperty("actions").GetArrayLength() > 0);
                }

                // RetailPortal (top col 1): Back from PropertyDetail -> PropertyList -> Home
                state.GoBack(6700);
                state.GoBack(6700);
                state.NavigateRight();
                state.Activate();
                string retailJson = OverlayPhoneSnapshot.BuildJson(true, state, 6800, "15:01", "Rabu", 10000, 500, propertyService, businessService, gangService);
                using (JsonDocument doc = JsonDocument.Parse(retailJson))
                {
                    Assert.Equal("retail_portal", doc.RootElement.GetProperty("screen").GetString());
                    Assert.Equal(0, doc.RootElement.GetProperty("retailPortal").GetProperty("totalCount").GetInt32());
                }

                // GangsHub (top col 2): Join list, Manage tab, and Map tab
                state.GoBack(6900);
                state.NavigateRight();
                state.Activate();
                string gangsJoinJson = OverlayPhoneSnapshot.BuildJson(true, state, 7000, "15:01", "Rabu", 10000, 500, propertyService, businessService, gangService);
                using (JsonDocument doc = JsonDocument.Parse(gangsJoinJson))
                {
                    Assert.Equal("gangs_hub", doc.RootElement.GetProperty("screen").GetString());
                    Assert.False(doc.RootElement.GetProperty("gangsHub").GetProperty("hasGang").GetBoolean());
                    Assert.True(doc.RootElement.GetProperty("gangsHub").GetProperty("rows").GetArrayLength() > 0);
                }

                gangService.JoinFaction("families");
                string gangsManageJson = OverlayPhoneSnapshot.BuildJson(true, state, 7200, "15:02", "Rabu", 10000, 500, propertyService, businessService, gangService);
                using (JsonDocument doc = JsonDocument.Parse(gangsManageJson))
                {
                    JsonElement hub = doc.RootElement.GetProperty("gangsHub");
                    Assert.True(hub.GetProperty("hasGang").GetBoolean());
                    Assert.Equal(0, hub.GetProperty("tabIndex").GetInt32());
                    Assert.True(hub.GetProperty("summary").GetProperty("zonesCount").GetInt32() > 0);
                }

                state.NavigateRight();
                TurfZoneDefinition firstZone = gangService.GetAllZoneDefinitions()[0];
                string gangsMapJson = OverlayPhoneSnapshot.BuildJson(
                    true, state, 7300, "15:02", "Rabu", 10000, 500,
                    propertyService, businessService, gangService,
                    playerX: firstZone.CenterX, playerY: firstZone.CenterY);
                using (JsonDocument doc = JsonDocument.Parse(gangsMapJson))
                {
                    JsonElement map = doc.RootElement.GetProperty("gangsHub").GetProperty("map");
                    Assert.True(map.GetProperty("totalCount").GetInt32() > 0);
                    Assert.True(map.GetProperty("zones").GetArrayLength() > 0);
                    Assert.Equal(JsonValueKind.Object, map.GetProperty("playerPos").ValueKind);
                }
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }
    }
}
