import { el, shortSha, timeAgo, worktreeLabel } from './dom.js';
import { formatText, t } from './i18n.js';

const collapsedCount = 10;
const maxDots = 6;
// Pixel geometry of a track
const inset = 12;
const stopWidth = 48;
const dotWidth = 14;
const tail = 36;

// What the user opened, kept across redraws; keyed by row, which stays put as branches grow
const openRows = new Set();
const fullLists = new Set();

const stopX = index => inset + index * stopWidth;

// The content security policy forbids style attributes, so positions go through the CSSOM
function mark(className, left, width, props = {}, ...children) {
  const node = el('span', { class: className, ...props }, ...children);
  node.style.setProperty('left', `${left}px`);
  if (width !== undefined) node.style.setProperty('width', `${width}px`);
  return node;
}

const commitRow = commit => el('div', { class: 'commit', title: commit.subject },
  el('span', { class: 'sha' }, shortSha(commit.sha)),
  el('span', { class: 'subject' }, commit.subject),
  el('span', { class: 'muted' }, timeAgo(commit.time)));

function commitList(key, commits) {
  const box = el('div', { class: 'commits' });
  const draw = () => {
    const shown = fullLists.has(key) ? commits : commits.slice(0, collapsedCount);
    const hidden = commits.length - shown.length;
    // Commits arrive newest first; list them oldest first, so the hidden older ones belong on top
    // replaceChildren would render false as text, so filter first
    box.replaceChildren(...[
      hidden > 0 && el('button', {
        type: 'button',
        onclick: () => {
          fullLists.add(key);
          draw();
        },
      }, t('ui.moreCommits', { count: hidden })),
      ...shown.toReversed().map(commitRow),
    ].filter(Boolean));
  };
  draw();
  return box;
}

// One row of the ruler, with a button that opens its commits underneath,
// or on top when above is set; header is a line that stays directly over the row
function row(key, commits, label, track, status, { above = false, header } = {}) {
  const group = el('div', { class: 'row-group' });
  let list = null;
  const toggle = commits.length > 0 && el('button', {
    type: 'button',
    class: 'toggle',
    title: t('ui.toggleCommits'),
    onclick: () => {
      if (!openRows.delete(key)) openRows.add(key);
      show();
      // Commits on top push the row down, possibly out of view
      if (above) toggle.scrollIntoView({ block: 'nearest' });
    },
  });
  const show = () => {
    const open = openRows.has(key);
    toggle.textContent = open ? (above ? '▴' : '▾') : '▸';
    toggle.setAttribute('aria-expanded', String(open));
    list?.remove();
    list = open ? commitList(key, commits) : null;
    if (!list) return;
    if (above) group.prepend(list);
    else group.append(list);
  };
  // append would render a missing header as text, so filter first
  group.append(...[header, el('div', { class: 'row' },
    toggle || el('span'),
    el('span', { class: 'label' }, label),
    // Before the track, so the status stays visible when a wide track has to scroll
    el('span', { class: 'status' }, status),
    track)].filter(Boolean));
  if (toggle) show();
  return group;
}

