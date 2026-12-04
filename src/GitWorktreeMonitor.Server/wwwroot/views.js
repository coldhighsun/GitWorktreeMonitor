import { baseOf, el, shortSha, timeAgo, worktreeLabel } from './dom.js';
import { formatText, locale, t } from './i18n.js';
import { filterEntries, groupByDay, nextLimit } from './timeline.js';

// How closely one worktree touches the others in an overlap; older servers sent only the level of the whole group
export const levelFor = (overlap, worktreeId) => overlap.levels?.[worktreeId] ?? overlap.level;

// The other worktrees a worktree is told about in an overlap: those whose lines touch its own when it touches any,
// otherwise everyone who changed the file (also what older servers, which do not say who touches whom, give)
export const othersIn = (overlap, worktreeId) => {
  const touching = overlap.touching?.[worktreeId];
  return touching?.length > 0 ? touching : overlap.worktreeIds.filter(id => id !== worktreeId);
};

// Overlaps whose changed lines touch, as opposed to different parts of the same file; with a worktree id, only
// those it takes part in with its own lines
export const regionOverlaps = (overlaps, worktreeId) =>
  overlaps.filter(o => (worktreeId === undefined ? o.level : levelFor(o, worktreeId)) === 'sameRegion').length;

const sum = (files, key) => files.reduce((total, file) => total + file[key], 0);

// A modified text file with no added or removed lines (for example a mode-only change)
export const isContentUnchanged = file =>
  file.kind === 'modified' && !file.isBinary && file.added === 0 && file.removed === 0;

const visibleFiles = (files, hide) => hide ? files.filter(file => !isContentUnchanged(file)) : files;

const lineCounts =(added, removed) =>
  el('span', { class: 'counts' }, el('span', { class: 'plus' }, `+${added}`), ' ', el('span', { class: 'minus' }, `−${removed}`));

// Groups files by folder; a folder holding only one sub-folder and no files is merged into it (a/b/c on one row)
export function buildTree(files) {
  const root = { name: '', path: '', dirs: new Map(), files: [] };
  for (const file of files) {
    const parts = file.path.split('/');
    parts.pop();
    let node = root;
    for (const part of parts) {
      if (!node.dirs.has(part)) {
        node.dirs.set(part, { name: part, path: node.path ? `${node.path}/${part}` : part, dirs: new Map(), files: [] });
      }
      node = node.dirs.get(part);
    }
    node.files.push(file);
  }

  const compress = node => {
    // Iterate a copy: the map is modified inside the loop
    for (const [key, child] of [...node.dirs]) {
      let merged = child;
      while (merged.files.length === 0 && merged.dirs.size === 1) {
        const [only] = merged.dirs.values();
        // key stays the path of the first folder in the chain, so a collapsed row survives the chain being split
        merged = { ...only, name: `${merged.name}/${only.name}`, key: merged.key ?? merged.path };
      }
      compress(merged);
      node.dirs.delete(key);
      node.dirs.set(merged.name, merged);
    }
    return node;
  };
  return compress(root);
}

const countFiles = node => node.files.length + [...node.dirs.values()].reduce((total, dir) => total + countFiles(dir), 0);

// List items for a tree node: folders first, then files, each sorted by name
function treeItems(node, fileRow, state, actions) {
  const byName = (a, b) => a.name.localeCompare(b.name);
  const dirs = [...node.dirs.values()].sort(byName).map(dir => {
    const key = dir.key ?? dir.path;
    const collapsed = state.collapsedDirs.has(key);
    // A collapsed folder hides the selected file, so mark the folder instead
    const holdsSelection = collapsed && state.path?.startsWith(`${dir.path}/`);
    return el('li', {},
      el('button', {
        type: 'button',
        class: holdsSelection ? 'dir has-selected' : 'dir',
        title: dir.path,
        'aria-expanded': String(!collapsed),
        onclick: () => actions.toggleDir(key),
      },
        el('span', { class: 'caret' }, collapsed ? '▸' : '▾'),
        el('span', { class: 'path' }, dir.name),
        el('span', { class: 'muted' }, String(countFiles(dir)))),
      !collapsed && el('ul', {}, treeItems(dir, fileRow, state, actions)));
  });
  const files = [...node.files]
    .sort((a, b) => a.path.split('/').pop().localeCompare(b.path.split('/').pop()))
    .map(file => fileRow(file, true));
  return [...dirs, ...files];
}

// Commands that remove a worktree for good; -d refuses to delete a branch git considers unmerged
export function cleanupCommands(repo, worktree) {
  const git = `git -C "${repo.path}"`;
  return worktree.cleanup === 'missing'
    ? [`${git} worktree prune`]
    : [`${git} worktree remove "${worktree.path}"`, `${git} branch -d "${worktree.branch}"`];
}

// Copies text to the clipboard and says so on the button for a moment
function copyButton(text) {
  const button = el('button', { type: 'button', title: t('ui.cleanup.hint') }, t('ui.cleanup.copy'));
  button.addEventListener('click', async () => {
    try {
      await navigator.clipboard.writeText(text);
      button.textContent = t('ui.cleanup.copied');
      setTimeout(() => { button.textContent = t('ui.cleanup.copy'); }, 1500);
    } catch {
      // Clipboard access can be denied; show the commands so they can be copied by hand
      button.replaceWith(el('code', { class: 'commands' }, text));
    }
  });
  return button;
}

