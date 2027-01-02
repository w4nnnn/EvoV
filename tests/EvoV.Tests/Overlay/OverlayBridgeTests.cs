using System;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using EvoV.Overlay;
using Xunit;

namespace EvoV.Tests.Overlay
{
    public class OverlayBridgeTests
    {
        [Fact]
        public void ComputeAcceptKey_MatchesRfc6455TestVector()
        {
            // Standard RFC 6455 Section 1.3 handshake vector
            string accept = WebSocketProtocol.ComputeAcceptKey("dGhlIHNhbXBsZSBub25jZQ==");
            Assert.Equal("s3pPLMBiTxaQ9kYGzzhZRbK+xOo=", accept);
        }

        [Fact]
        public void OverlayHudSnapshot_ToJson_SerializesAndEscapesFieldsCleanly()
        {
            var snap = new OverlayHudSnapshot(
                visible: true,
                isSandboxActive: true,
                health: 0.85f,
                armor: 0.5f,
                hunger: 0.72f,
                thirst: 0.64f,
                energy: 0.91f,
                cash: 4250,
                bank: 18500,
                street: "DEL PERRO \"FWY\"",
                zone: "DOWNTOWN\\VINEWOOD",
                compass: "NE",
                inVehicle: true,
                speedKmh: 118,
                gear: "4",
                engine: 0.88f,
                fuel: 0.42f,
                enginePercent: 88,
                fuelPercent: 42,
                boloTag: "PURSUIT",
                boloText: "KEJAR AKTIF",
                boloSeverity: "pursuit",
                vitalsAlpha: 1f,
                moneyAlpha: 0.75f,
                streetAlpha: 1f,
                wantedLevel: 3);

            string json = snap.ToJson();
            Assert.Contains("\"type\":\"hud_state\"", json);
            Assert.Contains("\"visible\":true", json);
            Assert.Contains("\"wantedLevel\":3", json);
            Assert.Contains("\"health\":0.85", json);
            Assert.Contains("\"cash\":4250", json);
            Assert.Contains("\"bank\":18500", json);
            Assert.Contains("\"street\":\"DEL PERRO \\\"FWY\\\"\"", json);
            Assert.Contains("\"zone\":\"DOWNTOWN\\\\VINEWOOD\"", json);
            Assert.Contains("\"speedKmh\":118", json);
            Assert.Contains("\"gear\":\"4\"", json);
            Assert.Contains("\"severity\":\"pursuit\"", json);
            Assert.Contains("\"toasts\":[]", json);
            Assert.Contains("\"itemToasts\":[]", json);
            Assert.Contains("\"cashierShiftHud\":null", json);
        }

        [Fact]
        public void OverlayHudSnapshot_ToJson_SerializesCashierShiftHud()
        {
            var shiftHud = new OverlayCashierShiftHud(
                active: true,
                storeName: "24/7 SUPERMARKET - CHILIAD",
                isNightShift: true,
                nightBonus: 15,
                statusLine: "Pelanggan sedang memilih barang...",
                wagesEarned: 185,
                tipsEarned: 24,
                customersServed: 6,
                currentStreak: 4);

            var snap = new OverlayHudSnapshot(
                visible: true,
                isSandboxActive: true,
                health: 1f,
                armor: 0f,
                hunger: 1f,
                thirst: 1f,
                energy: 1f,
                cash: 500,
                bank: 2000,
                street: "SENORA FWY",
                zone: "MOUNT CHILIAD",
                compass: "N",
                inVehicle: false,
                speedKmh: 0,
                gear: "N",
                engine: 1f,
                fuel: 1f,
                enginePercent: 100,
                fuelPercent: 100,
                boloTag: "",
                boloText: "",
                boloSeverity: "none",
                vitalsAlpha: 1f,
                moneyAlpha: 1f,
                streetAlpha: 1f,
                cashierShiftHud: shiftHud);

            string json = snap.ToJson();
            Assert.Contains("\"cashierShiftHud\":{", json);
            Assert.Contains("\"storeName\":\"24/7 SUPERMARKET - CHILIAD\"", json);
            Assert.Contains("\"isNightShift\":true", json);
            Assert.Contains("\"nightBonus\":15", json);
            Assert.Contains("\"statusLine\":\"Pelanggan sedang memilih barang...\"", json);
            Assert.Contains("\"wagesEarned\":185", json);
            Assert.Contains("\"tipsEarned\":24", json);
            Assert.Contains("\"customersServed\":6", json);
            Assert.Contains("\"currentStreak\":4", json);
        }

