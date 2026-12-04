import { locale, t } from './i18n.js';

// Creates an element; string children are always inserted as text, so repository data is never parsed as HTML
export function el(tag, props = {}, ...children) {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(props)) {
    if (value === undefined || value === null || value === false) continue;
    if (key === 'class') node.className = value;
    else if (key === 'dataset') Object.assign(node.dataset, value);
    else if (key.startsWith('on')) node.addEventListener(key.slice(2), value);
    else node.setAttribute(key, value === true ? '' : value);
  }
  node.append(...children.flat(Infinity).filter(c => c !== null && c !== undefined && c !== false));
  return node;
}

export const shortSha = sha => (sha ?? '').slice(0, 7);

// The base branch a worktree is compared with: its own choice, or the one of the repository
export const baseOf = (repo, worktree) => worktree?.baseBranch ?? repo.baseBranch;

export const worktreeLabel = w => w.branch ?? t('ui.detachedWorktree', { name: w.name });

export function relativeTime(iso) {
  if (!iso) return t('ui.never');
  const seconds = Math.floor((Date.now() - new Date(iso).getTime()) / 1000);
  if (seconds < 5) return t('ui.justNow');
  if (seconds < 60) return t('ui.secondsAgo', { count: seconds });
  if (seconds < 3600) return t('ui.minutesAgo', { count: Math.floor(seconds / 60) });
  if (seconds < 86400) return t('ui.hoursAgo', { count: Math.floor(seconds / 3600) });
  return new Date(iso).toLocaleDateString(locale());
}

// app.js refreshes the text of elements carrying data-time every second
export const timeAgo = iso => el('span', { dataset: iso ? { time: iso } : {} }, relativeTime(iso));
