import * as api from './api.js';
import { baseOf, el, relativeTime, worktreeLabel } from './dom.js';
import { renderDiff } from './diff.js';
import { formatText, setLanguage, t, translatePage } from './i18n.js';
import * as notify from './notify.js';
import { setUpFilesResizer, setUpTimelineResizer } from './resize.js';
import { renderRuler } from './ruler.js';
import { GROUPS, MAX, PAGE, nextLimit } from './timeline.js';
import { setUpSidebarToggle, setUpTimelineToggle } from './sidebar.js';
import { renderCards, renderFiles, renderSidebar, renderTimeline } from './views.js';

const $ = selector => document.querySelector(selector);

const state = {
  repos: [],
  repoId: localStorage.getItem('gwm.repo'),
  tab: localStorage.getItem('gwm.tab') ?? 'cards',
  worktreeId: null,
  scope: 'uncommitted',
  // Hide files whose content did not change; on unless the user turned it off
  hideUnchanged: localStorage.getItem('gwm.hideUnchanged') !== 'false',
  // Show changed files grouped by folder instead of a flat list; off unless the user turned it on
  treeView: localStorage.getItem('gwm.treeView') === 'true',
  // Folders the user collapsed in the tree view (full folder paths), kept in memory only
  collapsedDirs: new Set(),
  path: null,
  timeline: [],
  timelineRepo: null,
  // How many entries were asked for; grows when the user loads earlier ones
  timelineLimit: PAGE,
  // What the timeline shows; the groups are remembered, the worktree and the text start over with each repository
  timelineFilter: { worktreeId: '', query: '', groups: loadGroups() },
  diffKey: null,
  diffTarget: null,
};

// The worktree last chosen in each repository, by repository id
const chosenWorktrees = JSON.parse(localStorage.getItem('gwm.worktrees') ?? '{}');

function chooseWorktree(id) {
  state.worktreeId = id;
  chosenWorktrees[state.repoId] = id;
  localStorage.setItem('gwm.worktrees', JSON.stringify(chosenWorktrees));
}

// Failed actions by the selector of their message element, kept to redraw them after a language switch
const errors = new Map();

const errorText = error => error.text ? formatText(error.text) : error.message;

function showError(selector) {
  const error = errors.get(selector);
  $(selector).hidden = !error;
  $(selector).textContent = error ? errorText(error) : '';
}

// The groups of activity the user switched on, all of them at first
function loadGroups() {
  try {
    const saved = JSON.parse(localStorage.getItem('gwm.timelineGroups'));
    if (Array.isArray(saved)) return new Set(saved.filter(group => GROUPS.includes(group)));
  } catch {
    // A damaged value is the same as none
  }

  return new Set(GROUPS);
}

const currentRepo = () => state.repos.find(r => r.id === state.repoId);
const currentWorktree = () => currentRepo()?.worktrees.find(w => w.id === state.worktreeId);

// The "since base" view is unavailable without a base branch
function currentScope() {
  const worktree = currentWorktree();
  return state.scope === 'base' && baseOf(currentRepo(), worktree) && worktree?.ahead !== null ? 'base' : 'uncommitted';
}

