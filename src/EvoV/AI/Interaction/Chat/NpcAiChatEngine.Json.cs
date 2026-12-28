using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace EvoV.AI
{
    public static partial class NpcAiChatEngine
    {
        internal static string EscapeJson(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            var sb = new StringBuilder(value.Length + 16);
            for (int i = 0; i < value.Length; i++)
            {
                char ch = value[i];
                switch (ch)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (ch < 32)
                        {
                            sb.Append(' ');
                        }
                        else
                        {
                            sb.Append(ch);
                        }
                        break;
                }
            }

            return sb.ToString();
        }

        internal static string ExtractGeminiResponseText(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return string.Empty;
            }

            if (TryFindJsonPropertyValueStart(json, "parts", 0, out int arrStart, out _) &&
                arrStart < json.Length && json[arrStart] == '[')
            {
                var sb = new StringBuilder(256);
                int i = arrStart + 1;
                while (i < json.Length)
                {
                    while (i < json.Length && (char.IsWhiteSpace(json[i]) || json[i] == ','))
                    {
                        i++;
                    }

                    if (i >= json.Length || json[i] == ']')
                    {
                        break;
                    }

                    if (json[i] == '{')
                    {
                        int objEnd = FindMatchingJsonBrace(json, i, '{', '}');
                        if (objEnd < 0)
                        {
                            break;
                        }

                        string partJson = json.Substring(i, objEnd - i + 1);
                        if (!ExtractJsonBoolProperty(partJson, "thought"))
                        {
                            string partText = ExtractJsonStringProperty(partJson, "text");
                            if (!string.IsNullOrEmpty(partText))
                            {
                                sb.Append(partText);
                            }
                        }

                        i = objEnd + 1;
                    }
                    else if (json[i] == '"')
                    {
                        int endQuote = FindJsonStringEnd(json, i);
                        i = endQuote >= 0 ? endQuote + 1 : json.Length;
                    }
                    else
                    {
                        i++;
                    }
                }

                if (sb.Length > 0)
                {
                    return sb.ToString();
                }
            }

            return ExtractJsonStringProperty(json, "text");
        }

        internal static string ExtractJsonStringProperty(string json, string propertyName)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(propertyName))
            {
                return string.Empty;
            }

            int searchFrom = 0;
            while (TryFindJsonPropertyValueStart(json, propertyName, searchFrom, out int valStart, out int nextSearch))
            {
                if (valStart < json.Length && json[valStart] == '"')
                {
                    return ReadJsonStringLiteral(json, valStart + 1);
                }

                searchFrom = nextSearch > searchFrom ? nextSearch : searchFrom + 1;
            }

            return string.Empty;
        }

        internal static bool ExtractJsonBoolProperty(string json, string propertyName)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(propertyName))
            {
                return false;
            }

            int searchFrom = 0;
            while (TryFindJsonPropertyValueStart(json, propertyName, searchFrom, out int valStart, out int nextSearch))
            {
                if (valStart + 4 <= json.Length &&
                    string.Compare(json, valStart, "true", 0, 4, StringComparison.OrdinalIgnoreCase) == 0 &&
                    (valStart + 4 == json.Length || !char.IsLetterOrDigit(json[valStart + 4])))
                {
                    return true;
                }

                if (valStart + 5 <= json.Length &&
                    string.Compare(json, valStart, "false", 0, 5, StringComparison.OrdinalIgnoreCase) == 0 &&
                    (valStart + 5 == json.Length || !char.IsLetterOrDigit(json[valStart + 5])))
                {
                    return false;
                }

                searchFrom = nextSearch > searchFrom ? nextSearch : searchFrom + 1;
            }

            return false;
        }

        internal static int ExtractJsonIntProperty(string json, string propertyName)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(propertyName))
            {
                return 0;
            }

            int searchFrom = 0;
            while (TryFindJsonPropertyValueStart(json, propertyName, searchFrom, out int valStart, out int nextSearch))
            {
                int pos = valStart;
                while (pos < json.Length && (char.IsWhiteSpace(json[pos]) || json[pos] == '"'))
                {
                    pos++;
                }

                int start = pos;
                if (pos < json.Length && (json[pos] == '-' || json[pos] == '+'))
                {
                    pos++;
                }

                while (pos < json.Length && char.IsDigit(json[pos]))
                {
                    pos++;
                }

                if (pos > start &&
                    int.TryParse(json.Substring(start, pos - start), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                {
                    return parsed;
                }

                searchFrom = nextSearch > searchFrom ? nextSearch : searchFrom + 1;
            }

            return 0;
        }

        private static bool TryFindJsonPropertyValueStart(
            string json,
            string propertyName,
            int startIndex,
            out int valueStart,
            out int nextSearchIndex)
        {
            valueStart = -1;
            nextSearchIndex = json.Length;

            int i = Math.Max(0, startIndex);
            while (i < json.Length)
            {
                if (json[i] != '"')
                {
                    i++;
                    continue;
                }

                int endQuote = FindJsonStringEnd(json, i);
                if (endQuote < 0)
                {
                    return false;
                }

                int after = endQuote + 1;
                while (after < json.Length && char.IsWhiteSpace(json[after]))
                {
                    after++;
                }

                if (after < json.Length && json[after] == ':')
                {
                    int keyLen = endQuote - i - 1;
                    int valPos = after + 1;
                    while (valPos < json.Length && char.IsWhiteSpace(json[valPos]))
                    {
                        valPos++;
                    }

                    if (keyLen == propertyName.Length &&
                        string.Compare(json, i + 1, propertyName, 0, keyLen, StringComparison.OrdinalIgnoreCase) == 0)
                    {
                        valueStart = valPos;
                        nextSearchIndex = valPos < json.Length ? valPos + 1 : json.Length;
                        return true;
                    }

                    i = valPos;
                    continue;
                }

                i = endQuote + 1;
            }

            return false;
        }

        private static int FindJsonStringEnd(string json, int openQuoteIndex)
        {
            int i = openQuoteIndex + 1;
            while (i < json.Length)
            {
                char ch = json[i];
                if (ch == '\\')
                {
                    i += 2;
                    continue;
                }

                if (ch == '"')
                {
                    return i;
                }

                i++;
            }

            return -1;
        }

        private static int FindMatchingJsonBrace(string json, int openIndex, char openChar, char closeChar)
        {
            int depth = 0;
            int i = openIndex;
            while (i < json.Length)
            {
                char ch = json[i];
                if (ch == '"')
                {
                    int endQuote = FindJsonStringEnd(json, i);
                    if (endQuote < 0)
                    {
                        return -1;
                    }

                    i = endQuote + 1;
                    continue;
                }

                if (ch == openChar)
                {
                    depth++;
                }
                else if (ch == closeChar)
                {
                    depth--;
                    if (depth == 0)
                    {
                        return i;
                    }
                }

                i++;
            }

            return -1;
        }

        private static string ReadJsonStringLiteral(string json, int startIndex)
        {
            var sb = new StringBuilder(128);
            int i = startIndex;
            while (i < json.Length)
            {
                char ch = json[i];
                if (ch == '"')
                {
                    return sb.ToString();
                }

                if (ch == '\\' && i + 1 < json.Length)
                {
                    char esc = json[++i];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (i + 4 < json.Length &&
                                int.TryParse(json.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                            {
                                sb.Append((char)code);
                                i += 4;
                            }
                            break;
                        default:
                            sb.Append(esc);
                            break;
                    }
                }
                else
                {
                    sb.Append(ch);
                }

                i++;
            }

            return sb.ToString();
        }
    }
}