const cleanupLabel = (repo, worktree) => t(`ui.cleanup.${worktree.cleanup}`, { base: baseOf(repo, worktree) });

// Marks a worktree that is compared with a branch of its own; red when that branch is gone and the repository's is used instead
const ownBaseBadge = (repo, worktree) => worktree.baseOverride && (worktree.baseOverride === worktree.baseBranch
  ? el('span', { class: 'badge', title: t('ui.ownBaseHint') }, t('ui.ownBase', { base: worktree.baseOverride }))
  : el('span', { class: 'badge bad', title: t('ui.ownBaseMissing', { name: worktree.baseOverride, base: repo.baseBranch }) },
    t('ui.ownBase', { base: worktree.baseOverride })));

export function renderSidebar(container, state, actions) {
  container.replaceChildren(...state.repos.map(repo =>
    el('li', {},
      el('button', {
        type: 'button',
        class: repo.id === state.repoId ? 'selected' : '',
        title: repo.path,
        onclick: () => actions.selectRepo(repo.id),
      },
        el('span', { class: 'repo-name' }, repo.name),
        repo.worktrees.some(w => w.isActive) && el('span', { class: 'dot', title: t('ui.activeRepository') }),
        repo.overlaps.length > 0 && el('span', {
          class: regionOverlaps(repo.overlaps) > 0 ? 'badge bad' : 'badge',
          title: regionOverlaps(repo.overlaps) > 0
            ? t('ui.overlapCountRegion', { count: regionOverlaps(repo.overlaps) })
            : t('ui.overlapCount'),
        }, `⚠ ${repo.overlaps.length}`),
        repo.error && el('span', { class: 'badge bad', title: formatText(repo.error) }, t('ui.error'))))));
}

export function renderCards(container, state, actions) {
  const repo = actions.currentRepo();
  container.replaceChildren(el('div', { class: 'cards' }, repo.worktrees.map(w => {
    const files = visibleFiles(w.uncommitted, state.hideUnchanged);
    const mine = repo.overlaps.filter(o => o.worktreeIds.includes(w.id));
    const overlapping = mine.length;
    const sameLines = regionOverlaps(mine, w.id);
    return el('button', {
      type: 'button',
      class: `card${w.id === state.worktreeId ? ' selected' : ''}${w.isMissing || w.error ? ' broken' : ''}`,
      title: w.path,
      onclick: () => actions.selectWorktree(w.id),
    },
      el('span', { class: 'card-title' },
        w.isActive && el('span', { class: 'dot', title: t('ui.active') }),
        el('span', { class: 'branch' }, worktreeLabel(w)),
        w.isMain && el('span', { class: 'badge' }, t('ui.mainWorktree')),
        ownBaseBadge(repo, w),
        w.cleanup && el('span', { class: 'badge', title: t('ui.cleanup.hint') }, cleanupLabel(repo, w))),
      el('span', { class: 'muted' }, `${w.name} · ${shortSha(w.headSha) || t('ui.noCommitYet')}`),
      w.isMissing && el('span', { class: 'error' }, t('ui.missing')),
      w.error && el('span', { class: 'error' }, formatText(w.error)),
      !w.isMissing && !w.error && [
        el('span', {}, t('ui.uncommittedFiles', { count: files.length }), ' ',
          lineCounts(sum(files, 'added'), sum(files, 'removed'))),
        baseOf(repo, w) && w.ahead !== null && el('span', {},
          t('ui.sinceBase', { base: baseOf(repo, w), ahead: w.ahead, behind: w.behind, count: visibleFiles(w.sinceBase, state.hideUnchanged).length })),
        w.remote && el('span', { class: w.remote.behind > 0 ? 'warn' : 'muted', title: t('ui.remoteHint') },
          t('ui.remoteSync', w.remote)),
        w.omittedFiles > 0 && el('span', { class: 'warn' }, t('ui.omittedFiles', { count: w.omittedFiles })),
        overlapping > 0 && el('span', { class: 'warn' }, t('ui.overlappingFiles', { count: overlapping }),
          sameLines > 0 && ` ${t('ui.overlappingLines', { count: sameLines })}`),
        el('span', { class: 'muted' }, t('ui.lastActivity'), timeAgo(w.lastActivity)),
      ]);
  })));
}

