using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace EvoV.Overlay
{
    /// <summary>
    /// Immutable snapshot of one general notification toast (top-right stack).
    /// </summary>
    public readonly struct OverlayToastItem
    {
        public OverlayToastItem(
            string id,
            string title,
            string message,
            string badge,
            string tone,
            float remaining,
            float alpha,
            bool important)
        {
            Id = id ?? string.Empty;
            Title = title ?? string.Empty;
            Message = message ?? string.Empty;
            Badge = badge ?? string.Empty;
            Tone = string.IsNullOrEmpty(tone) ? "info" : tone;
            Remaining = Clamp01(remaining);
            Alpha = Clamp01(alpha);
            Important = important;
        }

        public string Id { get; }
        public string Title { get; }
        public string Message { get; }
        public string Badge { get; }
        public string Tone { get; }
        public float Remaining { get; }
        public float Alpha { get; }
        public bool Important { get; }

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f) return 0f;
            return value >= 1f ? 1f : value;
        }
    }

    /// <summary>
    /// Immutable snapshot of one inventory item feedback toast (bottom-center stack).
    /// </summary>
    public readonly struct OverlayItemToast
    {
        public OverlayItemToast(
            string id,
            string defName,
            string label,
            string icon,
            string kind,
            string actionBadge,
            string detailText,
            int count,
            float alpha)
        {
            Id = id ?? string.Empty;
            DefName = defName ?? string.Empty;
            Label = label ?? string.Empty;
            Icon = icon ?? string.Empty;
            Kind = string.IsNullOrEmpty(kind) ? "used" : kind;
            ActionBadge = actionBadge ?? string.Empty;
            DetailText = detailText ?? string.Empty;
            Count = count < 1 ? 1 : count;
            Alpha = Clamp01(alpha);
        }

        public string Id { get; }
        public string DefName { get; }
        public string Label { get; }
        public string Icon { get; }
        public string Kind { get; }
        public string ActionBadge { get; }
        public string DetailText { get; }
        public int Count { get; }
        public float Alpha { get; }

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f) return 0f;
            return value >= 1f ? 1f : value;
        }
    }

    /// <summary>
    /// Immutable snapshot of an active timed item/reload progress bar.
    /// </summary>
    public readonly struct OverlayActionProgress
    {
        public OverlayActionProgress(bool active, string label, string icon, float progress, int durationMs = 0)
        {
            Active = active;
            Label = label ?? string.Empty;
            Icon = icon ?? string.Empty;
            Progress = Clamp01(progress);
            DurationMs = durationMs > 0 ? durationMs : 0;
        }

        public bool Active { get; }
        public string Label { get; }
        public string Icon { get; }
        public float Progress { get; }
        public int DurationMs { get; }

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f) return 0f;
            return value >= 1f ? 1f : value;
        }
    }

    /// <summary>
    /// Immutable snapshot of one slot in the bottom-center Tab hotbar peek strip (1..5).
    /// </summary>
    public readonly struct OverlayHotbarPeekSlot
    {
        public OverlayHotbarPeekSlot(
            int key,
            string defName,
            string label,
            string icon,
            string badge,
            bool isMoney,
            bool isEquipped)
        {
            Key = key;
            DefName = defName ?? string.Empty;
            Label = label ?? string.Empty;
            Icon = icon ?? string.Empty;
            Badge = badge ?? string.Empty;
            IsMoney = isMoney;
            IsEquipped = isEquipped;
        }

        public int Key { get; }
        public string DefName { get; }
        public string Label { get; }
        public string Icon { get; }
        public string Badge { get; }
        public bool IsMoney { get; }
        public bool IsEquipped { get; }
    }

    /// <summary>
    /// Immutable snapshot of the passive bottom-center Cashier Shift HUD dock.
    /// </summary>
    public readonly struct OverlayCashierShiftHud
    {
        public OverlayCashierShiftHud(
            bool active,
            string storeName,
            bool isNightShift,
            int nightBonus,
            string statusLine,
            int wagesEarned,
            int tipsEarned,
            int customersServed,
            int currentStreak)
        {
            Active = active;
            StoreName = storeName ?? string.Empty;
            IsNightShift = isNightShift;
            NightBonus = nightBonus > 0 ? nightBonus : 0;
            StatusLine = statusLine ?? string.Empty;
            WagesEarned = wagesEarned > 0 ? wagesEarned : 0;
            TipsEarned = tipsEarned > 0 ? tipsEarned : 0;
            CustomersServed = customersServed > 0 ? customersServed : 0;
            CurrentStreak = currentStreak > 0 ? currentStreak : 0;
        }

        public bool Active { get; }
        public string StoreName { get; }
        public bool IsNightShift { get; }
        public int NightBonus { get; }
        public string StatusLine { get; }
        public int WagesEarned { get; }
        public int TipsEarned { get; }
        public int CustomersServed { get; }
        public int CurrentStreak { get; }
    }

    /// <summary>
    /// Immutable snapshot of live SurvivalHud data broadcast over the local WebSocket bridge
    /// to the Ultralight + React HUD overlay.
    /// </summary>
    public readonly struct OverlayHudSnapshot
    {
        public OverlayHudSnapshot(
            bool visible,
            bool isSandboxActive,
            float health,
            float armor,
            float hunger,
            float thirst,
            float energy,
            int cash,
            int bank,
            string street,
            string zone,
            string compass,
            bool inVehicle,
            int speedKmh,
            string gear,
            float engine,
            float fuel,
            int enginePercent,
            int fuelPercent,
            string boloTag,
            string boloText,
            string boloSeverity,
            float vitalsAlpha,
            float moneyAlpha,
            float streetAlpha,
            int wantedLevel = 0,
            IReadOnlyList<OverlayToastItem> toasts = null,
            IReadOnlyList<OverlayItemToast> itemToasts = null,
            int itemToastLift = 0,
            OverlayActionProgress actionProgress = default,
            float hotbarPeekAlpha = 0f,
            IReadOnlyList<OverlayHotbarPeekSlot> hotbarPeekSlots = null,
            string contextPrompt = "",
            OverlayCashierShiftHud cashierShiftHud = default)
        {
            Visible = visible;
            IsSandboxActive = isSandboxActive;
            Health = Clamp01(health);
            Armor = Clamp01(armor);
            Hunger = Clamp01(hunger);
            Thirst = Clamp01(thirst);
            Energy = Clamp01(energy);
            Cash = cash;
            Bank = bank;
            Street = street ?? string.Empty;
            Zone = zone ?? string.Empty;
            Compass = compass ?? "N";
            InVehicle = inVehicle;
            SpeedKmh = speedKmh < 0 ? 0 : speedKmh;
            Gear = string.IsNullOrEmpty(gear) ? "N" : gear;
            Engine = Clamp01(engine);
            Fuel = Clamp01(fuel);
            EnginePercent = ClampInt(enginePercent, 0, 100);
            FuelPercent = ClampInt(fuelPercent, 0, 100);
            BoloTag = boloTag ?? string.Empty;
            BoloText = boloText ?? string.Empty;
            BoloSeverity = string.IsNullOrEmpty(boloSeverity) ? "none" : boloSeverity;
            VitalsAlpha = Clamp01(vitalsAlpha);
            MoneyAlpha = Clamp01(moneyAlpha);
            StreetAlpha = Clamp01(streetAlpha);
            WantedLevel = ClampInt(wantedLevel, 0, 5);
            Toasts = toasts;
            ItemToasts = itemToasts;
            ItemToastLift = ClampInt(itemToastLift, 0, 2);
            ActionProgress = actionProgress;
            HotbarPeekAlpha = Clamp01(hotbarPeekAlpha);
            HotbarPeekSlots = hotbarPeekSlots;
            ContextPrompt = contextPrompt ?? string.Empty;
            CashierShiftHud = cashierShiftHud;
        }

        public bool Visible { get; }
        public bool IsSandboxActive { get; }
        public string ContextPrompt { get; }
        public OverlayCashierShiftHud CashierShiftHud { get; }
        public float Health { get; }
        public float Armor { get; }
        public float Hunger { get; }
        public float Thirst { get; }
        public float Energy { get; }
        public int Cash { get; }
        public int Bank { get; }
        public string Street { get; }
        public string Zone { get; }
        public string Compass { get; }
        public bool InVehicle { get; }
        public int SpeedKmh { get; }
        public string Gear { get; }
        public float Engine { get; }
        public float Fuel { get; }
        public int EnginePercent { get; }
        public int FuelPercent { get; }
        public string BoloTag { get; }
        public string BoloText { get; }
        public string BoloSeverity { get; }
        public float VitalsAlpha { get; }
        public float MoneyAlpha { get; }
        public float StreetAlpha { get; }
        public int WantedLevel { get; }
        public IReadOnlyList<OverlayToastItem> Toasts { get; }
        public IReadOnlyList<OverlayItemToast> ItemToasts { get; }
        public int ItemToastLift { get; }
        public OverlayActionProgress ActionProgress { get; }
        public float HotbarPeekAlpha { get; }
        public IReadOnlyList<OverlayHotbarPeekSlot> HotbarPeekSlots { get; }

        public static OverlayHudSnapshot Hidden(bool isSandboxActive)
        {
            return new OverlayHudSnapshot(
                visible: false,
                isSandboxActive: isSandboxActive,
                health: 1f,
                armor: 0f,
                hunger: 1f,
                thirst: 1f,
                energy: 1f,
                cash: 0,
                bank: 0,
                street: string.Empty,
                zone: string.Empty,
                compass: "N",
                inVehicle: false,
                speedKmh: 0,
                gear: "N",
                engine: 1f,
                fuel: 1f,
                enginePercent: 100,
                fuelPercent: 100,
                boloTag: string.Empty,
                boloText: string.Empty,
                boloSeverity: "none",
                vitalsAlpha: 0f,
                moneyAlpha: 0f,
                streetAlpha: 0f,
                wantedLevel: 0);
        }

        public string ToJson()
        {
            var sb = new StringBuilder(512);
            sb.Append("{\"type\":\"hud_state\"");
            sb.Append(",\"visible\":").Append(Visible ? "true" : "false");
            sb.Append(",\"sandbox\":").Append(IsSandboxActive ? "true" : "false");
            sb.Append(",\"wantedLevel\":").Append(WantedLevel.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"vitals\":{");
            sb.Append("\"health\":").Append(FormatFloat(Health));
            sb.Append(",\"armor\":").Append(FormatFloat(Armor));
            sb.Append(",\"hunger\":").Append(FormatFloat(Hunger));
            sb.Append(",\"thirst\":").Append(FormatFloat(Thirst));
            sb.Append(",\"energy\":").Append(FormatFloat(Energy));
            sb.Append('}');
            sb.Append(",\"money\":{");
            sb.Append("\"cash\":").Append(Cash.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"bank\":").Append(Bank.ToString(CultureInfo.InvariantCulture));
            sb.Append('}');
            sb.Append(",\"location\":{");
            sb.Append("\"street\":");
            AppendJsonString(sb, Street);
            sb.Append(",\"zone\":");
            AppendJsonString(sb, Zone);
            sb.Append(",\"compass\":");
            AppendJsonString(sb, Compass);
            sb.Append('}');
            sb.Append(",\"vehicle\":{");
            sb.Append("\"inVehicle\":").Append(InVehicle ? "true" : "false");
            sb.Append(",\"speedKmh\":").Append(SpeedKmh.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"gear\":");
            AppendJsonString(sb, Gear);
            sb.Append(",\"engine\":").Append(FormatFloat(Engine));
            sb.Append(",\"fuel\":").Append(FormatFloat(Fuel));
            sb.Append(",\"enginePercent\":").Append(EnginePercent.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"fuelPercent\":").Append(FuelPercent.ToString(CultureInfo.InvariantCulture));
            sb.Append('}');
            sb.Append(",\"bolo\":{");
            sb.Append("\"tag\":");
            AppendJsonString(sb, BoloTag);
            sb.Append(",\"text\":");
            AppendJsonString(sb, BoloText);
            sb.Append(",\"severity\":");
            AppendJsonString(sb, BoloSeverity);
            sb.Append('}');
            sb.Append(",\"alpha\":{");
            sb.Append("\"vitals\":").Append(FormatFloat(VitalsAlpha));
            sb.Append(",\"money\":").Append(FormatFloat(MoneyAlpha));
            sb.Append(",\"street\":").Append(FormatFloat(StreetAlpha));
            sb.Append('}');

            sb.Append(",\"itemToastLift\":").Append(ItemToastLift.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"toasts\":[");
            if (Toasts != null && Toasts.Count > 0)
            {
                for (int i = 0; i < Toasts.Count; i++)
                {
                    OverlayToastItem t = Toasts[i];
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"id\":");
                    AppendJsonString(sb, t.Id);
                    sb.Append(",\"title\":");
                    AppendJsonString(sb, t.Title);
                    sb.Append(",\"message\":");
                    AppendJsonString(sb, t.Message);
                    sb.Append(",\"badge\":");
                    AppendJsonString(sb, t.Badge);
                    sb.Append(",\"tone\":");
                    AppendJsonString(sb, t.Tone);
                    sb.Append(",\"remaining\":").Append(FormatFloat2(t.Remaining));
                    sb.Append(",\"alpha\":").Append(FormatFloat2(t.Alpha));
                    sb.Append(",\"important\":").Append(t.Important ? "true" : "false");
                    sb.Append('}');
                }
            }
            sb.Append(']');

            sb.Append(",\"itemToasts\":[");
            if (ItemToasts != null && ItemToasts.Count > 0)
            {
                for (int i = 0; i < ItemToasts.Count; i++)
                {
                    OverlayItemToast it = ItemToasts[i];
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"id\":");
                    AppendJsonString(sb, it.Id);
                    sb.Append(",\"defName\":");
                    AppendJsonString(sb, it.DefName);
                    sb.Append(",\"label\":");
                    AppendJsonString(sb, it.Label);
                    sb.Append(",\"icon\":");
                    AppendJsonString(sb, it.Icon);
                    sb.Append(",\"kind\":");
                    AppendJsonString(sb, it.Kind);
                    sb.Append(",\"actionBadge\":");
                    AppendJsonString(sb, it.ActionBadge);
                    sb.Append(",\"detailText\":");
                    AppendJsonString(sb, it.DetailText);
                    sb.Append(",\"count\":").Append(it.Count.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"alpha\":").Append(FormatFloat2(it.Alpha));
                    sb.Append('}');
                }
            }
            sb.Append(']');

            sb.Append(",\"actionProgress\":");
            if (ActionProgress.Active)
            {
                sb.Append("{\"active\":true,\"label\":");
                AppendJsonString(sb, ActionProgress.Label);
                sb.Append(",\"icon\":");
                AppendJsonString(sb, ActionProgress.Icon);
                sb.Append(",\"progress\":").Append(FormatFloat(ActionProgress.Progress));
                sb.Append(",\"durationMs\":").Append(ActionProgress.DurationMs.ToString(CultureInfo.InvariantCulture));
                sb.Append('}');
            }
            else
            {
                sb.Append("null");
            }

            sb.Append(",\"hotbarPeek\":");
            if (HotbarPeekAlpha > 0.01f && HotbarPeekSlots != null && HotbarPeekSlots.Count > 0)
            {
                sb.Append("{\"alpha\":").Append(FormatFloat2(HotbarPeekAlpha));
                sb.Append(",\"slots\":[");
                for (int i = 0; i < HotbarPeekSlots.Count; i++)
                {
                    OverlayHotbarPeekSlot s = HotbarPeekSlots[i];
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"key\":").Append(s.Key.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"defName\":");
                    AppendJsonString(sb, s.DefName);
                    sb.Append(",\"label\":");
                    AppendJsonString(sb, s.Label);
                    sb.Append(",\"icon\":");
                    AppendJsonString(sb, s.Icon);
                    sb.Append(",\"badge\":");
                    AppendJsonString(sb, s.Badge);
                    sb.Append(",\"isMoney\":").Append(s.IsMoney ? "true" : "false");
                    sb.Append(",\"isEquipped\":").Append(s.IsEquipped ? "true" : "false");
                    sb.Append('}');
                }
                sb.Append("]}");
            }
            else
            {
                sb.Append("null");
            }

            if (!string.IsNullOrEmpty(ContextPrompt))
            {
                sb.Append(",\"contextPrompt\":");
                AppendJsonString(sb, ContextPrompt);
            }

            sb.Append(",\"cashierShiftHud\":");
            if (CashierShiftHud.Active)
            {
                sb.Append("{\"storeName\":");
                AppendJsonString(sb, CashierShiftHud.StoreName);
                sb.Append(",\"isNightShift\":").Append(CashierShiftHud.IsNightShift ? "true" : "false");
                sb.Append(",\"nightBonus\":").Append(CashierShiftHud.NightBonus.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"statusLine\":");
                AppendJsonString(sb, CashierShiftHud.StatusLine);
                sb.Append(",\"wagesEarned\":").Append(CashierShiftHud.WagesEarned.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"tipsEarned\":").Append(CashierShiftHud.TipsEarned.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"customersServed\":").Append(CashierShiftHud.CustomersServed.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"currentStreak\":").Append(CashierShiftHud.CurrentStreak.ToString(CultureInfo.InvariantCulture));
                sb.Append('}');
            }
            else
            {
                sb.Append("null");
            }

            sb.Append('}');
            return sb.ToString();
        }

        private static string FormatFloat2(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return "0";
            }

            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static string FormatFloat(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return "0";
            }

            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
            {
                return 0f;
            }

            return value >= 1f ? 1f : value;
        }

        private static int ClampInt(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        public static void AppendJsonString(StringBuilder sb, string value)
        {
            sb.Append('"');
            if (!string.IsNullOrEmpty(value))
            {
                for (int i = 0; i < value.Length; i++)
                {
                    char c = value[i];
                    switch (c)
                    {
                        case '"': sb.Append("\\\""); break;
                        case '\\': sb.Append("\\\\"); break;
                        case '\b': sb.Append("\\b"); break;
                        case '\f': sb.Append("\\f"); break;
                        case '\n': sb.Append("\\n"); break;
                        case '\r': sb.Append("\\r"); break;
                        case '\t': sb.Append("\\t"); break;
                        default:
                            if (c < 0x20)
                            {
                                sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                            }
                            else
                            {
                                sb.Append(c);
                            }
                            break;
                    }
                }
            }
            sb.Append('"');
        }

        public static bool TryReadJsonString(string json, string key, out string value)
        {
            value = null;
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(key))
            {
                return false;
            }

            string token = "\"" + key + "\"";
            int idx = json.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
            {
                return false;
            }

            int pos = idx + token.Length;
            while (pos < json.Length && (json[pos] == ' ' || json[pos] == '\t' || json[pos] == '\r' || json[pos] == '\n'))
            {
                pos++;
            }
            if (pos >= json.Length || json[pos] != ':')
            {
                return false;
            }
            pos++;
            while (pos < json.Length && (json[pos] == ' ' || json[pos] == '\t' || json[pos] == '\r' || json[pos] == '\n'))
            {
                pos++;
            }
            if (pos >= json.Length || json[pos] != '"')
            {
                return false;
            }
            pos++;

            var sb = new StringBuilder();
            while (pos < json.Length)
            {
                char c = json[pos++];
                if (c == '"')
                {
                    value = sb.ToString();
                    return true;
                }
                if (c == '\\')
                {
                    if (pos >= json.Length)
                    {
                        return false;
                    }
                    char esc = json[pos++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (pos + 4 <= json.Length &&
                                int.TryParse(json.Substring(pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                            {
                                sb.Append((char)code);
                                pos += 4;
                            }
                            else
                            {
                                return false;
                            }
                            break;
                        default:
                            sb.Append(esc);
                            break;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }

            return false;
        }

        public static bool TryReadJsonInt(string json, string key, out int value)
        {
            value = 0;
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(key))
            {
                return false;
            }

            string token = "\"" + key + "\"";
            int idx = json.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
            {
                return false;
            }

            int pos = idx + token.Length;
            while (pos < json.Length && (json[pos] == ' ' || json[pos] == '\t' || json[pos] == '\r' || json[pos] == '\n'))
            {
                pos++;
            }
            if (pos >= json.Length || json[pos] != ':')
            {
                return false;
            }
            pos++;
            while (pos < json.Length && (json[pos] == ' ' || json[pos] == '\t' || json[pos] == '\r' || json[pos] == '\n'))
            {
                pos++;
            }

            int start = pos;
            if (pos < json.Length && json[pos] == '-')
            {
                pos++;
            }
            while (pos < json.Length && json[pos] >= '0' && json[pos] <= '9')
            {
                pos++;
            }

            if (pos <= start)
            {
                return false;
            }

            return int.TryParse(
                json.Substring(start, pos - start),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out value);
        }
    }

    /// <summary>
    /// Minimal zero-dependency RFC 6455 WebSocket handshake and framing helpers
    /// compatible with .NET Framework 4.8 and net10.0 tests.
    /// </summary>
    public static class WebSocketProtocol
    {
        private const string Rfc6455MagicGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";

        public static string ComputeAcceptKey(string secWebSocketKey)
        {
            if (string.IsNullOrWhiteSpace(secWebSocketKey))
            {
                throw new ArgumentException("Sec-WebSocket-Key cannot be empty.", nameof(secWebSocketKey));
            }

            string combined = secWebSocketKey.Trim() + Rfc6455MagicGuid;
            byte[] combinedBytes = Encoding.ASCII.GetBytes(combined);
            using (SHA1 sha1 = SHA1.Create())
            {
                byte[] hash = sha1.ComputeHash(combinedBytes);
                return Convert.ToBase64String(hash);
            }
        }

        public static string ExtractHeaderValue(string httpRequest, string headerName)
        {
            if (string.IsNullOrEmpty(httpRequest) || string.IsNullOrEmpty(headerName))
            {
                return null;
            }

            string[] lines = httpRequest.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 1; i < lines.Length; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon <= 0)
                {
                    continue;
                }

                string name = lines[i].Substring(0, colon).Trim();
                if (string.Equals(name, headerName, StringComparison.OrdinalIgnoreCase))
                {
                    return lines[i].Substring(colon + 1).Trim();
                }
            }

            return null;
        }

        public static byte[] EncodeFrame(byte opcode, byte[] payload)
        {
            byte[] data = payload ?? Array.Empty<byte>();
            int len = data.Length;
            int headerLen;
            if (len < 126)
            {
                headerLen = 2;
            }
            else if (len <= ushort.MaxValue)
            {
                headerLen = 4;
            }
            else
            {
                headerLen = 10;
            }

            byte[] frame = new byte[headerLen + len];
            frame[0] = (byte)(0x80 | (opcode & 0x0F));

            if (len < 126)
            {
                frame[1] = (byte)len;
            }
            else if (len <= ushort.MaxValue)
            {
                frame[1] = 126;
                frame[2] = (byte)((len >> 8) & 0xFF);
                frame[3] = (byte)(len & 0xFF);
            }
            else
            {
                frame[1] = 127;
                ulong ulen = (ulong)len;
                for (int i = 0; i < 8; i++)
                {
                    frame[2 + i] = (byte)((ulen >> (56 - i * 8)) & 0xFF);
                }
            }

            if (len > 0)
            {
                Buffer.BlockCopy(data, 0, frame, headerLen, len);
            }

            return frame;
        }

        public static byte[] EncodeTextFrame(string text)
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(text ?? string.Empty);
            return EncodeFrame(0x01, utf8);
        }

        public static void UnmaskInPlace(byte[] buffer, int offset, int length, byte[] maskKey)
        {
            if (buffer == null || maskKey == null || maskKey.Length < 4 || length <= 0)
            {
                return;
            }

            for (int i = 0; i < length; i++)
            {
                buffer[offset + i] = (byte)(buffer[offset + i] ^ maskKey[i & 3]);
            }
        }
    }
}
