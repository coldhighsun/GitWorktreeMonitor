# Bilingual (Chinese / English) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The dashboard works in Chinese and English, switchable on the page without reload.

**Architecture:** The backend stops sending finished sentences and sends `UiText` (a message code plus arguments). The web page owns both dictionaries in `i18n.js` and formats every text at render time.

**Tech Stack:** .NET 11, xUnit, build-free vanilla ES modules.

**Spec:** `docs/superpowers/specs/2026-11-28-bilingual-design.md`

## Global Constraints

- No i18n library, no npm, no new NuGet package.
- `Contracts` references nothing; dependency direction stays `Server → Core → Git → Contracts`.
- Languages: `zh`, `en`. `localStorage` key `gwm.lang`; default is `zh` when `navigator.language` starts with `zh`, otherwise `en`.
- No `--lang` option. git stderr and OS exception messages pass through untranslated (`raw`).
- Old timeline lines (no `text` field) must still load and show `detail`.
- Code comments and logs in English. Existing Chinese UI copy is kept verbatim in the `zh` dictionary.
- Commit messages carry no AI attribution.

## Review Focus

1. An old timeline file on disk: entries show their stored `detail` (test in Task 2).
2. A stored `gwm.lang` that is neither `zh` nor `en`: fall back to the browser language (check in Task 3).
3. A code missing from the dictionary: show the code, never blank or throw (check in Task 3).
4. Switching while a form error, diff message or notification status is visible: it changes language too (browser check in Task 5).
5. English counts of 1: "1 file", not "1 files" (check in Task 3).

---

### Task 1: `UiText` and translatable errors

**Files:**
- Create: `src/GitWorktreeMonitor.Contracts/UiText.cs`
- Modify: `Contracts/{Events,Models}.cs`, `Git/{GitRunner,RepositoryReader}.cs`, `Core/Monitoring/{MonitorService,RepositoryMonitor}.cs`, `Server/Api/{Endpoints,EventStream}.cs` (all under `src/GitWorktreeMonitor.*`)
- Test: `tests/GitWorktreeMonitor.Core.Tests/MonitorServiceTests.cs`, `tests/GitWorktreeMonitor.Server.Tests/ApiTests.cs`, `tests/GitWorktreeMonitor.Core.Tests/Snapshots.cs`

**Interfaces — Produces:**
- `record UiText(string Code, IReadOnlyDictionary<string,string>? Args = null, IReadOnlyList<string>? Items = null, UiText? Cause = null)`
  - `static UiText Raw(string text)` → code `raw`, arg `text`
  - `static UiText Of(string code, params (string Name, object Value)[] args)`, values formatted with the invariant culture
  - `override string ToString()` containing code, args, items and cause
- `static class TextCodes` of `const string` (name → value (args)):

| Constant | Value | Args / Items / Cause |
|---|---|---|
| `Raw` | `raw` | text |
| `GitTimeout` | `git.timeout` | command |
| `GitExit` | `git.exit` | code |
| `GitStartFailed` | `git.startFailed` | Cause when there is one |
| `RepoUnavailable` | `repo.unavailable` | path |
| `RepoDirectoryMissing` | `repo.directoryMissing` | path |
| `RepoReadFailed` | `repo.readFailed` | Cause |
| `RepoNotMonitorable` | `repo.notMonitorable` | path |
| `RepoBranchNotFound` | `repo.branchNotFound` | name |
| `RepoPathRequired` | `repo.pathRequired` | |
| `SettingsIdleRange` | `settings.idleRange` | min, max |
| `DiffReadFailed` | `diff.readFailed` | Cause |
| `DiffInvalidScope` | `diff.invalidScope` | |

- `MonitorException(UiText text) : Exception(text.ToString())`, property `Text`
- `GitException(UiText text) : Exception(text.ToString())`, property `Text`, `static UiText TextOf(Exception e)` (`Text` for a `GitException`, else `Raw(e.Message)`)
- `RepositorySnapshot.Error`, `WorktreeSnapshot.Error`: `UiText?`
- HTTP errors: `{ "error": UiText }`