        [Fact]
        public void OverlayHudSnapshot_ToJson_SerializesToastsAndItemToasts()
        {
            var toasts = new[]
            {
                new OverlayToastItem("1_Bank_OK", "BANK", "Transfer \"$500\" berhasil.", "OK", "success", 0.72f, 1f, false)
            };
            var itemToasts = new[]
            {
                new OverlayItemToast("2_burger_used", "burger", "Burger", "burger", "used", "DIPAKAI", "+25 HP / +45 Lapar", 1, 0.95f)
            };

            var snap = new OverlayHudSnapshot(
                visible: true,
                isSandboxActive: true,
                health: 1f,
                armor: 0f,
                hunger: 1f,
                thirst: 1f,
                energy: 1f,
                cash: 100,
                bank: 500,
                street: "GROVE ST",
                zone: "DAVIS",
                compass: "N",
                inVehicle: false,
                speedKmh: 0,
                gear: "N",
                engine: 1f,
                fuel: 1f,
                enginePercent: 100,
                fuelPercent: 100,
                boloTag: "",
                boloText: "",
                boloSeverity: "none",
                vitalsAlpha: 1f,
                moneyAlpha: 1f,
                streetAlpha: 1f,
                wantedLevel: 0,
                toasts: toasts,
                itemToasts: itemToasts,
                itemToastLift: 1);

            string json = snap.ToJson();
            Assert.Contains("\"itemToastLift\":1", json);
            Assert.Contains("\"title\":\"BANK\"", json);
            Assert.Contains("\"message\":\"Transfer \\\"$500\\\" berhasil.\"", json);
            Assert.Contains("\"tone\":\"success\"", json);
            Assert.Contains("\"defName\":\"burger\"", json);
            Assert.Contains("\"actionBadge\":\"DIPAKAI\"", json);
            Assert.Contains("\"detailText\":\"+25 HP / +45 Lapar\"", json);
        }

        [Fact]
        public async Task OverlayBridgeServer_AcceptsClientBroadcastsAndReceivesCommand()
        {
            using var server = new OverlayBridgeServer();
            Assert.True(server.Start(17780));
            Assert.True(server.IsRunning);

            var initial = OverlayHudSnapshot.Hidden(isSandboxActive: true).ToJson();
            server.BroadcastJson(initial);

            using var client = new ClientWebSocket();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await client.ConnectAsync(new Uri($"ws://127.0.0.1:{server.BoundPort}/"), cts.Token);

            // Receive initial cached snapshot sent on connect
            byte[] buf = new byte[4096];
            WebSocketReceiveResult first = await client.ReceiveAsync(new ArraySegment<byte>(buf), cts.Token);
            string firstMsg = Encoding.UTF8.GetString(buf, 0, first.Count);
            Assert.Contains("\"type\":\"hud_state\"", firstMsg);
            Assert.Contains("\"visible\":false", firstMsg);

            // Broadcast a live update
            server.BroadcastJson("{\"type\":\"hud_state\",\"visible\":true,\"cash\":999}");
            WebSocketReceiveResult second = await client.ReceiveAsync(new ArraySegment<byte>(buf), cts.Token);
            string secondMsg = Encoding.UTF8.GetString(buf, 0, second.Count);
            Assert.Contains("\"cash\":999", secondMsg);

            // Send a command from client -> server
            byte[] cmdBytes = Encoding.UTF8.GetBytes("{\"action\":\"ping\"}");
            await client.SendAsync(new ArraySegment<byte>(cmdBytes), WebSocketMessageType.Text, true, cts.Token);

            string received = null;
            for (int i = 0; i < 40 && !server.TryDequeueCommand(out received); i++)
            {
                await Task.Delay(25, cts.Token);
            }

            Assert.Equal("{\"action\":\"ping\"}", received);
            await client.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", cts.Token);
        }

