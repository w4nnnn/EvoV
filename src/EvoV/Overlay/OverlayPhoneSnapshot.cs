using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using EvoV.Gangs;
using EvoV.Interiors;
using EvoV.Phone;
using EvoV.Shops;

namespace EvoV.Overlay
{
    /// <summary>
    /// Serializes all EvoV smartphone screens (Home, Messages, SMS Compose, Bank, Settings,
    /// Contacts, Active Call, Dynasty 8 Property/Business, EvoBiz Retail Portal, TurfNet Gangs,
    /// and Incoming SMS Banner) into a compact JSON snapshot for the Ultralight + React overlay.
    /// Keyboard navigation and text input remain owned by PhoneModule/PhoneState in C#.
    /// </summary>
    public static partial class OverlayPhoneSnapshot
    {
        public static bool IsOverlaySupportedScreen(PhoneScreen screen)
        {
            switch (screen)
            {
                case PhoneScreen.Home:
                case PhoneScreen.MessagesInbox:
                case PhoneScreen.MessageDetail:
                case PhoneScreen.SmsCompose:
                case PhoneScreen.Bank:
                case PhoneScreen.Settings:
                case PhoneScreen.ContactsList:
                case PhoneScreen.ContactDetail:
                case PhoneScreen.ActiveCall:
                case PhoneScreen.PropertyList:
                case PhoneScreen.PropertyDetail:
                case PhoneScreen.RetailPortal:
                case PhoneScreen.GangsHub:
                case PhoneScreen.BrowserHome:
                    return true;
                default:
                    return false;
            }
        }

        public static bool IsStage1Screen(PhoneScreen screen)
        {
            switch (screen)
            {
                case PhoneScreen.Home:
                case PhoneScreen.MessagesInbox:
                case PhoneScreen.MessageDetail:
                case PhoneScreen.SmsCompose:
                case PhoneScreen.Bank:
                case PhoneScreen.Settings:
                    return true;
                default:
                    return false;
            }
        }

        public static string BuildHiddenJson(bool isSandboxActive)
        {
            return isSandboxActive
                ? "{\"type\":\"phone_state\",\"sandbox\":true,\"visible\":false,\"landscape\":false,\"interactiveOpen\":false,\"banner\":null}"
                : "{\"type\":\"phone_state\",\"sandbox\":false,\"visible\":false,\"landscape\":false,\"interactiveOpen\":false,\"banner\":null}";
        }

