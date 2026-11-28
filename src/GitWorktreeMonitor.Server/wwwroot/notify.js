import { formatText, t } from './i18n.js';

const KEY = 'gwm.notifications';

export function loadPrefs() {
  const defaults = { newCommit: true, newOverlap: true, idle: true };
  try {
    return { ...defaults, ...JSON.parse(localStorage.getItem(KEY) ?? '{}') };
  } catch {
    return defaults;
  }
}

export const savePrefs = prefs => localStorage.setItem(KEY, JSON.stringify(prefs));

export function permissionText() {
  if (!('Notification' in window)) return t('ui.notify.unsupported');
  if (Notification.permission === 'granted') return t('ui.notify.granted');
  if (Notification.permission === 'denied') return t('ui.notify.denied');
  return t('ui.notify.default');
}

export const canRequest = () => 'Notification' in window && Notification.permission === 'default';

export const requestPermission = () => Notification.requestPermission();

export function handleAlert(alert, onClick) {
  if (!loadPrefs()[alert.kind] || !('Notification' in window) || Notification.permission !== 'granted') return;
  // Notifications with the same tag replace each other, so several tabs do not show duplicates
  const title = t(`alert.title.${alert.kind}`, { repo: alert.repositoryName });
  const notification = new Notification(title, { body: formatText(alert.body), tag: alert.key });
  notification.onclick = () => {
    window.focus();
    onClick(alert);
    notification.close();
  };
}
