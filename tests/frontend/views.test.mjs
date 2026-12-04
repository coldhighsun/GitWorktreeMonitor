import assert from 'node:assert/strict';
import { test } from 'node:test';
import { load } from './setup.mjs';

const { buildTree, cleanupCommands, isContentUnchanged, levelFor, othersIn, regionOverlaps } = await load('views.js');

const file = (path, extra = {}) => ({ path, kind: 'modified', isBinary: false, added: 1, removed: 0, ...extra });
const names = map => [...map.values()].map(node => node.name);

test('isContentUnchanged_ModeOnlyChange_ReturnsTrue', () => {
  assert.equal(isContentUnchanged(file('a.sh', { added: 0, removed: 0 })), true);
});

test('isContentUnchanged_OtherChanges_ReturnsFalse', () => {
  assert.equal(isContentUnchanged(file('a.txt')), false);
  assert.equal(isContentUnchanged(file('a.txt', { added: 0, removed: 2 })), false);
  assert.equal(isContentUnchanged(file('a.bin', { added: 0, removed: 0, isBinary: true })), false);
  assert.equal(isContentUnchanged(file('a.txt', { kind: 'added', added: 0, removed: 0 })), false);
});

test('regionOverlaps_MixedLevels_CountsOnlySameRegion', () => {
  const overlaps = [{ level: 'sameRegion' }, { level: 'sameFile' }, { level: 'unknown' }, { level: 'sameRegion' }];

  assert.equal(regionOverlaps(overlaps), 2);
  assert.equal(regionOverlaps([]), 0);
});

test('levelFor_PerWorktreeLevels_PrefersTheOwnLevel', () => {
  const overlap = { level: 'sameRegion', levels: { a: 'sameRegion', c: 'sameFile' } };

  assert.equal(levelFor(overlap, 'a'), 'sameRegion');
  assert.equal(levelFor(overlap, 'c'), 'sameFile');
});

test('levelFor_NoPerWorktreeLevels_FallsBackToTheGroupLevel', () => {
  assert.equal(levelFor({ level: 'sameRegion' }, 'a'), 'sameRegion');
  assert.equal(levelFor({ level: 'sameRegion', levels: { a: 'sameRegion' } }, 'unlisted'), 'sameRegion');
});

test('othersIn_WorktreeThatTouchesSome_ListsOnlyThose', () => {
  const overlap = { worktreeIds: ['a', 'b', 'c', 'd'], touching: { a: ['b'], b: ['a'] } };

  assert.deepEqual(othersIn(overlap, 'a'), ['b']);
  assert.deepEqual(othersIn(overlap, 'b'), ['a']);
});

test('othersIn_WorktreeThatTouchesNone_ListsEveryoneElse', () => {
  const overlap = { worktreeIds: ['a', 'b', 'c', 'd'], touching: { a: ['b'], b: ['a'] } };

  assert.deepEqual(othersIn(overlap, 'c'), ['a', 'b', 'd']);
});

test('othersIn_NoPairInformation_ListsEveryoneElse', () => {
  assert.deepEqual(othersIn({ worktreeIds: ['a', 'b', 'c'] }, 'b'), ['a', 'c']);
  assert.deepEqual(othersIn({ worktreeIds: ['a', 'b'], touching: { a: [] } }, 'a'), ['b']);
});

test('regionOverlaps_ForOneWorktree_CountsOnlyItsOwnCollisions', () => {
  const overlaps = [
    { level: 'sameRegion', levels: { a: 'sameRegion', c: 'sameFile' } },
    { level: 'sameRegion', levels: { a: 'sameFile', c: 'sameRegion' } },
  ];

  assert.equal(regionOverlaps(overlaps), 2);
  assert.equal(regionOverlaps(overlaps, 'a'), 1);
  assert.equal(regionOverlaps(overlaps, 'unlisted'), 2);
});

test('regionOverlaps_LevelMissing_IsNotCounted', () => {
  assert.equal(regionOverlaps([{ path: 'a.cs' }]), 0);
});

test('cleanupCommands_Merged_RemovesWorktreeThenBranch', () => {
  const commands = cleanupCommands({ path: 'C:/repo' }, { cleanup: 'merged', path: 'C:/repo-wt', branch: 'feat/x' });

  assert.deepEqual(commands, [
    'git -C "C:/repo" worktree remove "C:/repo-wt"',
    'git -C "C:/repo" branch -d "feat/x"',
  ]);
});

test('cleanupCommands_Missing_PrunesOnly', () => {
  const commands = cleanupCommands({ path: 'C:/repo' }, { cleanup: 'missing', path: 'C:/gone', branch: 'feat/gone' });

  assert.deepEqual(commands, ['git -C "C:/repo" worktree prune']);
});

test('buildTree_FilesInFolders_GroupsByFolder', () => {
  const root = buildTree([file('README.md'), file('src/a.cs'), file('src/b.cs'), file('docs/x.md')]);

  assert.deepEqual(root.files.map(f => f.path), ['README.md']);
  assert.deepEqual(names(root.dirs).sort(), ['docs', 'src']);
  assert.equal(root.dirs.get('src').files.length, 2);
});

test('buildTree_ChainOfSingleFolders_IsMergedIntoOneRow', () => {
  const root = buildTree([file('a/b/c/x.cs')]);

  assert.deepEqual(names(root.dirs), ['a/b/c']);
  const merged = root.dirs.get('a/b/c');
  assert.equal(merged.path, 'a/b/c');
  assert.equal(merged.key, 'a');
  assert.deepEqual(merged.files.map(f => f.path), ['a/b/c/x.cs']);
});

test('buildTree_FolderWithFilesAndChild_IsNotMerged', () => {
  const root = buildTree([file('a/top.cs'), file('a/b/x.cs')]);

  assert.deepEqual(names(root.dirs), ['a']);
  assert.deepEqual(names(root.dirs.get('a').dirs), ['b']);
});

test('buildTree_NoFiles_ReturnsEmptyRoot', () => {
  const root = buildTree([]);

  assert.equal(root.files.length, 0);
  assert.equal(root.dirs.size, 0);
});