export function renderFiles(container, state, actions) {
  const repo = actions.currentRepo();
  const worktree = repo.worktrees.find(w => w.id === state.worktreeId);
  if (!worktree) {
    container.replaceChildren(el('p', { class: 'muted' }, t('ui.selectWorktree')));
    return;
  }

  const hasBase = baseOf(repo, worktree) != null && worktree.ahead !== null;
  const scope = actions.currentScope();
  const allFiles = scope === 'base' ? worktree.sinceBase : worktree.uncommitted;
  const files = visibleFiles(allFiles, state.hideUnchanged);
  const hiddenCount = allFiles.length - files.length;
  // One changed file; in the tree only the file name is shown unless the file was renamed
  const fileRow = (file, inTree) => {
    const overlap = repo.overlaps.find(o => o.path === file.path && o.worktreeIds.includes(worktree.id));
    const others = overlap && othersIn(overlap, worktree.id)
      .map(id => repo.worktrees.find(w => w.id === id))
      .filter(Boolean)
      .map(worktreeLabel);
    const level = overlap && levelFor(overlap, worktree.id);
    const name = file.oldPath ? `${file.oldPath} → ${file.path}` : inTree ? file.path.split('/').pop() : file.path;
    return el('li', {},
      el('button', {
        type: 'button',
        class: file.path === state.path ? 'selected' : '',
        title: file.path,
        onclick: () => actions.selectFile(file.path),
      },
        el('span', { class: `kind ${file.kind}` }, t(`file.kind.${file.kind}`)),
        el('span', { class: 'path' }, name),
        file.isBinary ? el('span', { class: 'muted' }, t('ui.binary')) : lineCounts(file.added, file.removed),
        // Different parts of the same file are only a hint, so they are drawn quietly; the same lines stand out
        others?.length > 0 && el('span', { class: `${level === 'sameFile' ? 'muted' : 'warn'} overlap` },
          t(level === 'sameRegion' ? 'ui.sameLinesAs' : 'ui.alsoModifiedBy', { names: others.join(t('list.separator')) }))));
  };
  const scopeButton = (value, text) => el('button', {
    type: 'button', class: scope === value ? 'selected' : '', onclick: () => actions.selectScope(value),
  }, text);

  // replaceChildren would render false as text, so filter first
  container.replaceChildren(...[
    el('div', { class: 'files-head' },
      el('strong', {}, worktreeLabel(worktree)),
      el('div', { class: 'segmented' },
        scopeButton('uncommitted', t('ui.uncommitted')),
        hasBase && scopeButton('base', t('ui.relativeToBase', { base: baseOf(repo, worktree) })))),
    worktree.cleanup && el('div', { class: 'cleanup' },
      el('span', { class: 'warn' }, cleanupLabel(repo, worktree)),
      copyButton(cleanupCommands(repo, worktree).join('\n'))),
    el('div', { class: 'file-options' },
      el('label', { class: 'check' },
        el('input', {
          type: 'checkbox',
          checked: state.hideUnchanged,
          onchange: event => actions.setHideUnchanged(event.target.checked),
        }),
        el('span', {}, t('ui.hideUnchanged'), hiddenCount > 0 && ` (${t('ui.hiddenCount', { count: hiddenCount })})`)),
      el('label', { class: 'check' },
        el('input', {
          type: 'checkbox',
          checked: state.treeView,
          onchange: event => actions.setTreeView(event.target.checked),
        }),
        el('span', {}, t('ui.treeView')))),
    files.length === 0 ? el('p', { class: 'muted' }, t('ui.noChanges'))
      : state.treeView ? el('ul', { class: 'tree' }, treeItems(buildTree(files), fileRow, state, actions))
      : el('ul', {}, files.map(file => fileRow(file, false))),
    worktree.omittedFiles > 0 && el('p', { class: 'warn' }, t('ui.tooManyFiles', { count: worktree.omittedFiles })),
  ].filter(Boolean));
}

export function renderTimeline(container, state, actions) {
  if (state.timeline.length === 0) {
    container.replaceChildren(el('li', { class: 'muted' }, t('ui.noTimeline')));
    return;
  }

  const shown = filterEntries(state.timeline, state.timelineFilter);
  const entryRow = entry => {
    const detail = entry.text ? formatText(entry.text) : entry.detail;
    return el('li', {}, el('button', { type: 'button', onclick: () => actions.openEntry(entry) },
      el('span', { class: 'entry-head' },
        el('time', { title: new Date(entry.time).toLocaleString(locale()) },
          new Date(entry.time).toLocaleTimeString(locale(), { hour12: false })),
        el('span', { class: 'branch' }, actions.entryLabel(entry))),
      el('span', {}, el('span', { class: `activity ${entry.kind}` }, t(`activity.kind.${entry.kind}`)), ' ', entry.path ?? ''),
      detail && el('span', { class: 'muted' }, detail)));
  };
  const dayTitle = group => group.when === 'date'
    ? new Date(group.time).toLocaleDateString(locale(), { year: 'numeric', month: 'short', day: 'numeric' })
    : t(`ui.${group.when}`);

  // Entries beyond the ones loaded may still match, so offer to fetch more even when nothing matches yet
  const more = nextLimit(state.timelineLimit) !== null && state.timeline.length >= state.timelineLimit
    && el('li', { class: 'more' }, el('button', { type: 'button', onclick: () => actions.loadMoreTimeline() }, t('ui.timelineMore')));
  container.replaceChildren(...[
    shown.length === 0 && el('li', { class: 'muted' }, t('ui.timelineNoMatch')),
    ...groupByDay(shown).flatMap(group => [el('li', { class: 'day' }, dayTitle(group)), ...group.entries.map(entryRow)]),
    more,
  ].filter(Boolean));
}
