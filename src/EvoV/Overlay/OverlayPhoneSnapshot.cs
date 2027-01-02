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
    public static class OverlayPhoneSnapshot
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

        private static void AppendBrowserHomeJson(
            StringBuilder sb,
            PhoneState state,
            PropertyService propertyService,
            ShopBusinessService businessService)
        {
            int ownedProps = propertyService != null ? propertyService.GetOwnedCount() : 0;
            int rentedProps = propertyService != null ? propertyService.GetRentedCount() : 0;
            int totalProps = state.GetOrderedProperties(propertyService).Count;
            int managedShops = state.GetManagedBusinesses(businessService).Count;
            int totalShops = state.GetOrderedBusinesses(businessService).Count;

            sb.Append("{\"ownedProperties\":");
            sb.Append(ownedProps.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"rentedProperties\":");
            sb.Append(rentedProps.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"totalProperties\":");
            sb.Append(totalProps.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"managedBusinesses\":");
            sb.Append(managedShops.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"totalBusinesses\":");
            sb.Append(totalShops.ToString(CultureInfo.InvariantCulture));
            sb.Append('}');
        }

        private static void AppendPropertyListJson(
            StringBuilder sb,
            PhoneState state,
            PropertyService propertyService,
            ShopBusinessService businessService,
            int bankBalance,
            int cashBalance)
        {
            bool isBusinessTab = state.PropertyTabIndex == 1;
            int ownedProps = propertyService != null ? propertyService.GetOwnedCount() : 0;
            int rentedProps = propertyService != null ? propertyService.GetRentedCount() : 0;
            int managedShops = state.GetManagedBusinesses(businessService).Count;
            int totalFunds = Math.Max(0, bankBalance) + Math.Max(0, cashBalance);

            sb.Append("{\"tabIndex\":");
            sb.Append(isBusinessTab ? "1" : "0");
            sb.Append(",\"ownedProperties\":");
            sb.Append(ownedProps.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"rentedProperties\":");
            sb.Append(rentedProps.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"managedBusinesses\":");
            sb.Append(managedShops.ToString(CultureInfo.InvariantCulture));

            if (!isBusinessTab)
            {
                IReadOnlyList<InteriorSpec> properties = state.GetOrderedProperties(propertyService);
                int selectedIdx = properties.Count > 0
                    ? Math.Max(0, Math.Min(state.PropertySelectedIndex, properties.Count - 1))
                    : 0;

                sb.Append(",\"selectedIndex\":");
                sb.Append(selectedIdx.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"totalCount\":");
                sb.Append(properties.Count.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"items\":[");

                for (int i = 0; i < properties.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    InteriorSpec prop = properties[i];
                    PropertyAccessStatus status = propertyService != null
                        ? propertyService.GetAccessStatus(prop.Id)
                        : PropertyAccessStatus.Locked;
                    PropertyRecord rec = propertyService?.GetRecord(prop.Id);

                    string badge = status == PropertyAccessStatus.Locked
                        ? PropertyLabels.AccessModeTag(prop.PropertyAccessMode)
                        : PropertyLabels.StatusBadge(status);
                    string badgeTone = status == PropertyAccessStatus.Owned
                        ? "success"
                        : (status == PropertyAccessStatus.Rented ? "warning" : (status == PropertyAccessStatus.Viewing ? "accent" : "muted"));
                    string subLine = $"Stash {prop.StashMaxSlots} slot  |  {prop.StashMaxWeightKg:0} kg";
                    string bottomLine;
                    if (status == PropertyAccessStatus.Rented && rec != null)
                    {
                        bottomLine = "Sisa sewa: " + PropertyLabels.FormatRemainingTime(rec.RemainingRentMs);
                    }
                    else if (status == PropertyAccessStatus.Owned)
                    {
                        bottomLine = "Kepemilikan Permanen";
                    }
                    else
                    {
                        bottomLine = BuildPropertyPriceSummary(prop);
                    }

                    string priceLabel = status == PropertyAccessStatus.Owned
                        ? "Milik Permanen"
                        : (prop.CanBuy
                            ? FormatCash(prop.BuyPrice)
                            : (prop.CanRent
                                ? $"{FormatCash(prop.RentPrice)}/{prop.RentDurationInGameDays}h"
                                : "-"));
                    string pillText;
                    if (status == PropertyAccessStatus.Rented && rec != null)
                    {
                        pillText = "Sisa " + PropertyLabels.FormatRemainingTime(rec.RemainingRentMs);
                    }
                    else if (status == PropertyAccessStatus.Owned)
                    {
                        pillText = "Aset Aktif";
                    }
                    else if (status == PropertyAccessStatus.Viewing)
                    {
                        pillText = "Mode Survei";
                    }
                    else if (prop.CanRent && prop.CanBuy)
                    {
                        pillText = $"Sewa {FormatCash(prop.RentPrice)}/{prop.RentDurationInGameDays}h";
                    }
                    else if (prop.CanRent)
                    {
                        pillText = "Khusus Sewa";
                    }
                    else if (prop.CanBuy)
                    {
                        pillText = "Beli Putus";
                    }
                    else
                    {
                        pillText = string.Empty;
                    }

                    int sortPrice = prop.CanBuy ? prop.BuyPrice : prop.RentPrice;
                    AppendDynastyCardItemJson(
                        sb,
                        i,
                        prop.Name,
                        badge,
                        badgeTone,
                        subLine,
                        bottomLine,
                        status == PropertyAccessStatus.Owned ? "success" : "muted",
                        sortPrice,
                        priceLabel,
                        pillText,
                        prop.CanRent,
                        prop.CanBuy,
                        status == PropertyAccessStatus.Owned,
                        status == PropertyAccessStatus.Rented,
                        false,
                        prop.StashMaxSlots,
                        $"D8-{(i + 1):00}");
                }

                sb.Append("],\"selectedProperty\":");
                if (properties.Count > 0)
                {
                    InteriorSpec sel = properties[selectedIdx];
                    AppendSelectedPropertyDetailJson(sb, state, sel, propertyService, totalFunds);
                }
                else
                {
                    sb.Append("null");
                }
                sb.Append(",\"selectedBusiness\":null}");
                return;
            }

            IReadOnlyList<ShopBusinessSpec> businesses = state.GetOrderedBusinesses(businessService);
            int bSelectedIdx = businesses.Count > 0
                ? Math.Max(0, Math.Min(state.BusinessSelectedIndex, businesses.Count - 1))
                : 0;

            sb.Append(",\"selectedIndex\":");
            sb.Append(bSelectedIdx.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"totalCount\":");
            sb.Append(businesses.Count.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"items\":[");

            for (int i = 0; i < businesses.Count; i++)
            {
                if (i > 0) sb.Append(',');
                ShopBusinessSpec spec = businesses[i];
                ShopLocation loc = FindShopLocation(spec.StoreId);
                string storeName = loc != null ? loc.Name : spec.StoreId;
                ShopBusinessStatus status = businessService != null ? businessService.GetStatus(spec.StoreId) : ShopBusinessStatus.Available;
                ShopBusinessRecord rec = businessService?.GetRecord(spec.StoreId);
                bool hasEvent = businessService != null && businessService.HasOperationalEventFor(spec.StoreId);
                ActiveShopOperationalEvent activeEv = hasEvent ? businessService.ActiveOperationalEvent : null;

                string badge = hasEvent && activeEv != null
                    ? (activeEv.Kind == ShopOperationalEventKind.ThiefDisturbance ? "PENCURI!" : "DARURAT!")
                    : (status == ShopBusinessStatus.Owned
                        ? "MILIK"
                        : (status == ShopBusinessStatus.Leased ? "SEWA" : ShopBusinessCatalog.TierShortLabel(spec.Tier)));
                string badgeTone = hasEvent
                    ? "danger"
                    : (status == ShopBusinessStatus.Owned ? "success" : (status == ShopBusinessStatus.Leased ? "cyan" : "warning"));

                string subLine = status != ShopBusinessStatus.Available && rec != null
                    ? $"Stok {(int)Math.Round(rec.StockPercent)}%  |  Brankas {FormatCash(rec.SafeCash)}"
                    : $"{ShopBusinessService.FormatCycleSpeed(spec.StockCycleInGameDays)}  |  Omzet {FormatCash(spec.GrossRevenuePerCycle)}";

                string bottomLine;
                if (status == ShopBusinessStatus.Leased && rec != null)
                {
                    bottomLine = $"Sisa sewa {ShopBusinessService.FormatRemainingLease(rec.RemainingLeaseMs)}";
                }
                else if (status == ShopBusinessStatus.Owned)
                {
                    bottomLine = $"Kap. Brankas {FormatCash(spec.SafeCapacity)}";
                }
                else
                {
                    bottomLine = $"Sewa {FormatCash(spec.WeeklyLeasePrice)}/mgg  |  Beli {FormatCash(spec.BuyPrice)}";
                }

                string bizPriceLabel = status == ShopBusinessStatus.Owned
                    ? "Milik Permanen"
                    : FormatCash(spec.BuyPrice);
                string bizPillText;
                if (hasEvent)
                {
                    bizPillText = "Gangguan Aktif";
                }
                else if (status == ShopBusinessStatus.Leased && rec != null)
                {
                    bizPillText = "Sisa " + ShopBusinessService.FormatRemainingLease(rec.RemainingLeaseMs);
                }
                else if (status == ShopBusinessStatus.Owned && rec != null)
                {
                    bizPillText = $"Stok {(int)Math.Round(rec.StockPercent)}%";
                }
                else
                {
                    bizPillText = $"Sewa {FormatCash(spec.WeeklyLeasePrice)}/mgg";
                }

                AppendDynastyCardItemJson(
                    sb,
                    i,
                    storeName,
                    badge,
                    badgeTone,
                    subLine,
                    bottomLine,
                    status == ShopBusinessStatus.Owned ? "success" : "muted",
                    spec.BuyPrice,
                    bizPriceLabel,
                    bizPillText,
                    true,
                    true,
                    status == ShopBusinessStatus.Owned,
                    status == ShopBusinessStatus.Leased,
                    hasEvent,
                    spec.GrossRevenuePerCycle,
                    $"RT-{(i + 1):00}");
            }

            sb.Append("],\"selectedProperty\":null,\"selectedBusiness\":");
            if (businesses.Count > 0)
            {
                ShopBusinessSpec selBiz = businesses[bSelectedIdx];
                AppendSelectedBusinessDetailJson(sb, bSelectedIdx, selBiz, businessService);
            }
            else
            {
                sb.Append("null");
            }
            sb.Append('}');
        }

        private static void AppendSelectedPropertyDetailJson(
            StringBuilder sb,
            PhoneState state,
            InteriorSpec prop,
            PropertyService propertyService,
            int totalFunds)
        {
            PropertyAccessStatus status = propertyService != null
                ? propertyService.GetAccessStatus(prop.Id)
                : PropertyAccessStatus.Locked;
            PropertyRecord rec = propertyService?.GetRecord(prop.Id);

            string statusBadge;
            string statusTone;
            if (status == PropertyAccessStatus.Owned)
            {
                statusBadge = "MILIK PERMANEN";
                statusTone = "success";
            }
            else if (status == PropertyAccessStatus.Rented && rec != null)
            {
                statusBadge = "SEWA · " + PropertyLabels.FormatRemainingTime(rec.RemainingRentMs);
                statusTone = "warning";
            }
            else if (status == PropertyAccessStatus.Viewing)
            {
                statusBadge = "MODE SURVEI";
                statusTone = "accent";
            }
            else
            {
                statusBadge = PropertyLabels.AccessModeTag(prop.PropertyAccessMode);
                statusTone = "muted";
            }

            IReadOnlyList<PhoneActionKind> actions = state.GetAvailablePropertyDetailActions(prop, status);

            sb.Append("{\"id\":");
            AppendJsonString(sb, prop.Id);
            sb.Append(",\"name\":");
            AppendJsonString(sb, prop.Name);
            sb.Append(",\"statusBadge\":");
            AppendJsonString(sb, statusBadge);
            sb.Append(",\"statusTone\":");
            AppendJsonString(sb, statusTone);
            sb.Append(",\"stashSlots\":");
            sb.Append(prop.StashMaxSlots.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"stashMaxWeightKg\":");
            sb.Append(((int)Math.Round(prop.StashMaxWeightKg)).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"rentText\":");
            AppendJsonString(sb, prop.CanRent ? $"{FormatCash(prop.RentPrice)} / {prop.RentDurationInGameDays} hari" : "Tidak disewakan");
            sb.Append(",\"buyText\":");
            AppendJsonString(sb, prop.CanBuy ? FormatCash(prop.BuyPrice) : "Khusus sewa");
            sb.Append(",\"canRent\":");
            sb.Append(prop.CanRent ? "true" : "false");
            sb.Append(",\"canBuy\":");
            sb.Append(prop.CanBuy ? "true" : "false");
            sb.Append(",\"actions\":[");

            bool first = true;
            for (int i = 0; i < actions.Count; i++)
            {
                string kind;
                string label;
                string tone;
                bool canAfford = true;
                switch (actions[i])
                {
                    case PhoneActionKind.PropertyViewOrWaypoint:
                        kind = "view";
                        label = status == PropertyAccessStatus.Owned || status == PropertyAccessStatus.Rented
                            ? "Tandai GPS Lokasi"
                            : (status == PropertyAccessStatus.Viewing ? "GPS Survei (Aktif)" : "Cek Tempat (Survei)");
                        tone = "cyan";
                        break;
                    case PhoneActionKind.PropertyRentOrExtend:
                        kind = "rent";
                        label = status == PropertyAccessStatus.Rented
                            ? $"Perpanjang ({FormatCash(prop.RentPrice)})"
                            : $"Sewa ({FormatCash(prop.RentPrice)} / {prop.RentDurationInGameDays}h)";
                        tone = "warning";
                        canAfford = totalFunds >= prop.RentPrice;
                        break;
                    case PhoneActionKind.PropertyBuy:
                        kind = "buy";
                        label = $"Beli Permanen ({FormatCash(prop.BuyPrice)})";
                        tone = "success";
                        canAfford = totalFunds >= prop.BuyPrice;
                        break;
                    default:
                        continue;
                }

                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"kind\":");
                AppendJsonString(sb, kind);
                sb.Append(",\"label\":");
                AppendJsonString(sb, label);
                sb.Append(",\"tone\":");
                AppendJsonString(sb, tone);
                sb.Append(",\"canAfford\":");
                sb.Append(canAfford ? "true" : "false");
                sb.Append('}');
            }

            sb.Append("]}");
        }

        private static void AppendSelectedBusinessDetailJson(
            StringBuilder sb,
            int index,
            ShopBusinessSpec spec,
            ShopBusinessService businessService)
        {
            ShopLocation loc = FindShopLocation(spec.StoreId);
            string storeName = loc != null ? loc.Name : spec.StoreId;
            ShopBusinessStatus status = businessService != null ? businessService.GetStatus(spec.StoreId) : ShopBusinessStatus.Available;
            ShopBusinessRecord rec = businessService?.GetRecord(spec.StoreId);
            bool hasEvent = businessService != null && businessService.HasOperationalEventFor(spec.StoreId);
            ActiveShopOperationalEvent activeEv = hasEvent ? businessService.ActiveOperationalEvent : null;

            string statusBadge = hasEvent && activeEv != null
                ? (activeEv.Kind == ShopOperationalEventKind.ThiefDisturbance ? "PENCURI!" : "DARURAT!")
                : (status == ShopBusinessStatus.Owned
                    ? "MILIK PERMANEN"
                    : (status == ShopBusinessStatus.Leased ? "SEWA AKTIF" : ShopBusinessCatalog.TierShortLabel(spec.Tier)));
            string statusTone = hasEvent
                ? "danger"
                : (status == ShopBusinessStatus.Owned ? "success" : (status == ShopBusinessStatus.Leased ? "cyan" : "warning"));

            int stockPct = rec != null ? (int)Math.Round(rec.StockPercent) : 0;
            int safeCash = rec != null ? Math.Max(0, rec.SafeCash) : 0;
            string leaseRemaining = status == ShopBusinessStatus.Leased && rec != null
                ? ShopBusinessService.FormatRemainingLease(rec.RemainingLeaseMs)
                : string.Empty;

            sb.Append("{\"index\":");
            sb.Append(index.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"storeId\":");
            AppendJsonString(sb, spec.StoreId);
            sb.Append(",\"name\":");
            AppendJsonString(sb, storeName);
            sb.Append(",\"tierLabel\":");
            AppendJsonString(sb, ShopBusinessCatalog.TierShortLabel(spec.Tier));
            sb.Append(",\"statusBadge\":");
            AppendJsonString(sb, statusBadge);
            sb.Append(",\"statusTone\":");
            AppendJsonString(sb, statusTone);
            sb.Append(",\"managed\":");
            sb.Append(status != ShopBusinessStatus.Available ? "true" : "false");
            sb.Append(",\"hasEvent\":");
            sb.Append(hasEvent ? "true" : "false");
            sb.Append(",\"stockPercent\":");
            sb.Append(stockPct.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"safeCash\":");
            sb.Append(safeCash.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"safeCapacity\":");
            sb.Append(spec.SafeCapacity.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"cycleSpeed\":");
            AppendJsonString(sb, ShopBusinessService.FormatCycleSpeed(spec.StockCycleInGameDays));
            sb.Append(",\"grossRevenue\":");
            sb.Append(spec.GrossRevenuePerCycle.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"weeklyLeasePrice\":");
            sb.Append(spec.WeeklyLeasePrice.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"buyPrice\":");
            sb.Append(spec.BuyPrice.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"leaseRemaining\":");
            AppendJsonString(sb, leaseRemaining);
            sb.Append('}');
        }

        private static void AppendPropertyDetailJson(StringBuilder sb, PhoneState state, PropertyService propertyService)
        {
            InteriorSpec prop = InteriorCatalog.FindById(state.OpenPropertyId);
            if (prop == null)
            {
                sb.Append("{\"found\":false,\"name\":\"\",\"statusBadge\":\"\",\"statusTone\":\"muted\",\"stashText\":\"\",\"rentText\":\"\",\"buyText\":\"\",\"selectedActionIndex\":0,\"actions\":[]}");
                return;
            }

            PropertyAccessStatus status = propertyService != null
                ? propertyService.GetAccessStatus(prop.Id)
                : PropertyAccessStatus.Locked;
            PropertyRecord rec = propertyService?.GetRecord(prop.Id);

            string statusBadge = string.Empty;
            string statusTone = "muted";
            if (status == PropertyAccessStatus.Owned)
            {
                statusBadge = "MILIK PERMANEN";
                statusTone = "success";
            }
            else if (status == PropertyAccessStatus.Rented && rec != null)
            {
                statusBadge = "SEWA  |  " + PropertyLabels.FormatRemainingTime(rec.RemainingRentMs);
                statusTone = "warning";
            }
            else if (status == PropertyAccessStatus.Viewing)
            {
                statusBadge = "MODE SURVEI";
                statusTone = "accent";
            }

            IReadOnlyList<PhoneActionKind> actions = state.GetAvailablePropertyDetailActions(prop, status);
            int selectedIdx = actions.Count == 0
                ? 0
                : Math.Max(0, Math.Min(state.PropertyDetailActionIndex, actions.Count - 1));

            sb.Append("{\"found\":true,\"name\":");
            AppendJsonString(sb, prop.Name);
            sb.Append(",\"statusBadge\":");
            AppendJsonString(sb, statusBadge);
            sb.Append(",\"statusTone\":");
            AppendJsonString(sb, statusTone);
            sb.Append(",\"stashText\":");
            AppendJsonString(sb, $"{prop.StashMaxSlots} slot  |  {prop.StashMaxWeightKg:0} kg");
            sb.Append(",\"rentText\":");
            AppendJsonString(sb, prop.CanRent ? $"{FormatCash(prop.RentPrice)} / {prop.RentDurationInGameDays} hari" : string.Empty);
            sb.Append(",\"buyText\":");
            AppendJsonString(sb, prop.CanBuy ? FormatCash(prop.BuyPrice) : string.Empty);
            sb.Append(",\"selectedActionIndex\":");
            sb.Append(selectedIdx.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"actions\":[");

            bool first = true;
            for (int i = 0; i < actions.Count; i++)
            {
                string label;
                string tone;
                switch (actions[i])
                {
                    case PhoneActionKind.PropertyViewOrWaypoint:
                        label = status == PropertyAccessStatus.Owned || status == PropertyAccessStatus.Rented
                            ? "Tandai GPS Lokasi"
                            : (status == PropertyAccessStatus.Viewing ? "GPS Survei (Aktif)" : "Cek Tempat (Survei)");
                        tone = "cyan";
                        break;
                    case PhoneActionKind.PropertyRentOrExtend:
                        label = status == PropertyAccessStatus.Rented
                            ? $"Perpanjang ({FormatCash(prop.RentPrice)})"
                            : $"Sewa ({FormatCash(prop.RentPrice)} / {prop.RentDurationInGameDays}h)";
                        tone = "warning";
                        break;
                    case PhoneActionKind.PropertyBuy:
                        label = $"Beli Permanen ({FormatCash(prop.BuyPrice)})";
                        tone = "success";
                        break;
                    default:
                        continue;
                }

                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"label\":");
                AppendJsonString(sb, label);
                sb.Append(",\"tone\":");
                AppendJsonString(sb, tone);
                sb.Append('}');
            }

            sb.Append("]}");
        }

        private static void AppendRetailPortalJson(StringBuilder sb, PhoneState state, ShopBusinessService businessService)
        {
            IReadOnlyList<ShopBusinessSpec> managed = state.GetManagedBusinesses(businessService);
            int start = Math.Max(0, Math.Min(state.RetailPortalScrollOffset, Math.Max(0, managed.Count - 1)));
            int end = Math.Min(managed.Count, start + PhoneState.RetailPortalVisibleRows);

            sb.Append("{\"selectedIndex\":");
            sb.Append(state.RetailPortalSelectedIndex.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"totalCount\":");
            sb.Append(managed.Count.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"items\":[");

            for (int i = start; i < end; i++)
            {
                if (i > start) sb.Append(',');
                ShopBusinessSpec spec = managed[i];
                ShopBusinessStatus status = businessService != null
                    ? businessService.GetStatus(spec.StoreId)
                    : ShopBusinessStatus.Available;
                ShopBusinessRecord rec = businessService?.GetRecord(spec.StoreId);
                ShopLocation loc = FindShopLocation(spec.StoreId);

                string storeName = loc != null ? loc.Name : spec.StoreId;
                string badge = status == ShopBusinessStatus.Owned ? "MILIK" : "SEWA";
                string badgeTone = status == ShopBusinessStatus.Owned ? "success" : "cyan";
                string subLine = rec != null
                    ? $"Stok {(int)Math.Round(rec.StockPercent)}%  |  Brankas {FormatCash(rec.SafeCash)}"
                    : $"{ShopBusinessService.FormatCycleSpeed(spec.StockCycleInGameDays)}  |  Omzet {FormatCash(spec.GrossRevenuePerCycle)}";
                string bottomLine = status == ShopBusinessStatus.Leased && rec != null
                    ? $"Sisa sewa {ShopBusinessService.FormatRemainingLease(rec.RemainingLeaseMs)}"
                    : $"Omzet total {FormatCash(rec != null ? (int)Math.Min(int.MaxValue, rec.LifetimeRevenue) : 0)}";

                AppendListCardItemJson(sb, i, storeName, badge, badgeTone, subLine, bottomLine, status == ShopBusinessStatus.Owned ? "success" : "muted");
            }

            sb.Append("]}");
        }

        private static void AppendGangsHubJson(
            StringBuilder sb,
            PhoneState state,
            GangService gangService,
            float? playerX,
            float? playerY,
            int backupSquadSize)
        {
            if (gangService == null)
            {
                sb.Append("{\"available\":false,\"hasGang\":false,\"gangName\":\"\",\"tabIndex\":0,\"selectedIndex\":0,\"rows\":[]}");
                return;
            }

            bool hasGang = gangService.HasGang;
            string gangName = hasGang
                ? (gangService.GetPlayerGang()?.Name ?? gangService.PlayerGangId ?? "Gang")
                : "Pilih atau Buat Gang";

            sb.Append("{\"available\":true,\"hasGang\":");
            sb.Append(hasGang ? "true" : "false");
            sb.Append(",\"gangName\":");
            AppendJsonString(sb, gangName);
            sb.Append(",\"tabIndex\":");
            sb.Append(state.GangsTabIndex == 1 ? "1" : "0");
            sb.Append(",\"selectedIndex\":");
            sb.Append(state.GangsSelectedIndex.ToString(CultureInfo.InvariantCulture));

            if (!hasGang)
            {
                IReadOnlyList<GangDefinition> factions = gangService.GetBuiltinFactions();
                int total = factions.Count + 1;
                int visible = PhoneState.GangsVisibleRows;
                int start = Math.Max(0, Math.Min(state.GangsScrollOffset, Math.Max(0, total - visible)));
                int end = Math.Min(total, start + visible);

                sb.Append(",\"rows\":[");
                for (int i = start; i < end; i++)
                {
                    if (i > start) sb.Append(',');
                    if (i == 0)
                    {
                        AppendGangRowJson(sb, 0, "+ Buat Gang Baru", "Bentuk 'EvoV Syndicate' (custom gang)", "BUAT", "success");
                    }
                    else
                    {
                        GangDefinition f = factions[i - 1];
                        int ownedCount = gangService.GetOwnedZones(f.Id).Count;
                        AppendGangRowJson(sb, i, f.Name, $"{ownedCount} zona awal  |  Fokus: {f.AiFocus}", "GABUNG", "accent");
                    }
                }
                sb.Append("]}");
                return;
            }

            if (state.GangsTabIndex == 1)
            {
                sb.Append(",\"map\":");
                AppendGangsMapJson(sb, state, gangService, playerX, playerY);
                sb.Append('}');
                return;
            }

            GangIncomeCycleResult econ = gangService.ComputeSingleCycleEconomics(
                gangService.PlayerGangId,
                gangService.GetIncomeHeatPenalty());
            string modeLabel = gangService.IncomeMode == GangIncomeMode.LaunderedBank ? "Bank 65%" : "Kotor 100%";

            sb.Append(",\"summary\":{\"zonesCount\":");
            sb.Append(econ.ZonesCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"netIncome\":");
            sb.Append(econ.NetIncome.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"heat\":");
            sb.Append(gangService.GangHeat.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"modeLabel\":");
            AppendJsonString(sb, modeLabel);
            sb.Append("},\"rows\":[");

            IReadOnlyList<TurfZoneDefinition> zones = gangService.GetAllZoneDefinitions();
            int totalRows = 3 + zones.Count + 1;
            int visRows = PhoneState.GangsVisibleRows;
            int rowStart = Math.Max(0, Math.Min(state.GangsScrollOffset, Math.Max(0, totalRows - visRows)));
            int rowEnd = Math.Min(totalRows, rowStart + visRows);

            for (int i = rowStart; i < rowEnd; i++)
            {
                if (i > rowStart) sb.Append(',');
                if (i == 0)
                {
                    string modeText = gangService.IncomeMode == GangIncomeMode.LaunderedBank
                        ? "Rekening Bank (65% bersih)"
                        : "Uang Kotor (100% ke tas)";
                    AppendGangRowJson(sb, i, "Mode Setoran Turf", modeText, "UBAH", "accent");
                }
                else if (i == 1)
                {
                    int pending = gangService.PendingDirtyCash;
                    AppendGangRowJson(
                        sb,
                        i,
                        "Ambil Uang Kotor",
                        pending > 0 ? $"Tersedia {FormatCash(pending)}" : "Belum ada setoran tertunda",
                        pending > 0 ? "AMBIL" : string.Empty,
                        pending > 0 ? "success" : "muted");
                }
                else if (i == 2)
                {
                    int backupCost = gangService.GetBackupCost(backupSquadSize);
                    AppendGangRowJson(
                        sb,
                        i,
                        "Panggil Backup",
                        $"{backupSquadSize} anggota gang  |  {FormatCash(backupCost)}",
                        "PANGGIL",
                        "cyan");
                }
                else if (i < 3 + zones.Count)
                {
                    TurfZoneDefinition def = zones[i - 3];
                    TurfZoneState st = gangService.GetZoneState(def.ZoneId);
                    bool isOwned = st != null && string.Equals(st.OwnerGangId, gangService.PlayerGangId, StringComparison.OrdinalIgnoreCase);
                    string ownerName = st == null || string.IsNullOrWhiteSpace(st.OwnerGangId)
                        ? "Netral"
                        : (gangService.GetFaction(st.OwnerGangId)?.Name ?? st.OwnerGangId);
                    int level = st != null ? st.StrengthLevel : 1;

                    string rightTag;
                    string tagTone;
                    if (isOwned)
                    {
                        int upgCost = gangService.GetUpgradeCost(def.ZoneId);
                        rightTag = upgCost > 0 ? $"UPG {FormatCash(upgCost)}" : "MAX";
                        tagTone = "success";
                    }
                    else
                    {
                        GangAttackEligibility elig = gangService.EvaluateAttackEligibility(def.ZoneId, gangService.PlayerGangId);
                        if (elig.CanAttack)
                        {
                            rightTag = def.IsHoodHq ? "RAID HQ" : "SERANG";
                            tagTone = def.IsHoodHq ? "warning" : "cyan";
                        }
                        else if (elig.IsHqLocked)
                        {
                            rightTag = "TERKUNCI";
                            tagTone = "warning";
                        }
                        else
                        {
                            rightTag = "ISOLASI";
                            tagTone = "muted";
                        }
                    }

                    string displayTitle = def.IsHoodHq ? $"[HQ] {def.DisplayName}" : def.DisplayName;
                    int effIncome = def.IsHoodHq ? def.BaseIncomePerCycle * 2 : def.BaseIncomePerCycle;
                    AppendGangRowJson(sb, i, displayTitle, $"{ownerName}  |  Lv.{level}  |  {FormatCash(effIncome)}", rightTag, tagTone);
                }
                else
                {
                    AppendGangRowJson(sb, i, "Keluar dari Gang", "Lepas keanggotaan saat ini", "KELUAR", "danger");
                }
            }

            sb.Append("]}");
        }

        private static void AppendGangsMapJson(
            StringBuilder sb,
            PhoneState state,
            GangService gangService,
            float? playerX,
            float? playerY)
        {
            IReadOnlyList<TurfZoneDefinition> zones = gangService.GetAllZoneDefinitions();
            if (zones.Count == 0)
            {
                sb.Append("{\"selectedIdx\":0,\"totalCount\":0,\"selectedTitle\":\"\",\"isHq\":false,\"ownerName\":\"Netral\",\"level\":1,\"incomePerCycle\":0,\"statusLine\":\"\",\"statusTone\":\"muted\",\"actionLabel\":\"\",\"playerPos\":null,\"zones\":[]}");
                return;
            }

            int selectedIdx = Math.Max(0, Math.Min(state.GangsMapZoneIndex, zones.Count - 1));
            TurfZoneDefinition selected = zones[selectedIdx];
            TurfZoneState selectedState = gangService.GetZoneState(selected.ZoneId);

            bool isOwned = selectedState != null &&
                string.Equals(selectedState.OwnerGangId, gangService.PlayerGangId, StringComparison.OrdinalIgnoreCase);
            string ownerName = selectedState == null || string.IsNullOrWhiteSpace(selectedState.OwnerGangId)
                ? "Netral"
                : (gangService.GetFaction(selectedState.OwnerGangId)?.Name ?? selectedState.OwnerGangId);
            int level = selectedState != null ? selectedState.StrengthLevel : 1;
            int effBase = selected.IsHoodHq ? selected.BaseIncomePerCycle * 2 : selected.BaseIncomePerCycle;

            string statusLine;
            string statusTone;
            string actionLabel;
            if (isOwned)
            {
                int upgCost = gangService.GetUpgradeCost(selected.ZoneId);
                statusLine = selected.IsHoodHq ? "Markas HQ milikmu (Income 2x aktif)" : "Wilayah milikmu";
                statusTone = "success";
                actionLabel = upgCost > 0 ? $"Upgrade ({FormatCash(upgCost)})" : "Set GPS ke Zona";
            }
            else
            {
                GangAttackEligibility elig = gangService.EvaluateAttackEligibility(selected.ZoneId, gangService.PlayerGangId);
                statusLine = elig.Reason ?? string.Empty;
                if (elig.CanAttack)
                {
                    statusTone = selected.IsHoodHq ? "warning" : "cyan";
                    actionLabel = selected.IsHoodHq ? "Raid HQ / Set GPS" : "Rebut Wilayah / Set GPS";
                }
                else
                {
                    statusTone = "warning";
                    actionLabel = "Set GPS (Terkunci)";
                }
            }

            const float viewSpanX = 2400f;
            const float viewSpanY = 1750f;
            float camX = selected.CenterX;
            float camY = selected.CenterY;

            sb.Append("{\"selectedIdx\":");
            sb.Append(selectedIdx.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"totalCount\":");
            sb.Append(zones.Count.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"selectedTitle\":");
            AppendJsonString(sb, selected.IsHoodHq ? $"[HQ] {selected.DisplayName}" : selected.DisplayName);
            sb.Append(",\"isHq\":");
            sb.Append(selected.IsHoodHq ? "true" : "false");
            sb.Append(",\"ownerName\":");
            AppendJsonString(sb, ownerName);
            sb.Append(",\"level\":");
            sb.Append(level.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"incomePerCycle\":");
            sb.Append(effBase.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"statusLine\":");
            AppendJsonString(sb, statusLine);
            sb.Append(",\"statusTone\":");
            AppendJsonString(sb, statusTone);
            sb.Append(",\"actionLabel\":");
            AppendJsonString(sb, actionLabel);

            sb.Append(",\"playerPos\":");
            if (playerX.HasValue && playerY.HasValue)
            {
                float px = ProjectPctX(playerX.Value, camX, viewSpanX);
                float py = ProjectPctY(playerY.Value, camY, viewSpanY);
                if (px >= 2f && px <= 98f && py >= 2f && py <= 98f)
                {
                    sb.Append("{\"x\":");
                    sb.Append(px.ToString("0.0", CultureInfo.InvariantCulture));
                    sb.Append(",\"y\":");
                    sb.Append(py.ToString("0.0", CultureInfo.InvariantCulture));
                    sb.Append('}');
                }
                else
                {
                    sb.Append("null");
                }
            }
            else
            {
                sb.Append("null");
            }

            sb.Append(",\"zones\":[");
            bool firstZone = true;
            for (int i = 0; i < zones.Count; i++)
            {
                TurfZoneDefinition def = zones[i];
                if (Math.Abs(def.CenterX - camX) > viewSpanX * 0.72f ||
                    Math.Abs(def.CenterY - camY) > viewSpanY * 0.72f)
                {
                    continue;
                }

                TurfAreaBounds area = def.Area;
                float left = ProjectPctX(area.West, camX, viewSpanX);
                float right = ProjectPctX(area.East, camX, viewSpanX);
                float top = ProjectPctY(area.North, camY, viewSpanY);
                float bottom = ProjectPctY(area.South, camY, viewSpanY);

                float x0 = Math.Max(0f, Math.Min(left, right));
                float x1 = Math.Min(100f, Math.Max(left, right));
                float y0 = Math.Max(0f, Math.Min(top, bottom));
                float y1 = Math.Min(100f, Math.Max(top, bottom));
                if (x1 <= x0 || y1 <= y0) continue;

                float cx = ProjectPctX(def.CenterX, camX, viewSpanX);
                float cy = ProjectPctY(def.CenterY, camY, viewSpanY);
                TurfZoneState zst = gangService.GetZoneState(def.ZoneId);
                string hex = GetFactionHexColor(zst?.OwnerGangId);
                string marker = string.Empty;
                if (cx >= 5f && cx <= 95f && cy >= 5f && cy <= 95f)
                {
                    if (def.IsHoodHq)
                    {
                        GangAttackEligibility hqElig = gangService.EvaluateAttackEligibility(def.ZoneId, gangService.PlayerGangId);
                        marker = hqElig.IsHqLocked ? "LK" : "HQ";
                    }
                    else
                    {
                        GangAttackEligibility elig = gangService.EvaluateAttackEligibility(def.ZoneId, gangService.PlayerGangId);
                        if (elig.CanAttack) marker = "ATK";
                    }
                }

                if (!firstZone) sb.Append(',');
                firstZone = false;
                sb.Append("{\"x\":");
                sb.Append(x0.ToString("0.0", CultureInfo.InvariantCulture));
                sb.Append(",\"y\":");
                sb.Append(y0.ToString("0.0", CultureInfo.InvariantCulture));
                sb.Append(",\"w\":");
                sb.Append((x1 - x0).ToString("0.0", CultureInfo.InvariantCulture));
                sb.Append(",\"h\":");
                sb.Append((y1 - y0).ToString("0.0", CultureInfo.InvariantCulture));
                sb.Append(",\"cx\":");
                sb.Append(cx.ToString("0.0", CultureInfo.InvariantCulture));
                sb.Append(",\"cy\":");
                sb.Append(cy.ToString("0.0", CultureInfo.InvariantCulture));
                sb.Append(",\"color\":");
                AppendJsonString(sb, hex);
                sb.Append(",\"selected\":");
                sb.Append(i == selectedIdx ? "true" : "false");
                sb.Append(",\"marker\":");
                AppendJsonString(sb, marker);
                sb.Append('}');
            }

            sb.Append("]}");
        }

        private static void AppendListCardItemJson(
            StringBuilder sb,
            int index,
            string title,
            string badge,
            string badgeTone,
            string subLine,
            string bottomLine,
            string bottomTone)
        {
            sb.Append("{\"index\":");
            sb.Append(index.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"title\":");
            AppendJsonString(sb, title ?? string.Empty);
            sb.Append(",\"badge\":");
            AppendJsonString(sb, badge ?? string.Empty);
            sb.Append(",\"badgeTone\":");
            AppendJsonString(sb, badgeTone);
            sb.Append(",\"subLine\":");
            AppendJsonString(sb, subLine ?? string.Empty);
            sb.Append(",\"bottomLine\":");
            AppendJsonString(sb, bottomLine ?? string.Empty);
            sb.Append(",\"bottomTone\":");
            AppendJsonString(sb, bottomTone);
            sb.Append('}');
        }

        private static void AppendDynastyCardItemJson(
            StringBuilder sb,
            int index,
            string title,
            string badge,
            string badgeTone,
            string subLine,
            string bottomLine,
            string bottomTone,
            int price,
            string priceLabel,
            string pillText,
            bool canRent,
            bool canBuy,
            bool owned,
            bool rented,
            bool hasEvent,
            int stashSlots,
            string code)
        {
            sb.Append("{\"index\":");
            sb.Append(index.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"title\":");
            AppendJsonString(sb, title ?? string.Empty);
            sb.Append(",\"badge\":");
            AppendJsonString(sb, badge ?? string.Empty);
            sb.Append(",\"badgeTone\":");
            AppendJsonString(sb, badgeTone);
            sb.Append(",\"subLine\":");
            AppendJsonString(sb, subLine ?? string.Empty);
            sb.Append(",\"bottomLine\":");
            AppendJsonString(sb, bottomLine ?? string.Empty);
            sb.Append(",\"bottomTone\":");
            AppendJsonString(sb, bottomTone);
            sb.Append(",\"price\":");
            sb.Append(price.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"priceLabel\":");
            AppendJsonString(sb, priceLabel ?? string.Empty);
            sb.Append(",\"pillText\":");
            AppendJsonString(sb, pillText ?? string.Empty);
            sb.Append(",\"canRent\":");
            sb.Append(canRent ? "true" : "false");
            sb.Append(",\"canBuy\":");
            sb.Append(canBuy ? "true" : "false");
            sb.Append(",\"owned\":");
            sb.Append(owned ? "true" : "false");
            sb.Append(",\"rented\":");
            sb.Append(rented ? "true" : "false");
            sb.Append(",\"hasEvent\":");
            sb.Append(hasEvent ? "true" : "false");
            sb.Append(",\"stashSlots\":");
            sb.Append(stashSlots.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"code\":");
            AppendJsonString(sb, code ?? string.Empty);
            sb.Append('}');
        }

        private static void AppendGangRowJson(
            StringBuilder sb,
            int index,
            string title,
            string subtitle,
            string badge,
            string tone)
        {
            sb.Append("{\"index\":");
            sb.Append(index.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"title\":");
            AppendJsonString(sb, title ?? string.Empty);
            sb.Append(",\"subtitle\":");
            AppendJsonString(sb, subtitle ?? string.Empty);
            sb.Append(",\"badge\":");
            AppendJsonString(sb, badge ?? string.Empty);
            sb.Append(",\"tone\":");
            AppendJsonString(sb, tone);
            sb.Append('}');
        }

        private static float ProjectPctX(float worldX, float camX, float spanX)
        {
            return 50f + ((worldX - camX) / spanX) * 100f;
        }

        private static float ProjectPctY(float worldY, float camY, float spanY)
        {
            return 50f - ((worldY - camY) / spanY) * 100f;
        }

        private static string GetFactionHexColor(string factionId)
        {
            if (string.IsNullOrWhiteSpace(factionId)) return "#64748b";
            switch (factionId.Trim().ToLowerInvariant())
            {
                case "families": return "#22c55e";
                case "ballas": return "#a855f7";
                case "vagos": return "#eab308";
                case "marabunta": return "#38bdf8";
                case "lost_mc": return "#ef4444";
                case "triads": return "#6366f1";
                default: return "#f59e0b";
            }
        }

        private static string FormatCash(int amount)
        {
            return "$" + Math.Max(0, amount).ToString("N0", CultureInfo.InvariantCulture);
        }

        private static ShopLocation FindShopLocation(string storeId)
        {
            for (int i = 0; i < ShopCatalog.DefaultLocations.Count; i++)
            {
                if (string.Equals(ShopCatalog.DefaultLocations[i].Id, storeId, StringComparison.OrdinalIgnoreCase))
                {
                    return ShopCatalog.DefaultLocations[i];
                }
            }
            return null;
        }

        private static string BuildPropertyPriceSummary(InteriorSpec prop)
        {
            if (prop.CanRent && prop.CanBuy)
            {
                return $"Sewa {FormatCash(prop.RentPrice)}/{prop.RentDurationInGameDays}h  |  Beli {FormatCash(prop.BuyPrice)}";
            }
            if (prop.CanRent)
            {
                return $"Sewa {FormatCash(prop.RentPrice)} / {prop.RentDurationInGameDays} hari";
            }
            if (prop.CanBuy)
            {
                return $"Beli {FormatCash(prop.BuyPrice)}";
            }
            return "-";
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
                                sb.Append("\\u");
                                sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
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
    }
}
