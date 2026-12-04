// Pure helpers of the timeline column: which entries to show and how to group them by day.
// Nothing here touches the page, so the logic can be tested on its own.

// The kinds of activity are shown in three groups, which the user can switch on and off
export const GROUPS = ['files', 'commits', 'structure'];

const GROUP_OF = {
  fileChanged: 'files',
  fileModified: 'files',
  fileReverted: 'files',
  committed: 'commits',
  headMoved: 'structure',
  branchSwitched: 'structure',
  worktreeAdded: 'structure',
  worktreeRemoved: 'structure',
};

// An unknown kind (from a newer server) is shown with the files rather than hidden
export const groupOf = kind => GROUP_OF[kind] ?? 'files';

/**
 * Keeps the entries that match the filter.
 * @param entries Timeline entries.
 * @param filter `worktreeId` ('' for all), `groups` (a Set of GROUPS to show) and `query` (text; empty matches all).
 */
export function filterEntries(entries, { worktreeId = '', groups = new Set(GROUPS), query = '' } = {}) {
  const needle = query.trim().toLowerCase();
  return entries.filter(entry =>
    (worktreeId === '' || entry.worktreeId === worktreeId)
    && groups.has(groupOf(entry.kind))
    && (needle === '' || [entry.path, entry.worktreeName, entry.detail].some(text => (text ?? '').toLowerCase().includes(needle))));
}

// The local calendar day of a moment, as a sortable key
export const dayKey = date => {
  const d = new Date(date);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
};

/**
 * Splits entries (newest first) into runs of one local calendar day.
 * @param entries Timeline entries, newest first.
 * @param now The current time.
 * @returns Groups of `{ key, when: 'today' | 'yesterday' | 'date', time, entries }`; `time` is the time of the first entry.
 */
export function groupByDay(entries, now = new Date()) {
  const today = dayKey(now);
  const yesterday = dayKey(new Date(new Date(now).setDate(new Date(now).getDate() - 1)));
  const groups = [];
  for (const entry of entries) {
    const key = dayKey(entry.time);
    const last = groups.at(-1);
    if (last?.key === key) {
      last.entries.push(entry);
    } else {
      groups.push({ key, when: key === today ? 'today' : key === yesterday ? 'yesterday' : 'date', time: entry.time, entries: [entry] });
    }
  }

  return groups;
}

// How many entries one "load earlier" adds, and the most the server keeps
export const PAGE = 300;
export const MAX = 2000;

// The next number of entries to ask for; null when everything the server keeps is already asked for
export const nextLimit = limit => limit >= MAX ? null : Math.min(limit + PAGE, MAX);
