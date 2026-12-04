import assert from 'node:assert/strict';
import { test } from 'node:test';
import { load } from './setup.mjs';

const { GROUPS, MAX, PAGE, dayKey, filterEntries, groupByDay, groupOf, nextLimit } = await load('timeline.js');

// Local times, because the timeline groups by the calendar day of the person looking at it
const at = (day, hour = 12, minute = 0) => new Date(2026, 11, day, hour, minute).toISOString();
const entry = (id, time, extra = {}) => ({
  id, time, worktreeId: 'a', worktreeName: 'wt-a', kind: 'fileChanged', path: 'src/a.cs', detail: '', ...extra,
});

test('groupOf_Kinds_AreSortedIntoThreeGroups', () => {
  assert.deepEqual(['fileChanged', 'fileModified', 'fileReverted'].map(groupOf), ['files', 'files', 'files']);
  assert.equal(groupOf('committed'), 'commits');
  assert.deepEqual(['headMoved', 'branchSwitched', 'worktreeAdded', 'worktreeRemoved'].map(groupOf), Array(4).fill('structure'));
});

test('groupOf_UnknownKind_IsShownWithTheFiles', () => {
  assert.equal(groupOf('somethingNew'), 'files');
});

test('filterEntries_NoFilter_KeepsEverything', () => {
  const entries = [entry('1', at(4)), entry('2', at(3), { kind: 'committed' })];

  assert.equal(filterEntries(entries).length, 2);
  assert.equal(filterEntries(entries, {}).length, 2);
});

test('filterEntries_Worktree_KeepsOnlyThatWorktree', () => {
  const entries = [entry('1', at(4)), entry('2', at(4), { worktreeId: 'b' })];

  assert.deepEqual(filterEntries(entries, { worktreeId: 'b' }).map(e => e.id), ['2']);
});

test('filterEntries_Groups_HidesTheSwitchedOffOnes', () => {
  const entries = [
    entry('1', at(4)),
    entry('2', at(4), { kind: 'committed' }),
    entry('3', at(4), { kind: 'branchSwitched' }),
  ];

  assert.deepEqual(filterEntries(entries, { groups: new Set(['commits']) }).map(e => e.id), ['2']);
  assert.deepEqual(filterEntries(entries, { groups: new Set(['files', 'structure']) }).map(e => e.id), ['1', '3']);
  assert.deepEqual(filterEntries(entries, { groups: new Set() }), []);
});

test('filterEntries_Query_MatchesPathWorktreeAndDetailIgnoringCase', () => {
  const entries = [
    entry('1', at(4), { path: 'src/Program.cs' }),
    entry('2', at(4), { path: null, worktreeName: 'Feature-X' }),
    entry('3', at(4), { path: null, kind: 'committed', detail: 'Fix the parser' }),
  ];

  assert.deepEqual(filterEntries(entries, { query: 'PROGRAM' }).map(e => e.id), ['1']);
  assert.deepEqual(filterEntries(entries, { query: 'feature' }).map(e => e.id), ['2']);
  assert.deepEqual(filterEntries(entries, { query: ' parser ' }).map(e => e.id), ['3']);
  assert.deepEqual(filterEntries(entries, { query: 'nothing like it' }), []);
});

test('filterEntries_AllFilters_MustAllHold', () => {
  const entries = [
    entry('1', at(4), { path: 'a.cs' }),
    entry('2', at(4), { path: 'a.cs', worktreeId: 'b' }),
    entry('3', at(4), { path: 'b.cs' }),
  ];

  assert.deepEqual(filterEntries(entries, { worktreeId: 'a', query: 'a.cs', groups: new Set(GROUPS) }).map(e => e.id), ['1']);
});

test('groupByDay_Entries_AreSplitAtMidnightKeepingTheOrder', () => {
  const now = new Date(2026, 11, 4, 15, 0);
  const entries = [
    entry('1', at(4, 14)),
    entry('2', at(4, 9)),
    entry('3', at(3, 23, 30)),
    entry('4', at(1, 10)),
  ];

  const groups = groupByDay(entries, now);

  assert.deepEqual(groups.map(g => g.when), ['today', 'yesterday', 'date']);
  assert.deepEqual(groups.map(g => g.entries.map(e => e.id)), [['1', '2'], ['3'], ['4']]);
  assert.equal(groups[2].key, dayKey(at(1)));
});

test('groupByDay_YesterdayAcrossAMonthEnd_IsStillYesterday', () => {
  const now = new Date(2026, 11, 1, 8, 0);

  const [group] = groupByDay([entry('1', new Date(2026, 10, 30, 20, 0).toISOString())], now);

  assert.equal(group.when, 'yesterday');
});

test('groupByDay_NoEntries_ReturnsNoGroups', () => {
  assert.deepEqual(groupByDay([]), []);
});

test('nextLimit_Steps_StopAtTheMostTheServerKeeps', () => {
  assert.equal(nextLimit(PAGE), PAGE * 2);
  assert.equal(nextLimit(MAX - 100), MAX);
  assert.equal(nextLimit(MAX), null);
});
