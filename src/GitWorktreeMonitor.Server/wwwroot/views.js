import { el, shortSha, timeAgo, worktreeLabel } from './dom.js';

const KIND_LABEL = {
  added: '增', modified: '改', deleted: '删', renamed: '移', untracked: '新', conflicted: '冲',
};

const ACTIVITY_LABEL = {
  fileChanged: '改动', fileModified: '再次修改', fileReverted: '撤销改动', committed: '新提交',
  headMoved: 'HEAD 移动', branchSwitched: '切换分支', worktreeAdded: '新增 worktree', worktreeRemoved: '移除 worktree',
};

const sum = (files, key) => files.reduce((total, file) => total + file[key], 0);

const lineCounts = (added, removed) =>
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
        repo.worktrees.some(w => w.isActive) && el('span', { class: 'dot', title: '有活跃的 worktree' }),
        repo.overlaps.length > 0 && el('span', { class: 'badge', title: '重叠改动的文件数' }, `⚠ ${repo.overlaps.length}`),
        repo.error && el('span', { class: 'badge bad', title: repo.error }, '错误')))));
}

export function renderCards(container, state, actions) {
  const repo = actions.currentRepo();
  container.replaceChildren(el('div', { class: 'cards' }, repo.worktrees.map(w => {
    const files = w.uncommitted;
    const overlapping = repo.overlaps.filter(o => o.worktreeIds.includes(w.id)).length;
    return el('button', {
      type: 'button',
      class: `card${w.id === state.worktreeId ? ' selected' : ''}${w.isMissing || w.error ? ' broken' : ''}`,
      title: w.path,
      onclick: () => actions.selectWorktree(w.id),
    },
      el('span', { class: 'card-title' },
        w.isActive && el('span', { class: 'dot', title: '活跃' }),
        el('span', { class: 'branch' }, worktreeLabel(w)),
        w.isMain && el('span', { class: 'badge' }, '主目录')),
      el('span', { class: 'muted' }, `${w.name} · ${shortSha(w.headSha) || '尚无提交'}`),
      w.isMissing && el('span', { class: 'error' }, '目录缺失'),
      w.error && el('span', { class: 'error' }, w.error),
      !w.isMissing && !w.error && [
        el('span', {}, `未提交 ${files.length} 个文件 `,
          lineCounts(sum(files, 'added'), sum(files, 'removed'))),
        repo.baseBranch && w.ahead !== null && el('span', {},
          `相对 ${repo.baseBranch}：↑${w.ahead} ↓${w.behind} · ${w.sinceBase.length} 个文件`),
        w.omittedFiles > 0 && el('span', { class: 'warn' }, `另有 ${w.omittedFiles} 个文件未列出`),
        overlapping > 0 && el('span', { class: 'warn' }, `⚠ ${overlapping} 个文件与其他 worktree 重叠`),
        el('span', { class: 'muted' }, '最后活动：', timeAgo(w.lastActivity)),
      ]);
  })));
}

export function renderFiles(container, state, actions) {
  const repo = actions.currentRepo();
  const worktree = repo.worktrees.find(w => w.id === state.worktreeId);
  if (!worktree) {
    container.replaceChildren(el('p', { class: 'muted' }, '请选择一个 worktree。'));
    return;
  }

  const hasBase = repo.baseBranch !== null && worktree.ahead !== null;
  const scope = actions.currentScope();
  const files = scope === 'base' ? worktree.sinceBase : worktree.uncommitted;
  const scopeButton = (value, text) => el('button', {
    type: 'button', class: scope === value ? 'selected' : '', onclick: () => actions.selectScope(value),
  }, text);

  // replaceChildren would render false as text, so filter first
  container.replaceChildren(...[
    el('div', { class: 'files-head' },
      el('strong', {}, worktreeLabel(worktree)),
      el('div', { class: 'segmented' },
        scopeButton('uncommitted', '未提交'),
        hasBase && scopeButton('base', `相对 ${repo.baseBranch}`))),
    files.length === 0 ? el('p', { class: 'muted' }, '没有改动。') : el('ul', {}, files.map(file => {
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
          el('span', { class: `kind ${file.kind}` }, KIND_LABEL[file.kind]),
          el('span', { class: 'path' }, file.oldPath ? `${file.oldPath} → ${file.path}` : file.path),
          file.isBinary ? el('span', { class: 'muted' }, '二进制') : lineCounts(file.added, file.removed),
          others?.length > 0 && el('span', { class: 'warn overlap' }, `⚠ 也被 ${others.join('、')} 修改`)));
    })),
    worktree.omittedFiles > 0 && el('p', { class: 'warn' }, `文件过多，另有 ${worktree.omittedFiles} 个未列出。`),
  ].filter(Boolean));
}

export function renderTimeline(container, state, actions) {
  if (state.timeline.length === 0) {
    container.replaceChildren(el('li', { class: 'muted' }, '暂无记录。工具运行期间的变化会显示在这里。'));
    return;
  }

  container.replaceChildren(...state.timeline.map(entry => el('li', {},
    el('button', { type: 'button', onclick: () => actions.openEntry(entry) },
      el('span', { class: 'entry-head' },
        el('time', { title: new Date(entry.time).toLocaleString('zh-CN') },
          new Date(entry.time).toLocaleTimeString('zh-CN', { hour12: false })),
        el('span', { class: 'branch' }, actions.entryLabel(entry))),
      el('span', {}, el('span', { class: `activity ${entry.kind}` }, ACTIVITY_LABEL[entry.kind]), ' ', entry.path ?? ''),
      entry.detail && el('span', { class: 'muted' }, entry.detail)))));
}
