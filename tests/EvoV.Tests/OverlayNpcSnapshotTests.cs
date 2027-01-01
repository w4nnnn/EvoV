using System.Text.Json;
using EvoV.Overlay;
using Xunit;

namespace EvoV.Tests
{
    public sealed class OverlayNpcSnapshotTests
    {
        [Fact]
        public void BuildEmptyJson_ProducesValidNpcStatePayload()
        {
            string activeJson = OverlayNpcSnapshot.BuildEmptyJson(true);
            using JsonDocument doc = JsonDocument.Parse(activeJson);
            JsonElement root = doc.RootElement;

            Assert.Equal("npc_state", root.GetProperty("type").GetString());
            Assert.True(root.GetProperty("sandbox").GetBoolean());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("prompt").ValueKind);
            Assert.Equal(JsonValueKind.Null, root.GetProperty("menu").ValueKind);
            Assert.Equal(JsonValueKind.Null, root.GetProperty("dialogue").ValueKind);
            Assert.Equal(JsonValueKind.Null, root.GetProperty("quest").ValueKind);
            Assert.Equal(JsonValueKind.Null, root.GetProperty("chat").ValueKind);
            Assert.Equal(JsonValueKind.Null, root.GetProperty("trade").ValueKind);
        }

        [Fact]
        public void ToJson_SerializesAllStage1SectionsCleanly()
        {
            var items = new[]
            {
                new OverlayNpcMenuItem("1", "Ngobrol Bebas (Chat AI)", false, false, false, string.Empty),
                new OverlayNpcMenuItem("2", "Sosial & Relasi", true, false, false, "4 >"),
                new OverlayNpcMenuItem("3", "Taktis & Aksi", true, false, true, "3 >"),
            };

            var snapshot = new OverlayNpcSnapshot(
                isSandboxActive: true,
                prompt: new OverlayNpcPrompt(true, "E", "Budi Santoso", "Pendamping", "safehouse", 0.51234f, 0.42789f),
                menu: new OverlayNpcMenu(true, "BUDI SANTOSO", "PENDAMPING | +42", "success", "root", 1, true, 0.6211f, 0.4899f, items),
                dialogue: new OverlayNpcDialogue(true, "BUDI SANTOSO", "Hati-hati di \"Del Perro\", banyak geng!", "AI:GEMINI", false, false),
                quest: new OverlayNpcQuest(true, "BUDI SANTOSO", "+$1,200", "Antar paket ke Vespucci", "Antar ke Vespucci Beach (340m)"));

            string json = snapshot.ToJson();
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            Assert.Equal("npc_state", root.GetProperty("type").GetString());
            Assert.True(root.GetProperty("sandbox").GetBoolean());

            JsonElement prompt = root.GetProperty("prompt");
            Assert.Equal("E", prompt.GetProperty("key").GetString());
            Assert.Equal("Budi Santoso", prompt.GetProperty("title").GetString());
            Assert.Equal("Pendamping", prompt.GetProperty("subtitle").GetString());
            Assert.Equal("safehouse", prompt.GetProperty("tone").GetString());
            Assert.InRange(prompt.GetProperty("x").GetDouble(), 0.51, 0.515);

            JsonElement menu = root.GetProperty("menu");
            Assert.Equal("BUDI SANTOSO", menu.GetProperty("title").GetString());
            Assert.Equal("PENDAMPING | +42", menu.GetProperty("badge").GetString());
            Assert.Equal(1, menu.GetProperty("selectedIndex").GetInt32());
            Assert.Equal(3, menu.GetProperty("items").GetArrayLength());
            Assert.True(menu.GetProperty("items")[2].GetProperty("isHostile").GetBoolean());
            Assert.Equal("4 >", menu.GetProperty("items")[1].GetProperty("rightTag").GetString());

            JsonElement dialogue = root.GetProperty("dialogue");
            Assert.Equal("BUDI SANTOSO", dialogue.GetProperty("speaker").GetString());
            Assert.Contains("\"Del Perro\"", dialogue.GetProperty("text").GetString());
            Assert.Equal("AI:GEMINI", dialogue.GetProperty("tag").GetString());
            Assert.False(dialogue.GetProperty("isThinking").GetBoolean());

            JsonElement quest = root.GetProperty("quest");
            Assert.Equal("BUDI SANTOSO", quest.GetProperty("giver").GetString());
            Assert.Equal("+$1,200", quest.GetProperty("rewardTag").GetString());
            Assert.Equal("Antar paket ke Vespucci", quest.GetProperty("description").GetString());
        }