export function renderRuler(container, repo, selectedId, onSelect) {
  const { baseWorktreeIds, stops, baseCommits, lanes, unrelatedWorktreeIds } = repo.ruler;
  const byId = new Map(repo.worktrees.map(w => [w.id, w]));

  const chip = id => {
    const w = byId.get(id);
    if (!w) return null;
    return el('button', {
      type: 'button',
      class: `chip${id === selectedId ? ' selected' : ''}`,
      // The name may be cut off, so the tooltip repeats it
      title: [worktreeLabel(w), w.path, w.error && formatText(w.error)].filter(Boolean).join('\n'),
      onclick: () => onSelect(id),
    },
      el('span', { class: w.isActive ? 'dot' : 'dot idle' }),
      el('span', { class: 'name' }, worktreeLabel(w)),
      // Shown on the chip because a lane can hold both readable and broken worktrees
      w.isMissing && el('span', { class: 'badge bad' }, t('ui.missing')),
      w.error && el('span', { class: 'badge bad' }, t('ui.error')),
      w.uncommitted.length > 0 && el('span', { class: 'badge' }, t('ui.uncommittedBadge', { count: w.uncommitted.length })));
  };

  const others = (message, ids) => ids.length > 0 && el('div', { class: 'unrelated' },
    message && el('p', { class: 'muted' }, message),
    ids.map(chip));

  if (stops.length === 0) {
    container.replaceChildren(...[
      el('p', { class: 'muted' }, t(repo.baseBranch ? 'ui.noCommits' : 'ui.noBaseBranch')),
      others(null, unrelatedWorktreeIds),
    ].filter(Boolean));
    return;
  }

  const stopIndex = new Map(stops.map((stop, index) => [stop.sha, index]));
  const tip = stops.at(-1);
  const track = (...marks) => el('span', { class: 'track' }, stops.map((_, index) => mark('guide', stopX(index))), marks);

  const names = sha => lanes.find(l => l.sha === sha)?.worktreeIds
    .map(id => byId.get(id))
    .filter(Boolean)
    .map(worktreeLabel)
    .join(t('list.separator'));
  const onBase = new Set([...stops, ...baseCommits].map(c => c.sha));
  const nameOf = sha => onBase.has(sha) ? repo.baseBranch : names(sha) ?? shortSha(sha);

  // Commit counts between neighbouring stops
  const gaps = stops.length > 1 && el('div', { class: 'row gaps' }, el('span'), el('span'), el('span'),
    el('span', { class: 'track' }, stops.slice(1).map((stop, index) => {
      const count = stops[index].commitsToTip - stop.commitsToTip;
      return mark('gap', stopX(index), stopWidth, { title: t('ui.commitGap', { count }) }, `⋯${count}`);
    })));

  const baseRow = row(`${repo.id}:base`, baseCommits,
    [el('span', { class: 'base', title: repo.baseBranch }, repo.baseBranch), baseWorktreeIds.map(chip)],
    track(
      mark('line main', stopX(0), stopX(stops.length - 1) - stopX(0)),
      stops.map((stop, index) => mark('point main', stopX(index), undefined, { title: shortSha(stop.sha) }))),
    el('span', { class: 'sha' }, shortSha(tip.sha)),
    // The commits go on top, which leaves the newest one next to the branch
    { above: true, header: gaps });

  const branchMarks = lane => {
    const from = stopX(stopIndex.get(lane.forkSha));
    const count = lane.commits.length;
    if (count === 0) return mark('point', from, undefined, { title: shortSha(lane.sha) });
    const shown = Math.min(count, maxDots);
    return [
      mark('elbow', from),
      mark('line', from, shown * dotWidth),
      lane.commits.slice(0, shown).reverse().map((commit, index) =>
        mark('point hollow', from + (index + 1) * dotWidth, undefined, { title: `${shortSha(commit.sha)} ${commit.subject}` })),
      count > shown && mark('more', from + shown * dotWidth + 10, undefined, {}, `+${count - shown}`),
    ];
  };

  // The ruler is drawn against the base branch of the repository; say so for worktrees that are compared with another one
  const ownBases = lane => lane.worktreeIds
    .map(id => byId.get(id))
    .filter(w => w?.baseOverride && w.baseOverride === w.baseBranch)
    .map(w => el('span', { class: 'muted', title: t('ui.ownBaseRuler', { base: repo.baseBranch }) },
      t('ui.ownBase', { base: w.baseOverride })));

  const laneStatus = lane => [
    ownBases(lane),
    lane.relation && el('span', { class: `relation ${lane.relation}` },
      t(`ui.relation.${lane.relation}`, { base: repo.baseBranch })),
    lane.ahead > 0 && el('span', { class: 'plus' }, `↑${lane.ahead}`),
    lane.behind > 0 && el('span', { class: 'minus' }, `↓${lane.behind}`),
    lane.stackedOnSha && el('span', { class: 'muted' }, t('ui.stackedOn', { name: nameOf(lane.stackedOnSha) })),
    lane.mergedFrom.map(sha => el('span', { class: 'merged' }, t('ui.mergedFrom', { name: nameOf(sha) }))),
  ];

  const ruler = el('div', { class: 'ruler' }, [
    baseRow,
    ...lanes.map(lane => row(`${repo.id}:${lane.worktreeIds[0]}`, lane.commits,
      lane.worktreeIds.map(chip), track(branchMarks(lane)), laneStatus(lane))),
    others(t('ui.unrelated'), unrelatedWorktreeIds),
  ].filter(Boolean));
  ruler.style.setProperty('--track', `${stopX(stops.length - 1) + maxDots * dotWidth + tail}px`);
  container.replaceChildren(ruler);
}