- [ ] **Step 1: Write the failing tests**

`MonitorServiceTests.Add_InvalidPath_Throws`: expect codes, in the existing path order:
```csharp
Assert.Equal(expectedCode, error.Text.Code);
// nope → repo.directoryMissing, plain → repo.notMonitorable, bare → repo.notMonitorable, "  " → repo.directoryMissing
```
`ApiTests.Add_Invalid_Returns400WithError`: add the expected code as inline data (`repo.directoryMissing`, `repo.pathRequired`, `repo.pathRequired`):
```csharp
Assert.Equal(code, (await JsonAsync(response)).GetProperty("error").GetProperty("code").GetString());
```
`Snapshots.Worktree`: keep `string? error`, map it with `error is null ? null : UiText.Raw(error)`.

- [ ] **Step 2:** Run `dotnet test`. Expected: build fails (`Text`, `UiText` undefined).
- [ ] **Step 3: Implement** the interfaces above and replace every Chinese error string in the listed files with the matching code. The `UnknownEvent` exception text in `EventStream.cs` becomes plain English. Raw git stderr becomes `UiText.Raw`.
- [ ] **Step 4:** Run `dotnet test`. Expected: all pass.
- [ ] **Step 5:** Commit `feat: send errors as translatable message codes`.

### Task 2: Translatable timeline entries and alerts

**Files:**
- Modify: `Contracts/{Activity,UiText}.cs`, `Core/Monitoring/{SnapshotDiffer,AlertEngine}.cs`
- Test: `tests/GitWorktreeMonitor.Core.Tests/{SnapshotDiffer,AlertEngine,Storage,MonitorService}Tests.cs`

**Interfaces — Consumes:** `UiText`, `TextCodes`. **Produces:**
- `ActivityEntry(..., string Detail, UiText? Text = null)`; when `Text` is set, `Detail` is `""`
- `Alert(string Key, AlertKind Kind, string RepositoryId, string? WorktreeId, string RepositoryName, UiText Body, DateTimeOffset Time)`

| Constant | Value | Args / Items |
|---|---|---|
| `ActivityBulk` | `activity.bulk` | count; Items = first 3 paths, ordinal order |
| `ActivityBranchSwitched` | `activity.branchSwitched` | from, to; the arg is omitted for a detached HEAD |
| `ActivityDetached` | `activity.detached` | |
| `AlertCommit` | `alert.commit` | worktree, commit (`sha7 subject`) |
| `AlertOverlap` | `alert.overlap` | path; Items = worktree labels |
| `AlertOverlaps` | `alert.overlaps` | count, path |
| `AlertIdle` | `alert.idle` | worktree, minutes |

A branch switch between two named branches stays plain `Detail` (`a → b`); added/removed worktrees use `Detail` = branch, or `ActivityDetached` when detached.

- [ ] **Step 1: Write the failing tests**

