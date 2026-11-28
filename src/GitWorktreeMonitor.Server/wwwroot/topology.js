import { el, shortSha, worktreeLabel } from './dom.js';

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
      w.uncommitted.length > 0 && el('span', { class: 'badge' }, `${w.uncommitted.length} 未提交`));
  };

  const row = (node, text) => el('div', { class: 'node', title: node.subject },
    node.isBaseHead && el('span', { class: 'base' }, repo.baseBranch),
    node.worktreeIds.map(chip),
    node.worktreeIds.length === 0 && !node.isBaseHead && el('span', { class: 'fork' }, `◇ ${shortSha(node.sha)}`),
    el('span', { class: 'muted' }, text),
    node.mergedFrom.map(sha => el('span', { class: 'merged' }, `合并自 ${byHead.get(sha) ?? shortSha(sha)}`)),
    el('span', { class: 'muted subject' }, node.subject));

  const branch = node => {
    const text = node.commitsFromParent === 0 ? ''
      : node.children.length > 0 ? `共享 ${node.commitsFromParent} 个提交` : `独有 ${node.commitsFromParent} 个提交`;
    return el('li', {}, row(node, text), node.children.length > 0 && el('ul', {}, node.children.map(branch)));
  };

  // The trunk runs vertically from new to old: base tip on top, branches hanging from their fork points
  const trunk = root => {
    const chain = [];
    for (let node = root; node; node = node.children.find(c => c.isOnTrunk)) chain.push(node);
    chain.reverse();
    let ahead = 0;
    return el('ol', { class: 'trunk' }, chain.map((node, index) => {
      const text = index === 0 ? '' : `之后基准又前进 ${ahead} 个提交`;
      ahead += node.commitsFromParent;
      const sides = node.children.filter(c => !c.isOnTrunk);
      return el('li', {}, row(node, text), sides.length > 0 && el('ul', {}, sides.map(branch)));
    }));
  };

  const { roots, unrelatedWorktreeIds } = repo.topology;
  container.replaceChildren(el('div', { class: 'topology' }, [
    roots.length === 0 && el('p', { class: 'muted' }, '还没有可显示的提交。'),
    ...roots.map(root => root.isOnTrunk ? trunk(root) : el('ul', {}, branch(root))),
    unrelatedWorktreeIds.length > 0 && el('div', { class: 'unrelated' },
      el('p', { class: 'muted' }, '与基准分支没有共同历史，或分叉点早于最近 2000 个提交：'),
      unrelatedWorktreeIds.map(chip)),
  ].filter(Boolean)));
}