        public static string BuildJson(
            bool isSandboxActive,
            PhoneState state,
            long nowMs,
            string clockText,
            string dayText,
            int bankBalance,
            int cashBalance,
            PropertyService propertyService = null,
            ShopBusinessService businessService = null,
            GangService gangService = null,
            float? playerX = null,
            float? playerY = null,
            int backupSquadSize = 3,
            string weatherName = null,
            string streetName = null,
            string zoneName = null)
        {
            if (state == null)
            {
                return BuildHiddenJson(isSandboxActive);
            }

            bool visible = state.IsOpen && IsOverlaySupportedScreen(state.CurrentScreen);
            PhoneIncomingBanner banner = !state.IsOpen ? state.GetActiveBanner(nowMs) : null;

            if (!visible && banner == null)
            {
                return BuildHiddenJson(isSandboxActive);
            }

            bool landscape = visible && state.IsLandscapeBrowserScreen;
            var sb = new StringBuilder(2048);
            sb.Append("{\"type\":\"phone_state\",\"sandbox\":");
            sb.Append(isSandboxActive ? "true" : "false");
            sb.Append(",\"visible\":");
            sb.Append(visible ? "true" : "false");
            sb.Append(",\"landscape\":");
            sb.Append(landscape ? "true" : "false");
            sb.Append(",\"interactiveOpen\":");
            sb.Append(landscape ? "true" : "false");
            sb.Append(",\"screen\":");
            AppendJsonString(sb, ScreenKey(state.CurrentScreen));
            sb.Append(",\"clock\":");
            AppendJsonString(sb, string.IsNullOrWhiteSpace(clockText) ? "--:--" : clockText);
            sb.Append(",\"day\":");
            AppendJsonString(sb, string.IsNullOrWhiteSpace(dayText) ? "Los Santos" : dayText);
            sb.Append(",\"weather\":");
            AppendJsonString(sb, string.IsNullOrWhiteSpace(weatherName) ? "Clear" : weatherName);
            sb.Append(",\"street\":");
            AppendJsonString(sb, string.IsNullOrWhiteSpace(streetName) ? "Los Santos" : streetName);
            sb.Append(",\"zone\":");
            AppendJsonString(sb, string.IsNullOrWhiteSpace(zoneName) ? "San Andreas" : zoneName);
            sb.Append(",\"wallpaper\":");
            AppendJsonString(sb, WallpaperKey(state.Settings.Wallpaper));
            sb.Append(",\"silentMode\":");
            sb.Append(state.Settings.SilentMode ? "true" : "false");
            sb.Append(",\"airplaneMode\":");
            sb.Append(state.Settings.AirplaneMode ? "true" : "false");
            sb.Append(",\"unreadCount\":");
            sb.Append(state.UnreadCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"bankBalance\":");
            sb.Append(Math.Max(0, bankBalance).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"cashBalance\":");
            sb.Append(Math.Max(0, cashBalance).ToString(CultureInfo.InvariantCulture));

            sb.Append(",\"banner\":");
            if (banner != null)
            {
                sb.Append("{\"sender\":");
                AppendJsonString(sb, banner.Sender);
                sb.Append(",\"preview\":");
                AppendJsonString(sb, banner.Preview);
                sb.Append('}');
            }
            else
            {
                sb.Append("null");
            }

            if (visible)
            {
                switch (state.CurrentScreen)
                {
                    case PhoneScreen.Home:
                        sb.Append(",\"home\":");
                        AppendHomeJson(sb, state, propertyService, businessService, gangService);
                        break;

                    case PhoneScreen.MessagesInbox:
                        sb.Append(",\"inbox\":");
                        AppendInboxJson(sb, state);
                        break;

                    case PhoneScreen.MessageDetail:
                        sb.Append(",\"detail\":");
                        AppendMessageDetailJson(sb, state);
                        break;

                    case PhoneScreen.SmsCompose:
                        sb.Append(",\"compose\":");
                        AppendSmsComposeJson(sb, state);
                        break;

                    case PhoneScreen.Bank:
                        sb.Append(",\"bank\":");
                        AppendBankJson(sb, state);
                        break;

                    case PhoneScreen.Settings:
                        sb.Append(",\"settings\":");
                        AppendSettingsJson(sb, state);
                        break;

                    case PhoneScreen.ContactsList:
                        sb.Append(",\"contacts\":");
                        AppendContactsJson(sb, state);
                        break;

                    case PhoneScreen.ContactDetail:
                        sb.Append(",\"contactDetail\":");
                        AppendContactDetailJson(sb, state);
                        break;

                    case PhoneScreen.ActiveCall:
                        sb.Append(",\"call\":");
                        AppendActiveCallJson(sb, state, nowMs);
                        break;

                    case PhoneScreen.BrowserHome:
                        sb.Append(",\"browserHome\":");
                        AppendBrowserHomeJson(sb, state, propertyService, businessService);
                        break;

                    case PhoneScreen.PropertyList:
                        sb.Append(",\"propertyList\":");
                        AppendPropertyListJson(sb, state, propertyService, businessService, bankBalance, cashBalance);
                        break;

                    case PhoneScreen.PropertyDetail:
                        sb.Append(",\"propertyDetail\":");
                        AppendPropertyDetailJson(sb, state, propertyService);
                        break;

                    case PhoneScreen.RetailPortal:
                        sb.Append(",\"retailPortal\":");
                        AppendRetailPortalJson(sb, state, businessService);
                        break;

                    case PhoneScreen.GangsHub:
                        sb.Append(",\"gangsHub\":");
                        AppendGangsHubJson(sb, state, gangService, playerX, playerY, backupSquadSize);
                        break;
                }
            }

            sb.Append('}');
            return sb.ToString();
        }