        [Fact]
        public void ToJson_ClampsOutOfRangeCoordsAndSelectedIndex()
        {
            var items = new[]
            {
                new OverlayNpcMenuItem("1", "Sapa", false, false, false, string.Empty),
            };

            var snapshot = new OverlayNpcSnapshot(
                isSandboxActive: true,
                prompt: new OverlayNpcPrompt(true, "", "Warga", "", "", -0.4f, 2.5f),
                menu: new OverlayNpcMenu(true, "WARGA", "NETRAL | 0", "", "", 99, true, float.NaN, 1.8f, items));

            using JsonDocument doc = JsonDocument.Parse(snapshot.ToJson());
            JsonElement root = doc.RootElement;

            Assert.Equal("E", root.GetProperty("prompt").GetProperty("key").GetString());
            Assert.Equal(0.0, root.GetProperty("prompt").GetProperty("x").GetDouble());
            Assert.Equal(1.0, root.GetProperty("prompt").GetProperty("y").GetDouble());
            Assert.Equal(0, root.GetProperty("menu").GetProperty("selectedIndex").GetInt32());
            Assert.Equal(0.5, root.GetProperty("menu").GetProperty("x").GetDouble());
            Assert.Equal(1.0, root.GetProperty("menu").GetProperty("y").GetDouble());
        }

        [Fact]
        public void BuildAnchorJson_ClampsAndFormatsLightweightAnchorPayload()
        {
            using (JsonDocument doc = JsonDocument.Parse(OverlayNpcSnapshot.BuildAnchorJson(5123, 4280)))
            {
                JsonElement root = doc.RootElement;
                Assert.Equal("npc_anchor", root.GetProperty("type").GetString());
                Assert.Equal(5123, root.GetProperty("px").GetInt32());
                Assert.Equal(4280, root.GetProperty("py").GetInt32());
            }

            using (JsonDocument clamped = JsonDocument.Parse(OverlayNpcSnapshot.BuildAnchorJson(-45, 14000)))
            {
                JsonElement root = clamped.RootElement;
                Assert.Equal(0, root.GetProperty("px").GetInt32());
                Assert.Equal(10000, root.GetProperty("py").GetInt32());
            }
        }

        [Fact]
        public void ToJson_SerializesStage2ChatComposerWithHistoryCleanly()
        {
            var history = new[]
            {
                new OverlayNpcChatTurn(true, "Halo, lagi sibuk?"),
                new OverlayNpcChatTurn(false, "Santai aja, ada yang bisa dibantu?"),
            };

            var snapshot = new OverlayNpcSnapshot(
                isSandboxActive: true,
                chat: new OverlayNpcChat(
                    visible: true,
                    speaker: "KARTIKA MORGAN",
                    moodBadge: "RAMAH | +12",
                    moodTone: "success",
                    providerBadge: "AI:GEMINI",
                    isLiveAi: true,
                    buffer: "Ada info kerjaan?",
                    maxLength: 110,
                    history: history));

            using JsonDocument doc = JsonDocument.Parse(snapshot.ToJson());
            JsonElement chat = doc.RootElement.GetProperty("chat");

            Assert.Equal("KARTIKA MORGAN", chat.GetProperty("speaker").GetString());
            Assert.Equal("RAMAH | +12", chat.GetProperty("moodBadge").GetString());
            Assert.Equal("success", chat.GetProperty("moodTone").GetString());
            Assert.Equal("AI:GEMINI", chat.GetProperty("providerBadge").GetString());
            Assert.True(chat.GetProperty("isLiveAi").GetBoolean());
            Assert.Equal("Ada info kerjaan?", chat.GetProperty("buffer").GetString());
            Assert.Equal(110, chat.GetProperty("maxLength").GetInt32());
            Assert.Equal(2, chat.GetProperty("history").GetArrayLength());
            Assert.True(chat.GetProperty("history")[0].GetProperty("isPlayer").GetBoolean());
            Assert.Equal("Santai aja, ada yang bisa dibantu?", chat.GetProperty("history")[1].GetProperty("text").GetString());
        }

