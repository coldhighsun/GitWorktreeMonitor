import { el, shortSha, timeAgo, worktreeLabel } from './dom.js';
import { formatText, locale, t } from './i18n.js';

const sum = (files, key) => files.reduce((total, file) => total + file[key], 0);

// A modified text file with no added or removed lines (for example a mode-only change)
export const isContentUnchanged = file =>
  file.kind === 'modified' && !file.isBinary && file.added === 0 && file.removed === 0;

const visibleFiles = (files, hide) => hide ? files.filter(file => !isContentUnchanged(file)) : files;

const lineCounts =(added, removed) =>
  el('span', { class: 'counts' }, el('span', { class: 'plus' }, `+${added}`), ' ', el('span', { class: 'minus' }, `−${removed}`));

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
        repo.overlaps.length > 0 && el('span', { class: 'badge', title: t('ui.overlapCount') }, `⚠ ${repo.overlaps.length}`),
        repo.error && el('span', { class: 'badge bad', title: formatText(repo.error) }, t('ui.error'))))));
}

export function renderCards(container, state, actions) {
  const repo = actions.currentRepo();
  container.replaceChildren(el('div', { class: 'cards' }, repo.worktrees.map(w => {
    const files = visibleFiles(w.uncommitted, state.hideUnchanged);
    const overlapping = repo.overlaps.filter(o => o.worktreeIds.includes(w.id)).length;
    return el('button', {
      type: 'button',
      class: `card${w.id === state.worktreeId ? ' selected' : ''}${w.isMissing || w.error ? ' broken' : ''}`,
      title: w.path,
      onclick: () => actions.selectWorktree(w.id),
    },
      el('span', { class: 'card-title' },
        w.isActive && el('span', { class: 'dot', title: t('ui.active') }),
        el('span', { class: 'branch' }, worktreeLabel(w)),
        w.isMain && el('span', { class: 'badge' }, t('ui.mainWorktree'))),
      el('span', { class: 'muted' }, `${w.name} · ${shortSha(w.headSha) || t('ui.noCommitYet')}`),
      w.isMissing && el('span', { class: 'error' }, t('ui.missing')),
      w.error && el('span', { class: 'error' }, formatText(w.error)),
      !w.isMissing && !w.error && [
        el('span', {}, t('ui.uncommittedFiles', { count: files.length }), ' ',
          lineCounts(sum(files, 'added'), sum(files, 'removed'))),
        repo.baseBranch && w.ahead !== null && el('span', {},
          t('ui.sinceBase', { base: repo.baseBranch, ahead: w.ahead, behind: w.behind, count: visibleFiles(w.sinceBase, state.hideUnchanged).length })),
        w.omittedFiles > 0 && el('span', { class: 'warn' }, t('ui.omittedFiles', { count: w.omittedFiles })),
        overlapping > 0 && el('span', { class: 'warn' }, t('ui.overlappingFiles', { count: overlapping })),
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

  const hasBase = repo.baseBranch !== null && worktree.ahead !== null;
  const scope = actions.currentScope();
  const allFiles = scope === 'base' ? worktree.sinceBase : worktree.uncommitted;
  const files = visibleFiles(allFiles, state.hideUnchanged);
  const hiddenCount = allFiles.length - files.length;
  const scopeButton = (value, text) => el('button', {
    type: 'button', class: scope === value ? 'selected' : '', onclick: () => actions.selectScope(value),
  }, text);

  // replaceChildren would render false as text, so filter first
  container.replaceChildren(...[
    el('div', { class: 'files-head' },
      el('strong', {}, worktreeLabel(worktree)),
      el('div', { class: 'segmented' },
        scopeButton('uncommitted', t('ui.uncommitted')),
        hasBase && scopeButton('base', t('ui.relativeToBase', { base: repo.baseBranch })))),
    el('label', { class: 'check' },
      el('input', {
        type: 'checkbox',
        checked: state.hideUnchanged,
        onchange: event => actions.setHideUnchanged(event.target.checked),
      }),
      el('span', {}, t('ui.hideUnchanged'), hiddenCount > 0 && ` (${t('ui.hiddenCount', { count: hiddenCount })})`)),
    files.length === 0 ? el('p', { class: 'muted' }, t('ui.noChanges')) : el('ul', {}, files.map(file => {
      const others = repo.overlaps
        .find(o => o.path === file.path && o.worktreeIds.includes(worktree.id))?.worktreeIds
        .filter(id => id !== worktree.id)
        .map(id => repo.worktrees.find(w => w.id === id))
        .filter(Boolean)
        .map(worktreeLabel);
      return el('li', {},
        el('button', {
          type: 'button',
          class: file.path === state.path ? 'selected' : '',
          onclick: () => actions.selectFile(file.path),
        },
          el('span', { class: `kind ${file.kind}` }, t(`file.kind.${file.kind}`)),
          el('span', { class: 'path' }, file.oldPath ? `${file.oldPath} → ${file.path}` : file.path),
          file.isBinary ? el('span', { class: 'muted' }, t('ui.binary')) : lineCounts(file.added, file.removed),
          others?.length > 0 && el('span', { class: 'warn overlap' },
            t('ui.alsoModifiedBy', { names: others.join(t('list.separator')) }))));
    })),
    worktree.omittedFiles > 0 && el('p', { class: 'warn' }, t('ui.tooManyFiles', { count: worktree.omittedFiles })),
  ].filter(Boolean));
}

export function renderTimeline(container, state, actions) {
  if (state.timeline.length === 0) {
    container.replaceChildren(el('li', { class: 'muted' }, t('ui.noTimeline')));
    return;
  }

  container.replaceChildren(...state.timeline.map(entry => {
    const detail = entry.text ? formatText(entry.text) : entry.detail;
    return el('li', {}, el('button', { type: 'button', onclick: () => actions.openEntry(entry) },
      el('span', { class: 'entry-head' },
        el('time', { title: new Date(entry.time).toLocaleString(locale()) },
          new Date(entry.time).toLocaleTimeString(locale(), { hour12: false })),
        el('span', { class: 'branch' }, actions.entryLabel(entry))),
      el('span', {}, el('span', { class: `activity ${entry.kind}` }, t(`activity.kind.${entry.kind}`)), ' ', entry.path ?? ''),
      detail && el('span', { class: 'muted' }, detail)));
  }));
}