        private static void AppendHomeJson(
            StringBuilder sb,
            PhoneState state,
            PropertyService propertyService,
            ShopBusinessService businessService,
            GangService gangService)
        {
            int ownedProps = propertyService != null ? propertyService.GetOwnedCount() : 0;
            int rentedProps = propertyService != null ? propertyService.GetRentedCount() : 0;
            int activeProps = ownedProps + rentedProps;
            int managedShops = state.GetManagedBusinesses(businessService).Count;
            int ownedTurf = gangService != null && gangService.HasGang
                ? gangService.GetOwnedZones(gangService.PlayerGangId).Count
                : 0;
            string gangName = gangService != null && gangService.HasGang
                ? (gangService.GetPlayerGang()?.Name ?? "Gang")
                : string.Empty;

            string selectedTitle;
            string selectedSummary;
            string selectedAccent;
            switch ((PhoneAppId)state.HomeSelectedIndex)
            {
                case PhoneAppId.Messages:
                    selectedTitle = "PESAN";
                    selectedSummary = state.UnreadCount > 0
                        ? $"{state.UnreadCount} pesan belum dibaca"
                        : $"{state.Messages.Count} pesan tersimpan";
                    selectedAccent = "pink";
                    break;
                case PhoneAppId.Bank:
                    selectedTitle = "MAZE BANK";
                    selectedSummary = $"{state.Transactions.Count} riwayat transaksi tercatat";
                    selectedAccent = "success";
                    break;
                case PhoneAppId.Property:
                    selectedTitle = "DYNASTY 8";
                    selectedSummary = activeProps > 0
                        ? $"{ownedProps} milik · {rentedProps} sewa"
                        : "Sewa, beli hunian & bisnis ritel";
                    selectedAccent = "success";
                    break;
                case PhoneAppId.Contacts:
                    selectedTitle = "KONTAK NPC";
                    selectedSummary = state.Contacts.Count > 0
                        ? $"{state.Contacts.Count} kenalan tersimpan (Enter: panggil)"
                        : "Ajak akrab NPC lalu simpan kontaknya";
                    selectedAccent = "matcha";
                    break;
                case PhoneAppId.RetailPortal:
                    selectedTitle = "EVOBIZ.LS";
                    selectedSummary = managedShops > 0
                        ? $"{managedShops} toko aktif  |  Kelola restok & sewa"
                        : "Portal web manajemen toko ritel";
                    selectedAccent = "cyan";
                    break;
                case PhoneAppId.Gangs:
                    selectedTitle = "TURFNET";
                    selectedSummary = !string.IsNullOrEmpty(gangName)
                        ? $"{gangName}  |  {ownedTurf} zona dikuasai"
                        : "Gabung faksi atau bentuk gang baru";
                    selectedAccent = "danger";
                    break;
                default:
                    selectedTitle = "PENGATURAN";
                    selectedSummary = BuildSettingsSummary(state.Settings);
                    selectedAccent = "slate";
                    break;
            }

            sb.Append("{\"selectedIndex\":");
            sb.Append(state.HomeSelectedIndex.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"selectedTitle\":");
            AppendJsonString(sb, selectedTitle);
            sb.Append(",\"selectedSummary\":");
            AppendJsonString(sb, selectedSummary);
            sb.Append(",\"selectedAccent\":");
            AppendJsonString(sb, selectedAccent);
            sb.Append(",\"badges\":{\"messages\":");
            sb.Append(state.UnreadCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"property\":");
            sb.Append(activeProps.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"contacts\":");
            sb.Append(state.Contacts.Count.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"retail\":");
            sb.Append(managedShops.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"gangs\":");
            sb.Append(ownedTurf.ToString(CultureInfo.InvariantCulture));
            sb.Append("}}");
        }

