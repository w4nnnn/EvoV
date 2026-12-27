using System;
using System.Collections.Generic;
using System.Text;

namespace EvoV.UI
{
    public enum EvoVToastTone
    {
        Info = 0,
        Success = 1,
        Warning = 2,
        Danger = 3,
        Accent = 4
    }

    public readonly struct EvoVToastEntry
    {
        public EvoVToastEntry(
            string title,
            string message,
            string badge,
            EvoVToastTone tone,
            bool isImportant,
            int createdAtMs,
            int expiresAtMs)
        {
            Title = title ?? string.Empty;
            Message = message ?? string.Empty;
            Badge = badge ?? string.Empty;
            Tone = tone;
            IsImportant = isImportant;
            CreatedAtMs = createdAtMs;
            ExpiresAtMs = expiresAtMs;
        }

        public string Title { get; }
        public string Message { get; }
        public string Badge { get; }
        public EvoVToastTone Tone { get; }
        public bool IsImportant { get; }
        public int CreatedAtMs { get; }
        public int ExpiresAtMs { get; }

        public float ComputeRemainingFraction(int nowMs)
        {
            int total = ExpiresAtMs - CreatedAtMs;
            if (total <= 0)
            {
                return 0f;
            }

            int remaining = ExpiresAtMs - nowMs;
            if (remaining <= 0)
            {
                return 0f;
            }

            if (remaining >= total)
            {
                return 1f;
            }

            return (float)remaining / total;
        }

        public float ComputeAlphaFactor(int nowMs, int fadeOutMs = 350)
        {
            int remaining = ExpiresAtMs - nowMs;
            if (remaining <= 0)
            {
                return 0f;
            }

            if (fadeOutMs <= 0 || remaining >= fadeOutMs)
            {
                return 1f;
            }

            return (float)remaining / fadeOutMs;
        }
    }

    /// <summary>
    /// Parses legacy GTA V ticker strings (e.g. <c>~g~Dynasty 8: Sewa dibayar $850.~s~</c>)
    /// into a structured staggered 2-panel toast (<c>Title</c>, <c>Body</c>, <c>Badge</c>, and <c>Tone</c>).
    /// </summary>
    public static class EvoVToastParser
    {
        public static void Parse(string rawMessage, out EvoVToastTone tone, out string cleanMessage)
        {
            tone = EvoVToastTone.Info;
            if (string.IsNullOrWhiteSpace(rawMessage))
            {
                cleanMessage = string.Empty;
                return;
            }

            bool toneDetected = false;
            var sb = new StringBuilder(rawMessage.Length);
            bool lastWasSpace = true;

            for (int i = 0; i < rawMessage.Length; i++)
            {
                char c = rawMessage[i];
                if (c == '~')
                {
                    int close = rawMessage.IndexOf('~', i + 1);
                    if (close > i + 1 && (close - i) <= 4)
                    {
                        if (!toneDetected && close == i + 2)
                        {
                            char code = char.ToLowerInvariant(rawMessage[i + 1]);
                            if (TryMapToneCode(code, out EvoVToastTone mapped))
                            {
                                tone = mapped;
                                toneDetected = true;
                            }
                        }

                        if (close == i + 2 && char.ToLowerInvariant(rawMessage[i + 1]) == 'n')
                        {
                            if (!lastWasSpace)
                            {
                                sb.Append(' ');
                                lastWasSpace = true;
                            }
                        }

                        i = close;
                        continue;
                    }
                }

                // Normalize typographic dashes/newlines so GTA V ChaletLondon renders cleanly.
                if (c == '\u2014' || c == '\u2013')
                {
                    c = '-';
                }
                else if (c == '\r' || c == '\n' || c == '\t')
                {
                    c = ' ';
                }

                if (c == ' ')
                {
                    if (!lastWasSpace)
                    {
                        sb.Append(' ');
                        lastWasSpace = true;
                    }
                }
                else
                {
                    sb.Append(c);
                    lastWasSpace = false;
                }
            }

            cleanMessage = sb.ToString().Trim();
        }

        public static void ParseStructured(
            string rawMessage,
            out EvoVToastTone tone,
            out string title,
            out string body,
            out string badge)
        {
            Parse(rawMessage, out tone, out string clean);
            SplitTitleAndBody(clean, tone, out title, out body);
            badge = ResolveBadge(body, tone);
        }

        public static void SplitTitleAndBody(
            string cleanMessage,
            EvoVToastTone tone,
            out string title,
            out string body)
        {
            if (string.IsNullOrEmpty(cleanMessage))
            {
                title = string.Empty;
                body = string.Empty;
                return;
            }

            int colonIdx = cleanMessage.IndexOf(':');
            if (colonIdx >= 2 && colonIdx <= 22 && colonIdx + 2 < cleanMessage.Length)
            {
                string prefix = cleanMessage.Substring(0, colonIdx).Trim();
                string rest = cleanMessage.Substring(colonIdx + 1).Trim();
                if (prefix.Length >= 2 &&
                    rest.Length >= 2 &&
                    ContainsLetter(prefix) &&
                    prefix.IndexOf('(') < 0 &&
                    prefix.IndexOf('[') < 0)
                {
                    title = prefix.ToUpperInvariant();
                    body = rest;
                    return;
                }
            }

            title = ResolveDefaultTitle(tone);
            body = cleanMessage;
        }

