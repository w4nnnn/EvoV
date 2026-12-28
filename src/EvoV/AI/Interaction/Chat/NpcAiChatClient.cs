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
                if (ServicePointManager.DefaultConnectionLimit < 16)
                {
                    ServicePointManager.DefaultConnectionLimit = 16;
                }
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
                string url = NpcAiChatEngine.ResolveRequestUrl(provider, config.AiEndpointUrl, config.AiModel);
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
                string safeError = SanitizeErrorMessage(ex.Message, config.AiApiKey);
                _logger?.Debug(ComponentName, $"AI chat request failed ({provider}): {safeError}. Falling back to offline chat.");
                return new NpcAiChatResult(
                    NpcAiChatEngine.EvaluateOfflineFreeChat(snapshot, playerMessage, fallbackRoll0To99),
                    usedLiveAi: false,
                    errorReason: safeError);
            }
        }

        private const int MaxResponseBytes = 262144;

        private static string PostJson(string url, string payloadJson, string provider, string apiKey, int timeoutMs)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new InvalidOperationException("Invalid AI endpoint URL scheme; only http and https are allowed.");
            }

            var request = (HttpWebRequest)WebRequest.Create(uri);
            request.Method = "POST";
            request.ContentType = "application/json; charset=utf-8";
            request.Accept = "application/json";
            request.Timeout = timeoutMs;
            request.ReadWriteTimeout = timeoutMs;

            if (provider == "gemini" && !string.IsNullOrWhiteSpace(apiKey))
            {
                request.Headers["x-goog-api-key"] = apiKey.Trim();
            }
            else if ((provider == "openai" || provider == "coarena" || provider == "bansos") && !string.IsNullOrWhiteSpace(apiKey))
            {
                request.Headers[HttpRequestHeader.Authorization] = "Bearer " + apiKey.Trim();
            }

            byte[] bytes = Encoding.UTF8.GetBytes(payloadJson);
            request.ContentLength = bytes.Length;
            using (Stream reqStream = request.GetRequestStream())
            {
                reqStream.Write(bytes, 0, bytes.Length);
            }

            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                using (Stream respStream = response.GetResponseStream())
                {
                    if (respStream == null)
                    {
                        return string.Empty;
                    }

                    return ReadBoundedUtf8(respStream, MaxResponseBytes);
                }
            }
            catch (WebException ex)
            {
                // Always dispose error responses (4xx/5xx) so connection slots are returned immediately.
                ex.Response?.Dispose();
                throw;
            }
        }

        private static string ReadBoundedUtf8(Stream stream, int maxBytes)
        {
            var buffer = new byte[4096];
            using (var ms = new MemoryStream())
            {
                int remaining = maxBytes;
                while (remaining > 0)
                {
                    int toRead = Math.Min(buffer.Length, remaining);
                    int read = stream.Read(buffer, 0, toRead);
                    if (read <= 0)
                    {
                        break;
                    }

                    ms.Write(buffer, 0, read);
                    remaining -= read;
                }

                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        private static string SanitizeErrorMessage(string message, string apiKey)
        {
            if (string.IsNullOrEmpty(message))
            {
                return string.Empty;
            }

            string result = message;
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                string trimmedKey = apiKey.Trim();
                if (trimmedKey.Length > 0)
                {
                    result = result.Replace(trimmedKey, "[REDACTED]");
                    string escapedKey = Uri.EscapeDataString(trimmedKey);
                    if (!string.Equals(escapedKey, trimmedKey, StringComparison.Ordinal))
                    {
                        result = result.Replace(escapedKey, "[REDACTED]");
                    }
                }
            }

            return result;
        }
    }
}