const actions = {
  currentRepo,
  currentScope,
  selectRepo(id) {
    state.repoId = id;
    state.worktreeId = state.path = null;
    state.collapsedDirs.clear();
    localStorage.setItem('gwm.repo', id);
    errors.delete('#repo-error');
    showError('#repo-error');
    render();
  },
  selectWorktree(id) {
    if (state.worktreeId !== id) {
      state.path = null;
      state.collapsedDirs.clear();
    }
    chooseWorktree(id);
    render();
  },
  selectScope(scope) {
    state.scope = scope;
    state.collapsedDirs.clear();
    render();
  },
  setHideUnchanged(hide) {
    state.hideUnchanged = hide;
    localStorage.setItem('gwm.hideUnchanged', String(hide));
    render();
  },
  setTreeView(on) {
    state.treeView = on;
    localStorage.setItem('gwm.treeView', String(on));
    render();
  },
  toggleDir(dir) {
    if (!state.collapsedDirs.delete(dir)) state.collapsedDirs.add(dir);
    render();
  },
  selectFile(path) {
    state.path = path;
    render();
  },
  openEntry(entry) {
    if (!currentRepo()?.worktrees.some(w => w.id === entry.worktreeId)) return;
    chooseWorktree(entry.worktreeId);
    state.path = entry.path;
    if (entry.path) state.scope = 'uncommitted';
    // Committed files only show up in the "since base" view
    const worktree = currentWorktree();
    if (entry.path && !worktree.uncommitted.some(f => f.path === entry.path)
        && worktree.sinceBase.some(f => f.path === entry.path)) state.scope = 'base';
    render();
  },
  async loadMoreTimeline() {
    const limit = nextLimit(state.timelineLimit);
    const repo = state.repoId;
    if (limit === null || !repo) return;
    try {
      const entries = await api.getTimeline(repo, limit);
      if (state.repoId !== repo) return;
      state.timelineLimit = limit;
      mergeTimeline(entries);
      showTimelineTools();
      renderTimeline($('#timeline'), state, actions);
    } catch {
      // The button stays, so it can be tried again
    }
  },
  entryLabel(entry) {
    const worktree = currentRepo()?.worktrees.find(w => w.id === entry.worktreeId);
    return worktree ? worktreeLabel(worktree) : entry.worktreeName;
  },
};

function render() {
  if (!currentRepo() && state.repos.length > 0) {
    state.repoId = state.repos[0].id;
    state.worktreeId = state.path = null;
  }
  const repo = currentRepo();
  if (repo && !currentWorktree()) {
    // Back to the last choice, or the first worktree if there is none or it no longer exists
    const chosen = repo.worktrees.find(w => w.id === chosenWorktrees[repo.id]);
    state.worktreeId = (chosen ?? repo.worktrees[0])?.id ?? null;
    state.path = null;
  }

  renderSidebar($('#repo-list'), state, actions);
  $('#empty').hidden = state.repos.length > 0;
  $('#content').hidden = !repo;
  $('#repo-settings').hidden = !repo;

  loadTimeline();
  renderTimeline($('#timeline'), state, actions);
  if (!repo) return;

  const input = $('#base-branch');
  if (document.activeElement !== input) input.value = repo.baseBranch ?? '';
  showBaseRemote(repo);
  showWorktreeBase(repo);
  $('#mute-repo').checked = notify.mutedRepos().has(repo.id);
  $('#repo-banner').hidden = !repo.error;
  $('#repo-banner').textContent = formatText(repo.error);
  for (const button of document.querySelectorAll('[data-tab]')) {
    button.classList.toggle('selected', button.dataset.tab === state.tab);
  }

  if (state.tab === 'topology') renderRuler($('#overview'), repo, state.worktreeId, actions.selectWorktree);
  else renderCards($('#overview'), state, actions);
  renderFiles($('#files'), state, actions);
  updateDiff();
}

// The base branch of the selected worktree; empty means it follows the repository
function showWorktreeBase(repo) {
  const worktree = repo.worktrees.find(w => w.id === state.worktreeId);
  const form = $('#worktree-base');
  form.hidden = !worktree || !repo.baseBranch;
  if (form.hidden) return;

  const input = $('#worktree-base-input');
  input.placeholder = t('ui.worktreeBasePlaceholder', { base: repo.baseBranch });
  // Leave the field alone while it is being edited; switching to another worktree replaces its text
  if (document.activeElement !== input || input.dataset.worktree !== worktree.id) {
    input.value = worktree.baseOverride ?? '';
  }

  input.dataset.worktree = worktree.id;
  const note = $('#worktree-base-note');
  note.hidden = !worktree.baseOverride || worktree.baseOverride === worktree.baseBranch;
  note.textContent = note.hidden ? '' : t('ui.ownBaseMissing', { name: worktree.baseOverride, base: repo.baseBranch });
}

// How the base branch compares with its remote; a warning when it is behind, because every "behind" number depends on it
function showBaseRemote(repo) {
  const node = $('#base-remote');
  const remote = repo.baseRemote;
  node.hidden = !remote || !repo.baseBranch;
  if (node.hidden) return;
  const params = { ...remote, base: repo.baseBranch };
  node.className = remote.behind > 0 ? 'warn' : 'muted';
  node.title = t('ui.remoteHint');
  node.textContent = t(remote.behind > 0 ? 'ui.baseRemoteStale' : 'ui.baseRemote', params);
}

