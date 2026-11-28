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
  if (!('Notification' in window)) return '当前浏览器不支持通知。';
  if (Notification.permission === 'granted') return '通知已开启，页面保持打开时生效。';
  if (Notification.permission === 'denied') return '通知权限被拒绝，请在浏览器的网站设置中允许后刷新页面。';
  return '尚未授予通知权限。';
}

export const canRequest = () => 'Notification' in window && Notification.permission === 'default';

export const requestPermission = () => Notification.requestPermission();

export function handleAlert(alert, onClick) {
  if (!loadPrefs()[alert.kind] || !('Notification' in window) || Notification.permission !== 'granted') return;
  // Notifications with the same tag replace each other, so several tabs do not show duplicates
  const notification = new Notification(alert.title, { body: alert.body, tag: alert.key });
  notification.onclick = () => {
    window.focus();
    onClick(alert);
    notification.close();
  };
}
