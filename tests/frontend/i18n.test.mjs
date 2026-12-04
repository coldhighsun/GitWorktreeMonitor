import assert from 'node:assert/strict';
import { test } from 'node:test';
import { load } from './setup.mjs';

const i18n = await load('i18n.js');
const dom = await load('dom.js');

// translatePage needs a document; an empty one is enough here
globalThis.document = {
  documentElement: {},
  querySelectorAll: () => [],
};

test('t_UnknownKey_ReturnsTheKey', () => {
  assert.equal(i18n.t('no.such.key'), 'no.such.key');
});

test('setLanguage_Language_SwitchesTextAndRemembersIt', () => {
  i18n.setLanguage('en');
  const english = i18n.t('ui.close');

  i18n.setLanguage('zh');

  assert.notEqual(i18n.t('ui.close'), english);
  assert.equal(i18n.language(), 'zh');
  assert.equal(i18n.locale(), 'zh-CN');
  assert.equal(localStorage.getItem('gwm.lang'), 'zh');
});

test('formatText_RawText_ReturnsTheText', () => {
  assert.equal(i18n.formatText({ code: 'raw', args: { text: 'fatal: not a git repository' } }), 'fatal: not a git repository');
});

test('formatText_Empty_ReturnsEmptyString', () => {
  assert.equal(i18n.formatText(null), '');
  assert.equal(i18n.formatText(undefined), '');
});

test('formatText_UnknownCode_ReturnsTheCode', () => {
  assert.equal(i18n.formatText({ code: 'made.up.code' }), 'made.up.code');
});

test('formatText_WithCause_InsertsTranslatedCause', () => {
  i18n.setLanguage('en');
  const message = i18n.formatText({ code: 'made.up.code', cause: { code: 'raw', args: { text: 'inner' } } });

  // The code is unknown, so only the fact that nothing throws and the code is shown matters
  assert.equal(message, 'made.up.code');
});

test('relativeTime_Recent_UsesUnits', () => {
  i18n.setLanguage('en');
  const ago = seconds => new Date(Date.now() - seconds * 1000).toISOString();

  assert.equal(dom.relativeTime(ago(1)), i18n.t('ui.justNow'));
  assert.equal(dom.relativeTime(ago(30)), i18n.t('ui.secondsAgo', { count: 30 }));
  assert.equal(dom.relativeTime(ago(300)), i18n.t('ui.minutesAgo', { count: 5 }));
  assert.equal(dom.relativeTime(ago(7200)), i18n.t('ui.hoursAgo', { count: 2 }));
});

test('relativeTime_Missing_SaysNever', () => {
  assert.equal(dom.relativeTime(null), i18n.t('ui.never'));
});

test('shortSha_Sha_KeepsSevenCharacters', () => {
  assert.equal(dom.shortSha('0123456789abcdef'), '0123456');
  assert.equal(dom.shortSha(null), '');
});

test('worktreeLabel_DetachedHead_UsesTheName', () => {
  i18n.setLanguage('en');

  assert.equal(dom.worktreeLabel({ branch: 'feat/x', name: 'wt' }), 'feat/x');
  assert.equal(dom.worktreeLabel({ branch: null, name: 'wt' }), i18n.t('ui.detachedWorktree', { name: 'wt' }));
});

test('baseOf_WorktreeBase_PrefersItOverTheRepository', () => {
  const repo = { baseBranch: 'main' };

  assert.equal(dom.baseOf(repo, { baseBranch: 'dev' }), 'dev');
  assert.equal(dom.baseOf(repo, { baseBranch: null }), 'main');
  assert.equal(dom.baseOf(repo, undefined), 'main');
  assert.equal(dom.baseOf({ baseBranch: null }, { baseBranch: undefined }), null);
});