        private static void AppendInboxJson(StringBuilder sb, PhoneState state)
        {
            IReadOnlyList<PhoneMessageThread> threads = state.GetMessageThreads();
            int start = Math.Max(0, Math.Min(state.MessagesScrollOffset, Math.Max(0, threads.Count - 1)));
            int end = Math.Min(threads.Count, start + PhoneState.MessagesVisibleRows);

            sb.Append("{\"selectedIndex\":");
            sb.Append(state.MessagesSelectedIndex.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"scrollOffset\":");
            sb.Append(start.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"totalCount\":");
            sb.Append(threads.Count.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"visibleRows\":");
            sb.Append(PhoneState.MessagesVisibleRows.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"threads\":[");

            for (int i = start; i < end; i++)
            {
                if (i > start) sb.Append(',');
                PhoneMessageThread thread = threads[i];
                PhoneMessage latest = thread.LatestMessage;
                string rawBody = latest != null ? latest.Body : string.Empty;
                string preview = PhoneState.IsOutgoingMessage(latest) ? ("Kamu: " + rawBody) : rawBody;

                sb.Append("{\"index\":");
                sb.Append(i.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"displayName\":");
                AppendJsonString(sb, thread.DisplayName);
                sb.Append(",\"initials\":");
                AppendJsonString(sb, thread.Initials);
                sb.Append(",\"preview\":");
                AppendJsonString(sb, preview);
                sb.Append(",\"timestamp\":");
                AppendJsonString(sb, latest != null ? latest.TimestampText : string.Empty);
                sb.Append(",\"unreadCount\":");
                sb.Append(thread.UnreadCount.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"isContact\":");
                sb.Append(thread.IsContact ? "true" : "false");
                sb.Append(",\"hasWaypoint\":");
                sb.Append(thread.HasWaypoint ? "true" : "false");
                sb.Append('}');
            }

            sb.Append("]}");
        }

        private static void AppendMessageDetailJson(StringBuilder sb, PhoneState state)
        {
            PhoneMessage openMsg = state.GetOpenMessage();
            PhoneNpcContact linkedContact = openMsg != null ? state.FindContactForMessage(openMsg) : null;
            string headerTitle = linkedContact != null
                ? linkedContact.Name
                : (openMsg != null ? PhoneState.NormalizeSenderName(openMsg.Sender) : "PESAN");
            string headerTag = linkedContact != null
                ? (!string.IsNullOrWhiteSpace(linkedContact.PhoneNumber) ? linkedContact.PhoneNumber : (openMsg?.TimestampText ?? string.Empty))
                : (openMsg?.TimestampText ?? string.Empty);

            PhoneMessage wpMsg = openMsg != null ? state.GetThreadWaypointMessage(openMsg) : null;
            bool hasWaypoint = wpMsg != null && wpMsg.HasWaypoint;
            string wpLabel = hasWaypoint
                ? (string.IsNullOrWhiteSpace(wpMsg.WaypointLabel) ? "Tandai Waypoint GPS" : wpMsg.WaypointLabel.Trim())
                : string.Empty;

            var threadBuffer = new List<PhoneMessage>(10);
            if (openMsg != null)
            {
                state.FillThreadMessages(openMsg, threadBuffer, 10);
            }

            sb.Append("{\"found\":");
            sb.Append(openMsg != null ? "true" : "false");
            sb.Append(",\"title\":");
            AppendJsonString(sb, headerTitle);
            sb.Append(",\"tag\":");
            AppendJsonString(sb, headerTag);
            sb.Append(",\"canReply\":");
            sb.Append(linkedContact != null ? "true" : "false");
            sb.Append(",\"hasWaypoint\":");
            sb.Append(hasWaypoint ? "true" : "false");
            sb.Append(",\"waypointLabel\":");
            AppendJsonString(sb, wpLabel);
            sb.Append(",\"inputBuffer\":");
            AppendJsonString(sb, state.InputBuffer ?? string.Empty);
            sb.Append(",\"maxInputLength\":");
            sb.Append(PhoneState.MaxInputLength.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"messages\":[");

            // FillThreadMessages returns newest-first; emit oldest-first for natural top-to-bottom chat flow.
            for (int i = threadBuffer.Count - 1; i >= 0; i--)
            {
                if (i < threadBuffer.Count - 1) sb.Append(',');
                PhoneMessage m = threadBuffer[i];
                bool isOutgoing = PhoneState.IsOutgoingMessage(m);
                sb.Append("{\"id\":");
                sb.Append(m.Id.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"sender\":");
                AppendJsonString(sb, isOutgoing ? "Kamu" : PhoneState.NormalizeSenderName(m.Sender));
                sb.Append(",\"body\":");
                AppendJsonString(sb, string.IsNullOrWhiteSpace(m.Body) ? "..." : m.Body.Trim());
                sb.Append(",\"timestamp\":");
                AppendJsonString(sb, m.TimestampText ?? string.Empty);
                sb.Append(",\"outgoing\":");
                sb.Append(isOutgoing ? "true" : "false");
                sb.Append('}');
            }

            sb.Append("]}");
        }