```csharp
// SnapshotDifferTests.BranchSwitch
Assert.Equal("activity.branchSwitched", entry.Text!.Code);
Assert.Equal("main", entry.Text.Args!["from"]);
Assert.False(entry.Text.Args.ContainsKey("to"));
// SnapshotDifferTests.BulkChanges_CollapseIntoOneEntryPerKind
Assert.Equal("activity.bulk", summary.Text!.Code);
Assert.Equal("25", summary.Text.Args!["count"]);
Assert.Equal(["deps/00.js", "deps/01.js", "deps/02.js"], summary.Text.Items);
// AlertEngineTests.Alert_NewCommit
Assert.Equal("repo", alert.RepositoryName);
Assert.Equal("alert.commit", alert.Body.Code);
Assert.StartsWith("bbbbbbb", alert.Body.Args!["commit"]);
// Alert_NewOverlapOnlyOnce
Assert.Equal("alert.overlap", overlap.Body.Code);
Assert.Equal("x", overlap.Body.Args!["path"]);
Assert.Equal(2, overlap.Body.Items!.Count);
// Alert_ManyNewOverlapsBecomeOne
Assert.Equal("alert.overlaps", alert.Body.Code);
Assert.Equal("6", alert.Body.Args!["count"]);
Assert.Equal("f0", alert.Body.Args["path"]);
// Alert_IdleOncePerBurst
Assert.Equal("5", idle.Body.Args!["minutes"]);
// MonitorServiceTests.Commit_PublishesAlert
Assert.Contains("second", alert.Alert.Body.Args!["commit"]);
```
New in `StorageTests`:
```csharp
[Fact]
public void Timeline_ReadsLinesWithoutText()
{
    Directory.CreateDirectory(Path.Combine(_dir, "timeline"));
    File.WriteAllText(Path.Combine(_dir, "timeline", "repo.jsonl"),
        """{"id":"old","time":"2026-01-01T12:00:00+00:00","repositoryId":"repo","worktreeId":"wt","worktreeName":"wt","kind":"FileChanged","path":null,"detail":"25 个文件"}""" + "\n");

    var entry = Assert.Single(new TimelineStore(_dir).Read("repo", 10));

    Assert.Equal("25 个文件", entry.Detail);
    Assert.Null(entry.Text);
}

[Fact]
public void Timeline_RoundTripsText()
{
    var text = new UiText(TextCodes.ActivityBulk, new Dictionary<string, string> { ["count"] = "25" }, ["a", "b"]);
    new TimelineStore(_dir).Append("repo", [Entry("1", 0) with { Path = null, Text = text }]);

    var loaded = Assert.Single(new TimelineStore(_dir).Read("repo", 10)).Text!;

    Assert.Equal(TextCodes.ActivityBulk, loaded.Code);
    Assert.Equal("25", loaded.Args!["count"]);
    Assert.Equal(["a", "b"], loaded.Items);
}
```

- [ ] **Step 2:** Run `dotnet test`. Expected: build fails.
- [ ] **Step 3: Implement** per the interfaces and table.
- [ ] **Step 4:** Run `dotnet test`. Expected: all pass.
- [ ] **Step 5:** Commit `feat: send timeline and alert text as message codes`.

### Task 3: Dictionaries and language switch in the web page

**Files:**
- Create: `src/GitWorktreeMonitor.Server/wwwroot/i18n.js`, `tests/GitWorktreeMonitor.Server.Tests/DictionaryTests.cs`
- Modify: `wwwroot/{index.html,app.js,views.js,topology.js,diff.js,dom.js,notify.js,api.js,styles.css}`

**Interfaces — Produces (`i18n.js`):**
- `language()`, `setLanguage(lang)` (stores it, updates `<html lang>`, re-translates static elements)
- `locale()` → `zh-CN` | `en-US`
- `t(key, params = {})`; unknown key returns the key
- `formatText(uiText)`: `raw` → `args.text`; params = args plus `items` (joined with `list.separator`: `、` / `, `) and formatted `cause`; empty string for null
- `translatePage()` for `data-i18n` and `data-i18n-placeholder`
- Dictionaries are flat `'key': value` entries (string, or function of params), one per line, between the comment markers `// <zh>` … `// </zh>` and `// <en>` … `// </en>`
- `api.js` errors carry `error.text` (a `UiText`; `{ code: 'ui.requestFailed', args: { status } }` when the response has none)
- UI keys: `ui.*`, `alert.title.<kind>`, `activity.kind.<kind>`, `file.kind.<kind>`, `list.separator`

- [ ] **Step 1: Write the failing test** `DictionaryTests`: read the embedded `wwwroot/i18n.js` through `ManifestEmbeddedFileProvider(typeof(Program).Assembly, "wwwroot")`, extract the keys of each marked block with `^\s*'([^']+)':` (multiline).
  - `BothLanguagesHaveTheSameKeys`: sorted key lists are equal, non-empty, without duplicates.
  - `EveryTextCodeIsTranslated`: every `const` field of `TextCodes` (reflection) except `Raw` is in both.
