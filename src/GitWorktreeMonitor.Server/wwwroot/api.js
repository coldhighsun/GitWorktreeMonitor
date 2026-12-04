async function request(url, method = 'GET', body) {
  const response = await fetch(url, {
    method,
    headers: body === undefined ? {} : { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const text = await response.text();
  let data = null;
  try { data = text ? JSON.parse(text) : null; } catch { /* not a JSON response */ }
  if (!response.ok) {
    const error = new Error(`Request failed (${response.status})`);
    // Translated when shown, so a language switch also changes an error already on screen
    error.text = data?.error ?? { code: 'ui.requestFailed', args: { status: response.status } };
    error.status = response.status;
    throw error;
  }
  return data;
}

const id = encodeURIComponent;

export const addRepository = path => request('/api/repos', 'POST', { path });
export const removeRepository = repo => request(`/api/repos/${id(repo)}`, 'DELETE');
export const setWorktreeBase = (worktree, baseBranch) => request(`/api/worktrees/${id(worktree)}`, 'PATCH', { baseBranch });
export const setBaseBranch = (repo, baseBranch) => request(`/api/repos/${id(repo)}`, 'PATCH', { baseBranch });
export const getTimeline = (repo, limit = 300) => request(`/api/repos/${id(repo)}/timeline?limit=${limit}`);
export const getDiff = (worktree, path, scope) =>
  request(`/api/worktrees/${id(worktree)}/diff?${new URLSearchParams({ path, scope })}`);
export const getVersion = () => request('/api/version');
export const getAbout = () => request('/api/about');
export const getUpdate = () => request('/api/update');
export const getSettings = () => request('/api/settings');
export const saveSettings = settings => request('/api/settings', 'PUT', settings);

export function connectEvents(handlers) {
  const source = new EventSource('/api/events');
  source.onopen = () => handlers.connection(true);
  source.onerror = () => {
    handlers.connection(false);
    // Reconnect ourselves when the browser gives up (e.g. the server returned an error status)
    if (source.readyState === EventSource.CLOSED) setTimeout(() => connectEvents(handlers), 3000);
  };
  for (const name of ['sync', 'repository', 'removed', 'activity', 'alert']) {
    source.addEventListener(name, event => handlers[name](JSON.parse(event.data)));
  }
}
