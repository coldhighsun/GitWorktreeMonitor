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
  node.append(...children.flat().filter(c => c !== null && c !== undefined && c !== false));
  return node;
}

export const shortSha = sha => (sha ?? '').slice(0, 7);

export const worktreeLabel = w => w.branch ?? `${w.name}（游离 HEAD）`;

export function relativeTime(iso) {
  if (!iso) return '无记录';
  const seconds = Math.floor((Date.now() - new Date(iso).getTime()) / 1000);
  if (seconds < 5) return '刚刚';
  if (seconds < 60) return `${seconds} 秒前`;
  if (seconds < 3600) return `${Math.floor(seconds / 60)} 分钟前`;
  if (seconds < 86400) return `${Math.floor(seconds / 3600)} 小时前`;
  return new Date(iso).toLocaleDateString('zh-CN');
}

// app.js refreshes the text of elements carrying data-time every second
export const timeAgo = iso => el('span', { dataset: iso ? { time: iso } : {} }, relativeTime(iso));