        [Fact]
        public void ToJson_SerializesStage3TradeHaggleMenuMetadataCleanly()
        {
            var items = new[]
            {
                new OverlayNpcMenuItem("1", "Setuju", false, false, false, "$240"),
                new OverlayNpcMenuItem("2", "Tawar Tipis", false, false, false, "$211"),
                new OverlayNpcMenuItem("3", "Tawar Sadis", false, false, true, "$173"),
                new OverlayNpcMenuItem("4", "Lanjut Tawar di Chat AI", false, false, false, "AI"),
            };

            var snapshot = new OverlayNpcSnapshot(
                isSandboxActive: true,
                menu: new OverlayNpcMenu(
                    visible: true,
                    title: "BELI: MEDKIT",
                    badge: "SABAR 2/3",
                    badgeTone: "success",
                    category: "haggle",
                    selectedIndex: 2,
                    hasAnchor: false,
                    x: 0.78f,
                    y: 0.50f,
                    items: items,
                    subLine: "Harga NPC: $240 [TRANSFER]",
                    subTone: "success",
                    footerHint: "1-4 / Enter Pilih · Esc Kembali"));

            using JsonDocument doc = JsonDocument.Parse(snapshot.ToJson());
            JsonElement menu = doc.RootElement.GetProperty("menu");

            Assert.Equal("BELI: MEDKIT", menu.GetProperty("title").GetString());
            Assert.Equal("SABAR 2/3", menu.GetProperty("badge").GetString());
            Assert.Equal("haggle", menu.GetProperty("category").GetString());
            Assert.Equal("Harga NPC: $240 [TRANSFER]", menu.GetProperty("subLine").GetString());
            Assert.Equal("success", menu.GetProperty("subTone").GetString());
            Assert.Equal("1-4 / Enter Pilih · Esc Kembali", menu.GetProperty("footerHint").GetString());
            Assert.Equal(2, menu.GetProperty("selectedIndex").GetInt32());
            Assert.Equal("$173", menu.GetProperty("items")[2].GetProperty("rightTag").GetString());
            Assert.True(menu.GetProperty("items")[2].GetProperty("isHostile").GetBoolean());
        }

        [Fact]
        public void ToJson_SerializesDualWingTradePickerAndHaggleCleanly()
        {
            var items = new[]
            {
                new OverlayNpcTradeItem("1", 0, true, "medkit", "Medkit", 2, 240, false, false),
                new OverlayNpcTradeItem("2", 1, false, "water", "Air Mineral", 3, 35, false, true),
            };
            var options = new[]
            {
                new OverlayNpcTradeOption("1", "Setuju", "$240", "DEAL", false),
                new OverlayNpcTradeOption("2", "Tawar Tipis", "$211", "-12%", false),
                new OverlayNpcTradeOption("3", "Tawar Sadis", "$173", "-28%", true),
            };

            var snapshot = new OverlayNpcSnapshot(
                isSandboxActive: true,
                trade: new OverlayNpcTrade(
                    visible: true,
                    mode: "haggle",
                    npcName: "TIARA CHEN",
                    badge: "SABAR 2/3",
                    badgeTone: "success",
                    playerCash: 1500,
                    playerBank: 8400,
                    npcCash: 320,
                    selectedIndex: 2,
                    items: items,
                    activeIsBuy: true,
                    activeIcon: "medkit",
                    activeLabel: "Medkit",
                    activeQty: 1,
                    openingPrice: 280,
                    currentPrice: 240,
                    activeIsIllegal: false,
                    activeUseTransfer: false,
                    patience: 2,
                    maxPatience: 3,
                    options: options));

            using JsonDocument doc = JsonDocument.Parse(snapshot.ToJson());
            JsonElement trade = doc.RootElement.GetProperty("trade");

            Assert.Equal("haggle", trade.GetProperty("mode").GetString());
            Assert.Equal("TIARA CHEN", trade.GetProperty("npcName").GetString());
            Assert.Equal(1500, trade.GetProperty("playerCash").GetInt32());
            Assert.Equal(8400, trade.GetProperty("playerBank").GetInt32());
            Assert.Equal(320, trade.GetProperty("npcCash").GetInt32());
            Assert.Equal("medkit", trade.GetProperty("activeIcon").GetString());
            Assert.Equal(280, trade.GetProperty("openingPrice").GetInt32());
            Assert.Equal(240, trade.GetProperty("currentPrice").GetInt32());
            Assert.Equal(2, trade.GetProperty("patience").GetInt32());
            Assert.Equal(3, trade.GetProperty("maxPatience").GetInt32());
            Assert.Equal(2, trade.GetProperty("items").GetArrayLength());
            Assert.Equal(3, trade.GetProperty("options").GetArrayLength());
            Assert.True(trade.GetProperty("options")[2].GetProperty("isRisky").GetBoolean());
        }
    }
}