        private static void AppendSmsComposeJson(StringBuilder sb, PhoneState state)
        {
            PhoneNpcContact contact = state.FindContact(state.SmsComposeContactId);
            string targetName = contact != null && !string.IsNullOrWhiteSpace(contact.Name) ? contact.Name : "Kontak";
            string targetNum = contact != null && !string.IsNullOrWhiteSpace(contact.PhoneNumber) ? contact.PhoneNumber : string.Empty;
            PhoneMessage latest = state.GetLatestMessageForContact(state.SmsComposeContactId);

            sb.Append("{\"targetName\":");
            AppendJsonString(sb, targetName);
            sb.Append(",\"targetNumber\":");
            AppendJsonString(sb, targetNum);
            sb.Append(",\"inputBuffer\":");
            AppendJsonString(sb, state.InputBuffer ?? string.Empty);
            sb.Append(",\"maxInputLength\":");
            sb.Append(PhoneState.MaxInputLength.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"latestMessage\":");
            if (latest != null)
            {
                sb.Append("{\"sender\":");
                AppendJsonString(sb, latest.Sender ?? string.Empty);
                sb.Append(",\"timestamp\":");
                AppendJsonString(sb, latest.TimestampText ?? string.Empty);
                sb.Append(",\"body\":");
                AppendJsonString(sb, latest.Body ?? string.Empty);
                sb.Append('}');
            }
            else
            {
                sb.Append("null");
            }
            sb.Append('}');
        }

        private static void AppendBankJson(StringBuilder sb, PhoneState state)
        {
            int total = state.Transactions.Count;
            int start = Math.Max(0, Math.Min(state.BankScrollOffset, Math.Max(0, total - 1)));
            int end = Math.Min(total, start + PhoneState.BankVisibleRows);

            sb.Append("{\"scrollOffset\":");
            sb.Append(start.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"totalCount\":");
            sb.Append(total.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"visibleRows\":");
            sb.Append(PhoneState.BankVisibleRows.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"transactions\":[");

            for (int i = start; i < end; i++)
            {
                if (i > start) sb.Append(',');
                BankTransactionEntry tx = state.Transactions[i];
                sb.Append("{\"id\":");
                sb.Append(tx.Id.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"title\":");
                AppendJsonString(sb, tx.Title ?? string.Empty);
                sb.Append(",\"delta\":");
                sb.Append(tx.Delta.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"timestamp\":");
                AppendJsonString(sb, tx.TimestampText ?? string.Empty);
                sb.Append('}');
            }

            sb.Append("]}");
        }

        private static void AppendSettingsJson(StringBuilder sb, PhoneState state)
        {
            sb.Append("{\"selectedIndex\":");
            sb.Append(state.SettingsSelectedIndex.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"silentMode\":");
            sb.Append(state.Settings.SilentMode ? "true" : "false");
            sb.Append(",\"airplaneMode\":");
            sb.Append(state.Settings.AirplaneMode ? "true" : "false");
            sb.Append(",\"wallpaperName\":");
            AppendJsonString(sb, PhoneLabels.WallpaperName(state.Settings.Wallpaper));
            sb.Append(",\"toneName\":");
            AppendJsonString(sb, PhoneLabels.ToneName(state.Settings.Tone));
            sb.Append('}');
        }