- [ ] **Step 2:** Run `dotnet test tests/GitWorktreeMonitor.Server.Tests`. Expected: FAIL, `i18n.js` not found.
- [ ] **Step 3: Implement** `i18n.js`. English file-kind letters: `A M D R U C`; Chinese keeps `增 改 删 移 新 冲`. English entries with counts handle the singular.
- [ ] **Step 4: Move all page text into the dictionaries.** Mark static elements in `index.html`; add a `中文 | EN` segmented control beside the `<h1>` (`data-lang` buttons, current one `.selected`). Dates use `locale()`. Timeline shows `entry.text ? formatText(entry.text) : entry.detail`; notifications use `t('alert.title.' + kind, { repo: repositoryName })` and `formatText(body)`; repository and worktree errors go through `formatText`.
- [ ] **Step 5: Redraw on switch** in `app.js`: `setLanguage`, `render()`, notification status, form errors (keep the error object per selector and format it when shown), and clear `state.diffKey` / `state.diffTarget`.
- [ ] **Step 6:** Run `dotnet test`. Expected: all pass.
- [ ] **Step 7:** Run in the scratchpad a Node script that stubs `localStorage`, `navigator` and `document`, imports `i18n.js` and asserts: stored `fr` with `navigator.language = 'zh-TW'` gives `zh`; `t('no.such.key') === 'no.such.key'`; an English one-file overlap count reads `1 file`. Expected: no assertion error.
- [ ] **Step 8:** Commit `feat: add Chinese and English dashboard with language switch`.

### Task 4: Console text, logs and documentation

**Files:**
- Create: `src/GitWorktreeMonitor.Server/ConsoleText.cs`, `README.zh-CN.md`, `tests/GitWorktreeMonitor.Server.Tests/ConsoleTextTests.cs`
- Modify: `Server/Program.cs`, `Core/Monitoring/{MonitorService,RepositoryMonitor}.cs`, `README.md`, `docs/superpowers/specs/2026-11-28-worktree-monitor-design.md`

**Interfaces — Produces:** `public sealed class ConsoleText(CultureInfo culture)` with `InvalidPort(string)`, `ListenFailed(int port, string detail)`, `PortInUseHint`, `Started(string url)`, `BrowserFailed`; Chinese when `culture.TwoLetterISOLanguageName == "zh"`, else English.

- [ ] **Step 1: Write the failing test:** theory over `zh-CN`, `zh-TW` (output contains `已启动`) and `en-US`, `de-DE` (contains `started`) for `Started("http://x")`; both contain the URL.
- [ ] **Step 2:** Run the Server tests. Expected: build fails.
- [ ] **Step 3: Implement** `ConsoleText`, use it in `Program.cs` with `CultureInfo.CurrentUICulture`, and rewrite the log messages in English.
- [ ] **Step 4:** Move the current Chinese `README.md` to `README.zh-CN.md`; write `README.md` as its English translation. Both start with a link to the other and mention the in-page language switch. Replace "界面语言为中文" in the old spec with "界面支持中英文".
- [ ] **Step 5:** Run `dotnet test`. Expected: all pass.
- [ ] **Step 6:** Commit `feat: localize console output and add English README`.

### Task 5: End-to-end verification

- [ ] **Step 1:** Search `src` for `[\x{4e00}-\x{9fff}]`. Expected hits: `i18n.js`, `ConsoleText.cs`, the `中文` switch label in `index.html`.
- [ ] **Step 2:** Start the server with a scratchpad `--data-dir` (with a pre-seeded old-format timeline line) and a scratch repository; produce edits, a commit, an overlap, a detached HEAD and more than 20 changed files.
- [ ] **Step 3:** In the built-in browser check both languages: cards, topology, file list, diff, timeline, errors (missing directory, idle minutes 0), switching with an error visible, persistence after reload, narrow-window layout, no console errors.
- [ ] **Step 4:** Fix anything found, rerun `dotnet test`, commit.
