#pragma warning disable SYSLIB0014
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using EvoV.Core;
using EvoV.Diagnostics;

namespace EvoV.AI
{
    public readonly struct NpcAiChatResult
    {
        public NpcAiChatResult(NpcInteractionOutcome outcome, bool usedLiveAi, string errorReason = null)
        {
            Outcome = outcome;
            UsedLiveAi = usedLiveAi;
            ErrorReason = errorReason ?? string.Empty;
        }

        public NpcInteractionOutcome Outcome { get; }

        public bool UsedLiveAi { get; }

        public string ErrorReason { get; }
    }

    /// <summary>
    /// Non-blocking HTTP bridge for Phase 2 AI NPC text chat.
    /// Runs completely off the GTA V main thread using HttpWebRequest + Task.Run and
    /// falls back cleanly to <see cref="NpcAiChatEngine.EvaluateOfflineFreeChat"/> on timeout or failure.
    /// </summary>
    public sealed class NpcAiChatClient
    {
        private const string ComponentName = "NpcAiChat";
        private readonly EvoVLogger _logger;

        static NpcAiChatClient()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch
            {
                // Ignore if already configured by host runtime
            }
        }

        public NpcAiChatClient(EvoVLogger logger = null)
        {
            _logger = logger;
        }

        public Task<NpcAiChatResult> SendChatAsync(
            EvoVConfig config,
            NpcContextSnapshot snapshot,
            IReadOnlyList<NpcChatTurn> historySnapshot,
            string playerMessage,
            int fallbackRoll0To99)
        {
            return Task.Run(() => ExecuteSync(config, snapshot, historySnapshot, playerMessage, fallbackRoll0To99));
        }

        private NpcAiChatResult ExecuteSync(
            EvoVConfig config,
            NpcContextSnapshot snapshot,
            IReadOnlyList<NpcChatTurn> historySnapshot,
            string playerMessage,
            int fallbackRoll0To99)
        {
            if (config == null || !config.EnableAiNpcChat)
            {
                return new NpcAiChatResult(
                    NpcAiChatEngine.EvaluateOfflineFreeChat(snapshot, playerMessage, fallbackRoll0To99),
                    usedLiveAi: false);
            }

            string provider = NpcAiChatEngine.NormalizeProvider(config.AiProvider);
            if ((provider == "gemini" || provider == "openai" || provider == "coarena") && string.IsNullOrWhiteSpace(config.AiApiKey))
            {
                return new NpcAiChatResult(
                    NpcAiChatEngine.EvaluateOfflineFreeChat(snapshot, playerMessage, fallbackRoll0To99),
                    usedLiveAi: false,
                    errorReason: "missing-api-key");
            }

            try
            {
                string url = NpcAiChatEngine.ResolveRequestUrl(provider, config.AiEndpointUrl, config.AiModel, config.AiApiKey);
                string systemPrompt = NpcAiChatEngine.BuildSystemPrompt(snapshot);
                string payloadJson = NpcAiChatEngine.BuildProviderRequestJson(
                    provider,
                    config.AiModel,
                    systemPrompt,
                    historySnapshot,
                    playerMessage,
                    config.AiEnableThinking);

                int timeoutMs = config.AiTimeoutMs >= 1500 ? config.AiTimeoutMs : 8000;
                string rawResponse = PostJson(url, payloadJson, provider, config.AiApiKey, timeoutMs);
                string assistantText = NpcAiChatEngine.ExtractProviderContent(provider, rawResponse);

                if (string.IsNullOrWhiteSpace(assistantText))
                {
                    _logger?.Warn(ComponentName, $"AI provider '{provider}' returned empty content; falling back to offline chat.");
                    return new NpcAiChatResult(
                        NpcAiChatEngine.EvaluateOfflineFreeChat(snapshot, playerMessage, fallbackRoll0To99),
                        usedLiveAi: false,
                        errorReason: "empty-response");
                }

                NpcInteractionOutcome parsed = NpcAiChatEngine.ParseAiReply(assistantText, snapshot);
                if (string.IsNullOrWhiteSpace(parsed.ReplyText))
                {
                    return new NpcAiChatResult(
                        NpcAiChatEngine.EvaluateOfflineFreeChat(snapshot, playerMessage, fallbackRoll0To99),
                        usedLiveAi: false,
                        errorReason: "parse-empty");
                }

                return new NpcAiChatResult(parsed, usedLiveAi: true);
            }
            catch (Exception ex)
            {
                _logger?.Debug(ComponentName, $"AI chat request failed ({provider}): {ex.Message}. Falling back to offline chat.");
                return new NpcAiChatResult(
                    NpcAiChatEngine.EvaluateOfflineFreeChat(snapshot, playerMessage, fallbackRoll0To99),
                    usedLiveAi: false,
                    errorReason: ex.Message);
            }
        }

        private static string PostJson(string url, string payloadJson, string provider, string apiKey, int timeoutMs)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "POST";
            request.ContentType = "application/json; charset=utf-8";
            request.Accept = "application/json";
            request.Timeout = timeoutMs;
            request.ReadWriteTimeout = timeoutMs;

            if ((provider == "openai" || provider == "coarena") && !string.IsNullOrWhiteSpace(apiKey))
            {
                request.Headers[HttpRequestHeader.Authorization] = "Bearer " + apiKey.Trim();
            }

            byte[] bytes = Encoding.UTF8.GetBytes(payloadJson);
            request.ContentLength = bytes.Length;
            using (Stream reqStream = request.GetRequestStream())
            {
                reqStream.Write(bytes, 0, bytes.Length);
            }

            using (var response = (HttpWebResponse)request.GetResponse())
            using (Stream respStream = response.GetResponseStream())
            {
                if (respStream == null)
                {
                    return string.Empty;
                }

                using (var reader = new StreamReader(respStream, Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }
        }
    }
}