        private static void AppendContactsJson(StringBuilder sb, PhoneState state)
        {
            int total = state.Contacts.Count;
            int start = Math.Max(0, Math.Min(state.ContactsScrollOffset, Math.Max(0, total - 1)));
            int end = Math.Min(total, start + PhoneState.ContactsVisibleRows);

            sb.Append("{\"selectedIndex\":");
            sb.Append(state.ContactsSelectedIndex.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"totalCount\":");
            sb.Append(total.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"items\":[");

            for (int i = start; i < end; i++)
            {
                if (i > start) sb.Append(',');
                PhoneNpcContact c = state.Contacts[i];
                sb.Append("{\"index\":");
                sb.Append(i.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"name\":");
                AppendJsonString(sb, string.IsNullOrWhiteSpace(c.Name) ? "Warga" : c.Name);
                sb.Append(",\"occupation\":");
                AppendJsonString(sb, string.IsNullOrWhiteSpace(c.Occupation) ? "Lokal" : c.Occupation);
                sb.Append(",\"phoneNumber\":");
                AppendJsonString(sb, string.IsNullOrWhiteSpace(c.PhoneNumber) ? "555-0000" : c.PhoneNumber);
                sb.Append(",\"relationshipStage\":");
                sb.Append(c.RelationshipStage.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"trustScore\":");
                sb.Append(c.TrustScore.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"affectionScore\":");
                sb.Append(c.AffectionScore.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"memorySummary\":");
                AppendJsonString(sb, c.MemorySummary ?? string.Empty);
                sb.Append('}');
            }

            sb.Append("]}");
        }

        private static void AppendContactDetailJson(StringBuilder sb, PhoneState state)
        {
            PhoneNpcContact c = state.ContactsSelectedIndex >= 0 && state.ContactsSelectedIndex < state.Contacts.Count
                ? state.Contacts[state.ContactsSelectedIndex]
                : null;

            sb.Append("{\"selectedActionIndex\":");
            sb.Append(state.ContactDetailActionIndex.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"name\":");
            AppendJsonString(sb, c != null && !string.IsNullOrWhiteSpace(c.Name) ? c.Name : "Warga");
            sb.Append(",\"occupation\":");
            AppendJsonString(sb, c != null && !string.IsNullOrWhiteSpace(c.Occupation) ? c.Occupation : "Lokal");
            sb.Append(",\"phoneNumber\":");
            AppendJsonString(sb, c != null && !string.IsNullOrWhiteSpace(c.PhoneNumber) ? c.PhoneNumber : "555-0000");
            sb.Append(",\"relationshipStage\":");
            sb.Append((c != null ? c.RelationshipStage : 0).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"trustScore\":");
            sb.Append((c != null ? c.TrustScore : 0).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"affectionScore\":");
            sb.Append((c != null ? c.AffectionScore : 0).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"memorySummary\":");
            AppendJsonString(sb, c != null ? (c.MemorySummary ?? string.Empty) : string.Empty);
            sb.Append('}');
        }