        [Fact]
        public async Task OverlayBridgeServer_CapsIncomingCommandQueueAndClients()
        {
            using var server = new OverlayBridgeServer();
            Assert.True(server.Start(17786));

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var clients = new ClientWebSocket[4];
            try
            {
                for (int i = 0; i < clients.Length; i++)
                {
                    clients[i] = new ClientWebSocket();
                    await clients[i].ConnectAsync(new Uri($"ws://127.0.0.1:{server.BoundPort}/"), cts.Token);
                }

                for (int i = 0; i < 40 && server.ClientCount < 4; i++)
                {
                    await Task.Delay(25, cts.Token);
                }
                Assert.Equal(4, server.ClientCount);

                // 5th client should be rejected by the server cap
                using var extra = new ClientWebSocket();
                await Assert.ThrowsAnyAsync<Exception>(() =>
                    extra.ConnectAsync(new Uri($"ws://127.0.0.1:{server.BoundPort}/"), cts.Token));

                // Flood > 256 commands; queue must cap at 256
                byte[] cmdBytes = Encoding.UTF8.GetBytes("{\"action\":\"flood\"}");
                for (int i = 0; i < 270; i++)
                {
                    await clients[0].SendAsync(new ArraySegment<byte>(cmdBytes), WebSocketMessageType.Text, true, cts.Token);
                }

                await Task.Delay(150, cts.Token);
                int dequeued = 0;
                while (server.TryDequeueCommand(out _))
                {
                    dequeued++;
                }
                Assert.Equal(256, dequeued);
            }
            finally
            {
                for (int i = 0; i < clients.Length; i++)
                {
                    clients[i]?.Dispose();
                }
            }
        }

        [Fact]
        public async Task OverlayBridgeServer_RejectsBrowserOriginHeader()
        {
            using var server = new OverlayBridgeServer();
            Assert.True(server.Start(17792));

            using var client = new ClientWebSocket();
            client.Options.SetRequestHeader("Origin", "https://evil.example");
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await Assert.ThrowsAnyAsync<Exception>(() =>
                client.ConnectAsync(new Uri($"ws://127.0.0.1:{server.BoundPort}/"), cts.Token));
        }

        [Fact]
        public async Task OverlayBridgeServer_ReplaysPerTypeSnapshotsWithoutCursorClobber()
        {
            using var server = new OverlayBridgeServer();
            Assert.True(server.Start(17796));

            server.BroadcastJson("{\"type\":\"hud_state\",\"visible\":true}");
            server.BroadcastJson("{\"type\":\"menu_state\",\"visible\":true}");
            server.BroadcastJson("{\"type\":\"cursor_state\",\"cursor\":[5000,5000,0,0,0]}");

            using var client = new ClientWebSocket();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await client.ConnectAsync(new Uri($"ws://127.0.0.1:{server.BoundPort}/"), cts.Token);

            byte[] buf = new byte[4096];
            var first = await client.ReceiveAsync(new ArraySegment<byte>(buf), cts.Token);
            string msg1 = Encoding.UTF8.GetString(buf, 0, first.Count);
            var second = await client.ReceiveAsync(new ArraySegment<byte>(buf), cts.Token);
            string msg2 = Encoding.UTF8.GetString(buf, 0, second.Count);

            Assert.Contains("\"type\":\"hud_state\"", msg1);
            Assert.Contains("\"type\":\"menu_state\"", msg2);
            await client.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", cts.Token);
        }

        [Fact]
        public void TryReadJsonHelpers_HandleEscapesEmptyStringsAndInts()
        {
            string json = "{\"name\":\"Al \\\"Ace\\\" \\\\ \\u0041\",\"model\":\"\",\"slot\": -3}";
            Assert.True(OverlayHudSnapshot.TryReadJsonString(json, "name", out string name));
            Assert.Equal("Al \"Ace\" \\ A", name);

            Assert.True(OverlayHudSnapshot.TryReadJsonString(json, "model", out string model));
            Assert.Equal(string.Empty, model);

            Assert.True(OverlayHudSnapshot.TryReadJsonInt(json, "slot", out int slot));
            Assert.Equal(-3, slot);
        }

        [Fact]
        public void BuildCursorOnlyJson_DoesNotForceSandboxTrue()
        {
            string cursorJson = OverlayInventorySnapshot.BuildCursorOnlyJson(5000, 2500, true, false, 0);
            Assert.Contains("\"type\":\"cursor_state\"", cursorJson);
            Assert.DoesNotContain("\"sandbox\"", cursorJson);
        }

        [Fact]
        public void ExtractMessageType_ReadsTopLevelTypeAndIgnoresNestedTypeFields()
        {
            const string nestedFirst = "{\"item\":{\"type\":\"weapon\",\"label\":\"\\\"type\\\":\\\"spoof\\\"\"},\"type\":\"inventory_state\"}";
            Assert.Equal("inventory_state", OverlayBridgeServer.ExtractMessageType(nestedFirst));

            const string withSpaces = "{ \"type\" : \"hud_state\" , \"visible\" : true }";
            Assert.Equal("hud_state", OverlayBridgeServer.ExtractMessageType(withSpaces));

            const string onlyNested = "{\"nested\":{\"type\":\"fake\"}}";
            Assert.Null(OverlayBridgeServer.ExtractMessageType(onlyNested));
        }
    }
}
