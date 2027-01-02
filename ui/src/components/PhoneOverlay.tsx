import React from 'react';
import type { OverlayPhoneState } from '../types/phone';
import { AppIconSvg } from './phone/phoneShared';
import {
  ActiveCallScreenView,
  BankScreenView,
  ContactDetailScreenView,
  ContactsScreenView,
  HomeScreenView,
  InboxScreenView,
  MessageDetailView,
  SettingsScreenView,
  SmsComposeView,
} from './phone/PhoneCoreScreens';
import {
  GangsHubScreenView,
  PropertyDetailScreenView,
  PropertyListScreenView,
  RetailPortalScreenView,
} from './phone/PhoneWebScreens';

interface PhoneOverlayProps {
  phone: OverlayPhoneState | null;
  onSendCommand?: (cmd: Record<string, unknown>) => void;
}


export const PhoneOverlay: React.FC<PhoneOverlayProps> = ({ phone }) => {
  if (!phone || !phone.sandbox) {
    return null;
  }

  const isOpen = Boolean(phone.visible);
  const isDynastyLight =
    isOpen && (phone.screen === 'property_list' || phone.screen === 'property_detail');
  const banner = !isOpen ? phone.banner : null;
  const wallpaper = phone.wallpaper ?? 'matcha_noir';
  const clock = phone.clock ?? '--:--';
  const day = phone.day ?? 'Los Santos';
  const statusFlag = phone.airplaneMode ? 'AIR' : phone.silentMode ? 'MUTE' : '5G';
  const statusClass = phone.airplaneMode
    ? 'phone-status-flag--airplane'
    : phone.silentMode
      ? 'phone-status-flag--silent'
      : 'phone-status-flag--normal';

  return (
    <>
      {banner && (
        <div className="phone-banner">
          <div className="phone-banner-icon">
            <AppIconSvg id="messages" size={20} />
          </div>
          <div className="phone-banner-main">
            <div className="phone-banner-top">
              <span className="phone-banner-sender">{banner.sender}</span>
              <span className="phone-banner-time">sekarang</span>
            </div>
            <div className="phone-banner-preview">{banner.preview}</div>
            <div className="phone-banner-hint">Tekan [P] untuk membuka</div>
          </div>
        </div>
      )}

      <div className="phone-anchor">
        <div className={`phone-shell ${isOpen ? 'phone-shell--open' : ''}`}>
          <div
            className={`phone-screen phone-screen--${wallpaper} ${isDynastyLight ? 'phone-screen--d8-light' : ''}`}
          >
            <div className="phone-statusbar">
              <span>{clock}</span>
              <div className="phone-island">
                <span className="phone-island-lens" />
              </div>
              <div className={`phone-status-right ${statusClass}`}>
                <span>{statusFlag}</span>
                <span className="phone-battery">
                  <span className="phone-battery-fill" />
                </span>
              </div>
            </div>

            <div className="phone-body">
              {phone.screen === 'home' && phone.home && (
                <HomeScreenView
                  home={phone.home}
                  clock={clock}
                  day={day}
                  weather={phone.weather ?? 'Clear'}
                  street={phone.street ?? 'Los Santos'}
                  zone={phone.zone ?? 'San Andreas'}
                />
              )}
              {phone.screen === 'messages_inbox' && phone.inbox && (
                <InboxScreenView inbox={phone.inbox} unreadCount={phone.unreadCount ?? 0} />
              )}
              {phone.screen === 'message_detail' && phone.detail && (
                <MessageDetailView detail={phone.detail} />
              )}
              {phone.screen === 'sms_compose' && phone.compose && (
                <SmsComposeView compose={phone.compose} />
              )}
              {phone.screen === 'bank' && phone.bank && (
                <BankScreenView
                  bank={phone.bank}
                  bankBalance={phone.bankBalance ?? 0}
                  cashBalance={phone.cashBalance ?? 0}
                />
              )}
              {phone.screen === 'settings' && phone.settings && (
                <SettingsScreenView settings={phone.settings} />
              )}
              {phone.screen === 'contacts_list' && phone.contacts && (
                <ContactsScreenView contacts={phone.contacts} />
              )}
              {phone.screen === 'contact_detail' && phone.contactDetail && (
                <ContactDetailScreenView detail={phone.contactDetail} />
              )}
              {phone.screen === 'active_call' && phone.call && (
                <ActiveCallScreenView call={phone.call} />
              )}
              {phone.screen === 'property_list' && phone.propertyList && (
                <PropertyListScreenView
                  propertyList={phone.propertyList}
                  totalFunds={(phone.bankBalance ?? 0) + (phone.cashBalance ?? 0)}
                />
              )}
              {phone.screen === 'property_detail' && phone.propertyDetail && (
                <PropertyDetailScreenView detail={phone.propertyDetail} />
              )}
              {phone.screen === 'retail_portal' && phone.retailPortal && (
                <RetailPortalScreenView portal={phone.retailPortal} />
              )}
              {phone.screen === 'gangs_hub' && phone.gangsHub && (
                <GangsHubScreenView gangs={phone.gangsHub} />
              )}
            </div>

            <div className="phone-homebar-wrap">
              <div className="phone-homebar" />
            </div>
          </div>
        </div>
      </div>
    </>
  );
};