        private static void AppendActiveCallJson(StringBuilder sb, PhoneState state, long nowMs)
        {
            PhoneNpcContact contact = state.FindContact(state.ActiveCallContactId);
            string contactName = contact != null && !string.IsNullOrWhiteSpace(contact.Name) ? contact.Name : "Kontak NPC";
            string occupation = contact != null && !string.IsNullOrWhiteSpace(contact.Occupation) ? contact.Occupation : "Warga";
            string phoneNum = contact != null && !string.IsNullOrWhiteSpace(contact.PhoneNumber) ? contact.PhoneNumber : "555-0000";

            string phaseKey;
            string statusText;
            long elapsedSec = 0;
            switch (state.ActiveCallPhase)
            {
                case PhoneCallPhase.Ringing:
                    phaseKey = "ringing";
                    int dots = (int)((nowMs / 400L) % 4L);
                    statusText = "MEMANGGIL" + new string('.', dots);
                    break;
                case PhoneCallPhase.Connected:
                    phaseKey = "connected";
                    elapsedSec = Math.Max(0L, (nowMs - state.ActiveCallConnectedMs) / 1000L);
                    statusText = string.Format(
                        CultureInfo.InvariantCulture,
                        "TERSAMBUNG  {0:00}:{1:00}",
                        elapsedSec / 60L,
                        elapsedSec % 60L);
                    break;
                case PhoneCallPhase.Busy:
                    phaseKey = "busy";
                    statusText = "TIDAK DIANGKAT";
                    break;
                default:
                    phaseKey = "ended";
                    statusText = "PANGGILAN BERAKHIR";
                    break;
            }

            string npcLine;
            if (state.ActiveCallWaitingAi)
            {
                int wDots = (int)((nowMs / 350L) % 4L);
                npcLine = contactName + " sedang berbicara" + new string('.', wDots);
            }
            else if (!string.IsNullOrWhiteSpace(state.ActiveCallLastNpcLine))
            {
                npcLine = state.ActiveCallLastNpcLine;
            }
            else if (state.ActiveCallPhase == PhoneCallPhase.Ringing)
            {
                npcLine = "Menunggu " + contactName + " mengangkat telepon...";
            }
            else
            {
                npcLine = "Sambungan siap.";
            }

            sb.Append("{\"contactName\":");
            AppendJsonString(sb, contactName);
            sb.Append(",\"occupation\":");
            AppendJsonString(sb, occupation);
            sb.Append(",\"phoneNumber\":");
            AppendJsonString(sb, phoneNum);
            sb.Append(",\"phase\":");
            AppendJsonString(sb, phaseKey);
            sb.Append(",\"statusText\":");
            AppendJsonString(sb, statusText);
            sb.Append(",\"elapsedSeconds\":");
            sb.Append(elapsedSec.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"lastPlayerLine\":");
            AppendJsonString(sb, state.ActiveCallLastPlayerLine ?? string.Empty);
            sb.Append(",\"waitingAi\":");
            sb.Append(state.ActiveCallWaitingAi ? "true" : "false");
            sb.Append(",\"npcLine\":");
            AppendJsonString(sb, npcLine);
            sb.Append(",\"isTyping\":");
            sb.Append(state.IsTypingInput ? "true" : "false");
            sb.Append(",\"inputBuffer\":");
            AppendJsonString(sb, state.InputBuffer ?? string.Empty);
            sb.Append(",\"maxInputLength\":");
            sb.Append(PhoneState.MaxInputLength.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"actionIndex\":");
            sb.Append(state.ActiveCallActionIndex.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"meetRequested\":");
            sb.Append(state.ActiveCallMeetRequested ? "true" : "false");
            sb.Append('}');
        }


        private static string FormatCash(int amount)
        {
            return "$" + Math.Max(0, amount).ToString("N0", CultureInfo.InvariantCulture);
        }


        private static string ScreenKey(PhoneScreen screen)
        {
            switch (screen)
            {
                case PhoneScreen.Home: return "home";
                case PhoneScreen.MessagesInbox: return "messages_inbox";
                case PhoneScreen.MessageDetail: return "message_detail";
                case PhoneScreen.SmsCompose: return "sms_compose";
                case PhoneScreen.Bank: return "bank";
                case PhoneScreen.Settings: return "settings";
                case PhoneScreen.ContactsList: return "contacts_list";
                case PhoneScreen.ContactDetail: return "contact_detail";
                case PhoneScreen.ActiveCall: return "active_call";
                case PhoneScreen.PropertyList: return "property_list";
                case PhoneScreen.PropertyDetail: return "property_detail";
                case PhoneScreen.RetailPortal: return "retail_portal";
                case PhoneScreen.GangsHub: return "gangs_hub";
                case PhoneScreen.BrowserHome: return "browser_home";
                default: return "legacy";
            }
        }

        private static string WallpaperKey(PhoneWallpaperId wallpaper)
        {
            switch (wallpaper)
            {
                case PhoneWallpaperId.MidnightPink: return "midnight_pink";
                case PhoneWallpaperId.CarbonSlate: return "carbon_slate";
                case PhoneWallpaperId.DeepMoss: return "deep_moss";
                default: return "matcha_noir";
            }
        }

        private static string BuildSettingsSummary(PhoneSettings settings)
        {
            if (settings == null) return "Normal";
            if (settings.AirplaneMode) return "Airplane ON  |  " + PhoneLabels.WallpaperName(settings.Wallpaper);
            if (settings.SilentMode) return "Silent ON  |  " + PhoneLabels.WallpaperName(settings.Wallpaper);
            return "Normal  |  " + PhoneLabels.WallpaperName(settings.Wallpaper);
        }

        private static void AppendJsonString(StringBuilder sb, string value)
            => OverlayHudSnapshot.AppendJsonString(sb, value);
    }
}