        public static string ResolveBadge(string body, EvoVToastTone tone)
        {
            if (TryExtractCurrencyToken(body, out string amountToken))
            {
                return amountToken;
            }

            switch (tone)
            {
                case EvoVToastTone.Success: return "OK";
                case EvoVToastTone.Warning: return "WARN";
                case EvoVToastTone.Danger: return "ALERT";
                case EvoVToastTone.Accent: return "NEW";
                default: return "INFO";
            }
        }

        private static string ResolveDefaultTitle(EvoVToastTone tone)
        {
            switch (tone)
            {
                case EvoVToastTone.Success: return "BERHASIL";
                case EvoVToastTone.Warning: return "PERINGATAN";
                case EvoVToastTone.Danger: return "BAHAYA";
                case EvoVToastTone.Accent: return "NOTIFIKASI";
                default: return "INFO";
            }
        }

        private static bool ContainsLetter(string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                if (char.IsLetter(value[i]))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryExtractCurrencyToken(string text, out string token)
        {
            token = string.Empty;
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            int dollarIdx = text.IndexOf('$');
            while (dollarIdx >= 0 && dollarIdx + 1 < text.Length)
            {
                if (char.IsDigit(text[dollarIdx + 1]))
                {
                    int start = dollarIdx;
                    if (start > 0 && (text[start - 1] == '+' || text[start - 1] == '-'))
                    {
                        start--;
                    }

                    int end = dollarIdx + 1;
                    while (end < text.Length && (char.IsDigit(text[end]) || text[end] == ','))
                    {
                        end++;
                    }

                    while (end > dollarIdx + 1 && text[end - 1] == ',')
                    {
                        end--;
                    }

                    if (end > dollarIdx + 1)
                    {
                        token = text.Substring(start, end - start);
                        return true;
                    }
                }

                dollarIdx = text.IndexOf('$', dollarIdx + 1);
            }

            return false;
        }

        private static bool TryMapToneCode(char code, out EvoVToastTone tone)
        {
            switch (code)
            {
                case 'g':
                    tone = EvoVToastTone.Success;
                    return true;
                case 'r':
                    tone = EvoVToastTone.Danger;
                    return true;
                case 'y':
                case 'o':
                    tone = EvoVToastTone.Warning;
                    return true;
                case 'p':
                case 'q':
                    tone = EvoVToastTone.Accent;
                    return true;
                case 'b':
                    tone = EvoVToastTone.Info;
                    return true;
                default:
                    tone = EvoVToastTone.Info;
                    return false;
            }
        }
    }

    /// <summary>
    /// Bounded, deduplicating in-memory feed for centralized EvoV staggered 2-panel Borderless Sharp Shard toasts.
    /// Pure C# (no GTA dependency) so all queue rules are unit-tested.
    /// </summary>
    public sealed class EvoVToastFeed
    {
        public const int MaxVisibleToasts = 3;
        public const int DefaultDurationMs = 4200;
        public const int ImportantDurationMs = 5800;

        private readonly List<EvoVToastEntry> _entries = new List<EvoVToastEntry>(MaxVisibleToasts + 1);

        public IReadOnlyList<EvoVToastEntry> Entries => _entries;

        public void Post(string rawMessage, bool isImportant, int nowMs)
        {
            EvoVToastParser.ParseStructured(
                rawMessage,
                out EvoVToastTone tone,
                out string title,
                out string body,
                out string badge);
            PostParsed(title, body, badge, tone, isImportant, nowMs);
        }

        public void Post(string message, EvoVToastTone tone, bool isImportant, int nowMs)
        {
            EvoVToastParser.Parse(message, out _, out string clean);
            EvoVToastParser.SplitTitleAndBody(clean, tone, out string title, out string body);
            string badge = EvoVToastParser.ResolveBadge(body, tone);
            PostParsed(title, body, badge, tone, isImportant, nowMs);
        }

        public void PostStructured(
            string title,
            string body,
            string badge,
            EvoVToastTone tone,
            bool isImportant,
            int nowMs)
        {
            string cleanTitle = string.IsNullOrWhiteSpace(title) ? "NOTIFIKASI" : title.Trim().ToUpperInvariant();
            string cleanBody = body != null ? body.Trim() : string.Empty;
            string cleanBadge = string.IsNullOrWhiteSpace(badge)
                ? EvoVToastParser.ResolveBadge(cleanBody, tone)
                : badge.Trim();
            PostParsed(cleanTitle, cleanBody, cleanBadge, tone, isImportant, nowMs);
        }

        public void PruneExpired(int nowMs)
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                if (nowMs >= _entries[i].ExpiresAtMs)
                {
                    _entries.RemoveAt(i);
                }
            }
        }

        public void Clear()
        {
            _entries.Clear();
        }

        private void PostParsed(
            string title,
            string body,
            string badge,
            EvoVToastTone tone,
            bool isImportant,
            int nowMs)
        {
            if (string.IsNullOrEmpty(body))
            {
                return;
            }

            PruneExpired(nowMs);

            int duration = isImportant ? ImportantDurationMs : DefaultDurationMs;
            int expiresAt = nowMs + duration;

            // Deduplicate identical active message by refreshing its lifetime and promoting to top.
            for (int i = 0; i < _entries.Count; i++)
            {
                if (string.Equals(_entries[i].Title, title, StringComparison.Ordinal) &&
                    string.Equals(_entries[i].Message, body, StringComparison.Ordinal))
                {
                    _entries.RemoveAt(i);
                    break;
                }
            }

            _entries.Insert(0, new EvoVToastEntry(title, body, badge, tone, isImportant, nowMs, expiresAt));

            while (_entries.Count > MaxVisibleToasts)
            {
                _entries.RemoveAt(_entries.Count - 1);
            }
        }
    }
}
