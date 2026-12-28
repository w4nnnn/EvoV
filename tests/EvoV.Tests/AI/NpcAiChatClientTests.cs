using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using EvoV.AI;
using EvoV.Banking;
using EvoV.Core;
using EvoV.Fishing;
using EvoV.Persistence;
using EvoV.Phone;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed class NpcAiChatClientTests
    {
        private static NpcContextSnapshot MakeSampleContext()
        {
            return new NpcContextSnapshot
            {
                NpcName = "Budi",
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Friendly
            };
        }

        [Fact]
        public async Task SendChatAsync_DisabledConfig_ReturnsOfflineFallback()
        {
            var client = new NpcAiChatClient();
            var cfg = new EvoVConfig { EnableAiNpcChat = false };

            NpcAiChatResult result = await client.SendChatAsync(
                cfg,
                MakeSampleContext(),
                Array.Empty<NpcChatTurn>(),
                "Halo bro",
                50);

            Assert.False(result.UsedLiveAi);
            Assert.False(string.IsNullOrWhiteSpace(result.Outcome.ReplyText));
        }

        [Fact]
        public async Task SendChatAsync_MissingApiKeyForGemini_ReturnsOfflineFallback()
        {
            var client = new NpcAiChatClient();
            var cfg = new EvoVConfig
            {
                EnableAiNpcChat = true,
                AiProvider = "gemini",
                AiApiKey = string.Empty
            };

            NpcAiChatResult result = await client.SendChatAsync(
                cfg,
                MakeSampleContext(),
                Array.Empty<NpcChatTurn>(),
                "Halo",
                50);

            Assert.False(result.UsedLiveAi);
            Assert.False(string.IsNullOrWhiteSpace(result.ErrorReason));
        }

        [Fact]
        public async Task SendChatAsync_NonHttpScheme_RejectedWithOfflineFallback()
        {
            var client = new NpcAiChatClient();
            var cfg = new EvoVConfig
            {
                EnableAiNpcChat = true,
                AiProvider = "ollama",
                AiEndpointUrl = "file:///etc/passwd",
                AiTimeoutMs = 3000
            };

            NpcAiChatResult result = await client.SendChatAsync(
                cfg,
                MakeSampleContext(),
                Array.Empty<NpcChatTurn>(),
                "Halo",
                50);

            Assert.False(result.UsedLiveAi);
            Assert.False(string.IsNullOrWhiteSpace(result.ErrorReason));
        }

        [Fact]
        public async Task SendChatAsync_LoopbackOpenAi_SendsBearerHeaderAndParsesReply()
        {
            int port = GetFreeTcpPort();
            string prefix = $"http://127.0.0.1:{port}/";
            string observedHeaderKey = null;
            string observedQuery = null;

            using var listener = new HttpListener();
            listener.Prefixes.Add(prefix);
            listener.Start();

            Task serverTask = Task.Run(async () =>
            {
                HttpListenerContext ctx = await listener.GetContextAsync();
                observedHeaderKey = ctx.Request.Headers["Authorization"];
                observedQuery = ctx.Request.Url?.Query;

                string json = "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"{\\\"reply\\\":\\\"Halo juga!\\\",\\\"action\\\":\\\"NONE\\\"}\"}}]}";
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "application/json";
                ctx.Response.ContentLength64 = bytes.Length;
                await ctx.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                ctx.Response.Close();
            });

            var client = new NpcAiChatClient();
            var cfg = new EvoVConfig
            {
                EnableAiNpcChat = true,
                AiProvider = "openai",
                AiEndpointUrl = prefix + "v1/chat/completions",
                AiApiKey = "SECRET-GEMINI-KEY-123",
                AiTimeoutMs = 5000
            };

            NpcAiChatResult result = await client.SendChatAsync(
                cfg,
                MakeSampleContext(),
                Array.Empty<NpcChatTurn>(),
                "Halo",
                50);

            await serverTask;

            Assert.True(result.UsedLiveAi);
            Assert.Equal("Halo juga!", result.Outcome.ReplyText);
            Assert.Equal("Bearer SECRET-GEMINI-KEY-123", observedHeaderKey);
            Assert.True(string.IsNullOrEmpty(observedQuery));
        }

        [Fact]
        public async Task SendChatAsync_ErrorResponseRedactsApiKey()
        {
            int port = GetFreeTcpPort();
            string prefix = $"http://127.0.0.1:{port}/";
            const string secretKey = "SUPER-SECRET-TOKEN-999";

            using var listener = new HttpListener();
            listener.Prefixes.Add(prefix);
            listener.Start();

            Task serverTask = Task.Run(async () =>
            {
                HttpListenerContext ctx = await listener.GetContextAsync();
                byte[] bytes = Encoding.UTF8.GetBytes("{\"error\":\"Invalid key SUPER-SECRET-TOKEN-999\"}");
                ctx.Response.StatusCode = 403;
                ctx.Response.ContentType = "application/json";
                ctx.Response.ContentLength64 = bytes.Length;
                await ctx.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                ctx.Response.Close();
            });

            var client = new NpcAiChatClient();
            var cfg = new EvoVConfig
            {
                EnableAiNpcChat = true,
                AiProvider = "openai",
                AiEndpointUrl = prefix + "v1/chat/completions",
                AiApiKey = secretKey,
                AiTimeoutMs = 5000
            };

            NpcAiChatResult result = await client.SendChatAsync(
                cfg,
                MakeSampleContext(),
                Array.Empty<NpcChatTurn>(),
                "Halo",
                50);

            await serverTask;

            Assert.False(result.UsedLiveAi);
            Assert.DoesNotContain(secretKey, result.ErrorReason);
        }

        [Fact]
        public void BankingService_TryRemoveBatchById_RemovesOnlyTargetBatch()
        {
            var service = new BankingService();
            service.Load(new BankingProfileData());
            LaunderSpotSpec spot = LaunderSpotCatalog.FindById(LaunderSpotCatalog.MirrorParkLaundromatId);

            LaunderSubmitResult first = service.TrySubmitLaunderBatch(spot, 1000, availableDirtyMoney: 5000);
            service.Tick(5_000L);
            long firstRemainingAfterTick = service.ActiveBatches[0].RemainingMs;

            LaunderSubmitResult second = service.TrySubmitLaunderBatch(spot, 2000, availableDirtyMoney: 4000);

            Assert.True(first.Succeeded);
            Assert.True(second.Succeeded);
            Assert.Equal(2, service.ActiveBatches.Count);

            bool removed = service.TryRemoveBatchById(second.Batch.BatchId);
            Assert.True(removed);
            Assert.Single(service.ActiveBatches);
            Assert.Equal(first.Batch.BatchId, service.ActiveBatches[0].BatchId);
            Assert.Equal(firstRemainingAfterTick, service.ActiveBatches[0].RemainingMs);
            Assert.False(service.TryRemoveBatchById("non-existent-id"));
        }

        [Fact]
        public void PhoneAndFishingStores_Delete_RemovesSidecarFiles()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "evov_sidecar_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var phoneStore = new PhoneStore(tempDir);
                var fishingStore = new FishingStatsStore(tempDir);
                string profileId = "test-profile-del";

                phoneStore.Save(profileId, new PhoneSaveData());
                fishingStore.Save(profileId, new FishingPersistenceData());

                Assert.True(File.Exists(phoneStore.GetPath(profileId)));
                Assert.True(File.Exists(fishingStore.GetPath(profileId)));

                Assert.True(phoneStore.Delete(profileId));
                Assert.True(fishingStore.Delete(profileId));

                Assert.False(File.Exists(phoneStore.GetPath(profileId)));
                Assert.False(File.Exists(fishingStore.GetPath(profileId)));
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
        public async Task SendChatAsync_RepeatedHttp500Errors_DisposesResponsesAndDoesNotStall()
        {
            int port = GetFreeTcpPort();
            var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();

            Task serverTask = Task.Run(async () =>
            {
                for (int i = 0; i < 4; i++)
                {
                    using TcpClient tcp = await listener.AcceptTcpClientAsync();
                    using NetworkStream ns = tcp.GetStream();
                    byte[] reqBuf = new byte[4096];
                    int bytesRead = await ns.ReadAsync(reqBuf, 0, reqBuf.Length);
                    if (bytesRead <= 0)
                    {
                        continue;
                    }

                    string body = i < 3
                        ? "{\"error\":\"rate limited\"}"
                        : "{\"response\":\"{\\\"reply\\\":\\\"Halo juga!\\\",\\\"attitude_delta\\\":1,\\\"action\\\":\\\"none\\\"}\"}";
                    string statusLine = i < 3 ? "HTTP/1.1 500 Internal Server Error" : "HTTP/1.1 200 OK";
                    byte[] bodyBytes = Encoding.UTF8.GetBytes(body);
                    string header =
                        $"{statusLine}\r\n" +
                        "Content-Type: application/json\r\n" +
                        $"Content-Length: {bodyBytes.Length}\r\n" +
                        "Connection: close\r\n\r\n";
                    byte[] headerBytes = Encoding.ASCII.GetBytes(header);
                    await ns.WriteAsync(headerBytes, 0, headerBytes.Length);
                    await ns.WriteAsync(bodyBytes, 0, bodyBytes.Length);
                    await ns.FlushAsync();
                }
            });

            try
            {
                var client = new NpcAiChatClient();
                var cfg = new EvoVConfig
                {
                    EnableAiNpcChat = true,
                    AiProvider = "ollama",
                    AiEndpointUrl = $"http://127.0.0.1:{port}/api/generate",
                    AiTimeoutMs = 3000
                };

                // Three consecutive HTTP 500 errors must dispose their WebResponse objects and fall back cleanly
                for (int i = 0; i < 3; i++)
                {
                    NpcAiChatResult errRes = await client.SendChatAsync(cfg, MakeSampleContext(), Array.Empty<NpcChatTurn>(), "Halo", 50);
                    Assert.False(errRes.UsedLiveAi);
                }

                // Fourth call must still succeed without stalling on leaked connection slots
                NpcAiChatResult okRes = await client.SendChatAsync(cfg, MakeSampleContext(), Array.Empty<NpcChatTurn>(), "Halo", 50);
                Assert.True(okRes.UsedLiveAi);
                Assert.Contains("Halo", okRes.Outcome.ReplyText);

                await serverTask;
            }
            finally
            {
                listener.Stop();
            }
        }

        private static int GetFreeTcpPort()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
    }
}