// Brings the controls above the timeline in line with the filter; the choice of worktree lists the ones with entries
function showTimelineTools() {
  const filter = state.timelineFilter;
  const query = $('#timeline-query');
  if (document.activeElement !== query) query.value = filter.query;
  for (const box of document.querySelectorAll('#timeline-groups [data-group]')) {
    box.checked = filter.groups.has(box.dataset.group);
  }

  const labels = new Map();
  for (const entry of state.timeline) {
    if (!labels.has(entry.worktreeId)) labels.set(entry.worktreeId, actions.entryLabel(entry));
  }

  const select = $('#timeline-worktree');
  const options = [new Option(t('ui.allWorktrees'), ''), ...[...labels].map(([id, label]) => new Option(label, id))];
  // A worktree that has no entry any more cannot stay chosen
  if (filter.worktreeId !== '' && !labels.has(filter.worktreeId)) filter.worktreeId = '';
  select.replaceChildren(...options);
  select.value = filter.worktreeId;
}

function mergeTimeline(entries) {
  const byId = new Map(state.timeline.map(e => [e.id, e]));
  for (const entry of entries) {
    const old = byId.get(entry.id);
    if (!old || new Date(entry.time) >= new Date(old.time)) byId.set(entry.id, entry);
  }
  state.timeline = [...byId.values()].sort((a, b) => new Date(b.time) - new Date(a.time)).slice(0, state.timelineLimit);
}

async function loadTimeline() {
  if (state.timelineRepo === state.repoId) return;
  const repo = state.repoId;
  state.timelineRepo = repo;
  state.timeline = [];
  state.timelineLimit = PAGE;
  state.timelineFilter.worktreeId = '';
  state.timelineFilter.query = '';
  showTimelineTools();
  if (!currentRepo()) return;
  try {
    const entries = await api.getTimeline(repo);
    if (state.repoId !== repo) return;
    mergeTimeline(entries);
    showTimelineTools();
    renderTimeline($('#timeline'), state, actions);
  } catch {
    state.timelineRepo = null;
  }
}

function showDiffMessage(text) {
  $('#diff').replaceChildren(el('p', { class: 'muted' }, text));
}

async function updateDiff() {
  const worktree = currentWorktree();
  const scope = currentScope();
  const file = (scope === 'base' ? worktree?.sinceBase : worktree?.uncommitted)?.find(f => f.path === state.path);
  if (!file) {
    state.diffKey = state.diffTarget = null;
    showDiffMessage(t(state.path ? 'ui.fileGone' : 'ui.selectFile'));
    return;
  }

  // Request again only when the file content, scope or base changed
  const target = [worktree.id, scope, file.path].join('\n');
  const key = [target, file.fingerprint, baseOf(currentRepo(), worktree), worktree.headSha].join('\n');
  if (key === state.diffKey) return;
  state.diffKey = key;
  const container = $('#diff');
  if (state.diffTarget !== target) {
    state.diffTarget = target;
    showDiffMessage(t('ui.loading'));
    container.scrollTop = 0;
  }

  try {
    const diff = await api.getDiff(worktree.id, file.path, scope);
    if (state.diffKey !== key) return;
    const { scrollTop, scrollLeft } = container;
    renderDiff(container, diff);
    container.scrollTo(scrollLeft, scrollTop);
  } catch (error) {
    if (state.diffKey !== key) return;
    state.diffKey = null;
    showDiffMessage(error.status === 404 ? t('ui.fileGone') : errorText(error));
  }
}

// Shared form submission handling: clear the old error, show the new one
async function attempt(errorSelector, work) {
  errors.delete(errorSelector);
  showError(errorSelector);
  try {
    await work();
  } catch (error) {
    errors.set(errorSelector, error);
    showError(errorSelector);
  }
}

// The settings as last saved on the server; it replaces them as a whole, so every save sends the complete set
let settings = { idleMinutes: 5, pollSeconds: null, activeMinutes: null, ignoredDirectories: [] };

const numberOrNull = text => text.trim() === '' ? null : Number(text);

function showSettings() {
  $('#idle-minutes').value = settings.idleMinutes;
  $('#poll-seconds').value = settings.pollSeconds ?? '';
  $('#active-minutes').value = settings.activeMinutes ?? '';
  $('#ignored-dirs').value = settings.ignoredDirectories.join('\n');
}

