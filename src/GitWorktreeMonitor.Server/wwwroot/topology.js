import { el, shortSha, timeAgo, worktreeLabel } from './dom.js';
import { t } from './i18n.js';

const collapsedCount = 10;

// Segments the user expanded, kept across redraws; keyed by the oldest commit, which stays put as a branch grows
const expanded = new Set();

const commitRow = commit => el('div', { class: 'commit', title: commit.subject },
  el('span', { class: 'fork' }, shortSha(commit.sha)),
  el('span', { class: 'subject' }, commit.subject),
  el('span', { class: 'muted' }, timeAgo(commit.time)));

function commitList(commits) {
  if (commits.length === 0) return null;

  const key = commits.at(-1).sha;
  const box = el('div', { class: 'commits' });
  const draw = () => {
    const shown = expanded.has(key) ? commits : commits.slice(0, collapsedCount);
    const hidden = commits.length - shown.length;
    // replaceChildren would render false as text, so filter first
    box.replaceChildren(...[
      ...shown.map(commitRow),
      hidden > 0 && el('button', {
        type: 'button',
        onclick: () => {
          expanded.add(key);
          draw();
        },
      }, t('ui.moreCommits', { count: hidden })),
    ].filter(Boolean));
  };
  draw();
  return box;
}

export function renderTopology(container, repo, selectedId, onSelect) {
  const byId = new Map(repo.worktrees.map(w => [w.id, w]));
  const byHead = new Map(repo.worktrees.filter(w => w.headSha).map(w => [w.headSha, worktreeLabel(w)]));

  const chip = id => {
    const w = byId.get(id);
    if (!w) return null;
    return el('button', {
      type: 'button',
      class: `chip${id === selectedId ? ' selected' : ''}`,
      title: w.path,
      onclick: () => onSelect(id),
    },
      el('span', { class: w.isActive ? 'dot' : 'dot idle' }),
      worktreeLabel(w),
      w.uncommitted.length > 0 && el('span', { class: 'badge' }, t('ui.uncommittedBadge', { count: w.uncommitted.length })));
  };

  const row = (node, text) => el('div', { class: 'node', title: node.subject },
    node.isBaseHead && el('span', { class: 'base' }, repo.baseBranch),
    node.worktreeIds.map(chip),
    node.worktreeIds.length === 0 && !node.isBaseHead && el('span', { class: 'fork' }, `◇ ${shortSha(node.sha)}`),
    el('span', { class: 'muted' }, text),
    node.mergedFrom.map(sha => el('span', { class: 'merged' }, t('ui.mergedFrom', { name: byHead.get(sha) ?? shortSha(sha) }))),
    // The commit list below starts with this node, so only a node without one shows its subject here
    node.commits.length === 0 && el('span', { class: 'muted subject' }, node.subject));

  const branch = node => {
    const text = node.commitsFromParent === 0 ? ''
      : t(node.children.length > 0 ? 'ui.sharedCommits' : 'ui.ownCommits', { count: node.commitsFromParent });
    return el('li', {}, row(node, text), commitList(node.commits),
      node.children.length > 0 && el('ul', {}, node.children.map(branch)));
  };

  // The trunk runs vertically from new to old: base tip on top, branches hanging from their fork points
  const trunk = root => {
    const chain = [];
    for (let node = root; node; node = node.children.find(c => c.isOnTrunk)) chain.push(node);
    chain.reverse();
    let ahead = 0;
    return el('ol', { class: 'trunk' }, chain.map((node, index) => {
      const text = index === 0 ? '' : t('ui.baseAhead', { count: ahead });
      ahead += node.commitsFromParent;
      const sides = node.children.filter(c => !c.isOnTrunk);
      return el('li', {}, row(node, text), commitList(node.commits), sides.length > 0 && el('ul', {}, sides.map(branch)));
    }));
  };

  const { roots, unrelatedWorktreeIds } = repo.topology;
  container.replaceChildren(el('div', { class: 'topology' }, [
    roots.length === 0 && el('p', { class: 'muted' }, t('ui.noCommits')),
    ...roots.map(root => root.isOnTrunk ? trunk(root) : el('ul', {}, branch(root))),
    unrelatedWorktreeIds.length > 0 && el('div', { class: 'unrelated' },
      el('p', { class: 'muted' }, t('ui.unrelated')),
      unrelatedWorktreeIds.map(chip)),
  ].filter(Boolean)));
}