// A rejected value stays in its field next to the error; the saved settings are left as they were
// Saves run one after another, each merging into the result of the previous one; otherwise two quick edits
// (tabbing from one field to the next) would both start from the same stale settings and the later one would undo the earlier
let pendingSave = Promise.resolve();

function saveSettings(change) {
  const run = () => attempt('#settings-error', async () => {
    settings = await api.saveSettings({ ...settings, ...change });
    showSettings();
  });
  pendingSave = pendingSave.then(run, run);
  return pendingSave;
}

function showPermission() {
  $('#notify-status').textContent = notify.permissionText();
  $('#enable-notifications').hidden = !notify.canRequest();
}

function switchLanguage(next) {
  setLanguage(next);
  showPermission();
  for (const selector of errors.keys()) showError(selector);
  // The diff pane holds translated text too, so draw it again
  state.diffKey = state.diffTarget = null;
  render();
}

function upsert(repo) {
  const index = state.repos.findIndex(r => r.id === repo.id);
  if (index < 0) state.repos.push(repo);
  else state.repos[index] = repo;
}

// Show or clear the in-progress state of a form: lock its controls and swap the submit label
function setFormBusy(form, busy, idleKey, busyKey) {
  form.classList.toggle('busy', busy);
  form.setAttribute('aria-busy', String(busy));
  for (const control of form.querySelectorAll('input, button')) control.disabled = busy;
  form.querySelector('button[type="submit"]').textContent = t(busy ? busyKey : idleKey);
}

// Run a form submission with its busy state, ignoring repeat submits while it is running
async function submitBusy(form, idleKey, busyKey, errorSelector, work) {
  if (form.classList.contains('busy')) return;
  setFormBusy(form, true, idleKey, busyKey);
  try {
    await attempt(errorSelector, work);
  } finally {
    setFormBusy(form, false, idleKey, busyKey);
  }
}

function setUpControls() {
  // Adding and re-reading a repository can take a while (git scan), so show progress
  $('#add-form').addEventListener('submit', event => {
    event.preventDefault();
    submitBusy($('#add-form'), 'ui.add', 'ui.adding', '#add-error', async () => {
      const repo = await api.addRepository($('#add-path').value);
      $('#add-path').value = '';
      upsert(repo);
      actions.selectRepo(repo.id);
    });
  });

  $('#repo-settings').addEventListener('submit', event => {
    event.preventDefault();
    submitBusy($('#repo-settings'), 'ui.apply', 'ui.applying', '#repo-error', async () => {
      const repo = await api.setBaseBranch(state.repoId, $('#base-branch').value.trim() || null);
      $('#base-branch').blur();
      upsert(repo);
      state.timelineRepo = null;
      render();
    });
  });

  $('#worktree-base').addEventListener('submit', event => {
    event.preventDefault();
    submitBusy($('#worktree-base'), 'ui.apply', 'ui.applying', '#worktree-base-error', async () => {
      const repo = await api.setWorktreeBase(state.worktreeId, $('#worktree-base-input').value.trim() || null);
      $('#worktree-base-input').blur();
      upsert(repo);
      state.diffKey = null;
      render();
    });
  });

  $('#remove-repo').addEventListener('click', () => {
    const repo = currentRepo();
    if (repo && confirm(t('ui.confirmRemove', { name: repo.name }))) {
      attempt('#repo-error', () => api.removeRepository(repo.id));
    }
  });

  for (const button of document.querySelectorAll('[data-tab]')) {
    button.addEventListener('click', () => {
      state.tab = button.dataset.tab;
      localStorage.setItem('gwm.tab', state.tab);
      render();
    });
  }

  const refilter = () => renderTimeline($('#timeline'), state, actions);
  $('#timeline-query').addEventListener('input', event => {
    state.timelineFilter.query = event.target.value;
    refilter();
  });
  $('#timeline-worktree').addEventListener('change', event => {
    state.timelineFilter.worktreeId = event.target.value;
    refilter();
  });
  $('#timeline-groups').addEventListener('change', event => {
    const { group } = event.target.dataset;
    if (!group) return;
    state.timelineFilter.groups[event.target.checked ? 'add' : 'delete'](group);
    localStorage.setItem('gwm.timelineGroups', JSON.stringify([...state.timelineFilter.groups]));
    refilter();
  });

  $('#mute-repo').addEventListener('change', event => {
    if (state.repoId) notify.setRepoMuted(state.repoId, event.target.checked);
  });

  $('#idle-minutes').addEventListener('change', event => saveSettings({ idleMinutes: Number(event.target.value) || 0 }));
  // An empty field means the built-in default
  $('#poll-seconds').addEventListener('change', event => saveSettings({ pollSeconds: numberOrNull(event.target.value) }));
  $('#active-minutes').addEventListener('change', event => saveSettings({ activeMinutes: numberOrNull(event.target.value) }));
  $('#ignored-dirs').addEventListener('change', event => saveSettings({ ignoredDirectories: event.target.value.split('\n') }));
  attempt('#settings-error', async () => {
    settings = await api.getSettings();
    showSettings();
  });

  attempt('#settings-error', async () => {
    $('#app-version').textContent = `v${(await api.getVersion()).version}`;
  });

  $('#about-open').addEventListener('click', () => {
    attempt('#about-error', async () => {
      const about = await api.getAbout();
      $('#about-version').textContent = `v${about.version}`;
      $('#about-author').textContent = about.author;
      $('#about-license').textContent = about.license;
      $('#about-copyright').textContent = about.copyright;
      $('#about-repo').textContent = $('#about-repo').href = about.repositoryUrl;
      $('#about-issues').href = `${about.repositoryUrl}/issues`;
      $('#about').showModal();
    });
  });
  $('#about').addEventListener('click', event => {
    if (event.target === event.currentTarget) event.currentTarget.close();
  });

  // The server checks GitHub in the background; ask again a little later in case it was not done yet
  const showUpdate = async () => {
    const update = await api.getUpdate();
    const link = $('#app-update');
    link.hidden = !update.available;
    if (update.available) {
      link.textContent = t('ui.updateAvailable', { version: update.latest });
      link.href = update.url;
    }
    return update.available;
  };
  attempt('#settings-error', async () => {
    if (!(await showUpdate())) {
      setTimeout(() => showUpdate().catch(() => {}), 8000);
    }
  });

  const prefs = notify.loadPrefs();
  for (const box of document.querySelectorAll('[data-pref]')) {
    box.checked = prefs[box.dataset.pref];
    box.addEventListener('change', () => {
      prefs[box.dataset.pref] = box.checked;
      notify.savePrefs(prefs);
    });
  }

  $('#enable-notifications').addEventListener('click', async () => {
    await notify.requestPermission();
    showPermission();
  });
  showPermission();

  for (const button of document.querySelectorAll('[data-lang]')) {
    button.addEventListener('click', () => switchLanguage(button.dataset.lang));
  }

  setUpSidebarToggle($('#sidebar-toggle'), $('.layout'));
  setUpTimelineToggle($('#timeline-toggle'), $('.layout'));
  setUpTimelineResizer($('#timeline-resizer'), $('.layout'));
  setUpFilesResizer($('#files-resizer'), $('.detail'));
}

translatePage();
setUpControls();
render();

api.connectEvents({
  connection(connected) {
    $('#disconnected').hidden = connected;
  },
  sync(event) {
    state.repos = event.repositories;
    // Entries may have been missed while reconnecting, so fetch the timeline again
    state.timelineRepo = null;
    render();
  },
  repository(event) {
    upsert(event.repository);
    render();
  },
  removed(event) {
    state.repos = state.repos.filter(r => r.id !== event.repositoryId);
    render();
  },
  activity(event) {
    if (event.entry.repositoryId !== state.timelineRepo) return;
    mergeTimeline([event.entry]);
    showTimelineTools();
    renderTimeline($('#timeline'), state, actions);
  },
  alert(event) {
    notify.handleAlert(event.alert, alert => {
      if (!state.repos.some(r => r.id === alert.repositoryId)) return;
      actions.selectRepo(alert.repositoryId);
      if (alert.worktreeId) actions.selectWorktree(alert.worktreeId);
    });
  },
});

setInterval(() => {
  for (const node of document.querySelectorAll('[data-time]')) node.textContent = relativeTime(node.dataset.time);
}, 1000);
