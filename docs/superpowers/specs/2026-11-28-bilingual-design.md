# 中英文双语支持：设计与实施计划

## Context（背景与意图）

现在网页和后端生成的文字全部写死中文。目标是支持中文和英文，页面上可即时切换。

## 目标 / 非目标

- 目标（你已确认）：页面切换按钮，默认跟随浏览器语言并记住选择；切换后界面、提醒、错误、时间线一起变。
- 非目标：第三种语言、`--lang` 启动参数、翻译 git 或操作系统自身的报错、翻译已存盘的旧时间线、引入 i18n 库或 npm。

## 方案

| 方案 | 取舍 |
|---|---|
| **后端发消息代码+参数，网页翻译（已选）** | 译文集中在一处，加语言容易；要改数据结构和测试 |
| 后端同时发 zh/en | 网页改动少；译文分散在 C# 和 JS，数据变大，加语言要改结构 |

## 设计

### 数据结构（Contracts）

新增 `UiText(string Code, IReadOnlyDictionary<string,string>? Args = null, IReadOnlyList<string>? Items = null, UiText? Cause = null)`：

- `Items`：需要按语言选分隔符的列表（示例文件、worktree 名）。
- `Cause`：嵌套原因，如“读取仓库失败：<git 超时>”。
- git stderr、`IOException.Message` 用 `raw` 代码原样透传。
- 所有代码定义为 `TextCodes` 常量。

改动点：

| 位置 | 改法 |
|---|---|
| `ActivityEntry` | 末尾加可选参数 `UiText? Text = null`。与语言无关的内容（`+3 −1`、提交标题、分支名）仍放 `Detail`；批量汇总、涉及游离 HEAD 的条目改发 `Text`。旧的 JSON Lines 缺该字段，照常读取并显示 `Detail` |
| `Alert` | `Title`/`Body` 换成 `RepositoryName` + `UiText Body`；标题由网页按 `Kind` 生成 |
| `RepositorySnapshot.Error`、`WorktreeSnapshot.Error` | `string?` → `UiText?` |
| `MonitorException`、`GitException` | 携带 `UiText`；`Exception.Message` 保留代码与参数，供日志和调试 |
| HTTP 错误响应 | `{ "error": UiText }` |

涉及：`Contracts/{Activity,Events,Models}.cs`，`Git/{GitRunner,RepositoryReader}.cs`，`Core/Monitoring/{SnapshotDiffer,AlertEngine,MonitorService,RepositoryMonitor}.cs`，`Server/Api/{Endpoints,EventStream}.cs`。

### 网页（`Server/wwwroot`）

- 新增 `i18n.js`：`zh`、`en` 两份词典；`t(key, params)`、`formatText(uiText)`、取/存语言（`localStorage` 键 `gwm.lang`，默认 `navigator.language` 以 `zh` 开头用中文，否则英文）。带数量的词条用函数处理英文单复数。
- `index.html` 静态文字用 `data-i18n` / `data-i18n-placeholder` 标记；侧栏标题旁加 `中文 | EN` 切换；同步 `<html lang>`。
- `app.js`、`views.js`、`topology.js`、`diff.js`、`dom.js`、`notify.js`、`api.js` 中的文字全部改走词典；日期时间用当前语言格式化。
- 切换时重绘全部内容：静态文字、各视图、时间线、diff（清空 `state.diffKey`/`diffTarget`）、通知权限说明、正在显示的表单错误（保存 `UiText`，不只存字符串）。
- 英文较长，按需微调 `styles.css`；文件状态单字（增改删…）英文用 `A M D R U C`。

### 我替你定的（可改）

- 启动时控制台输出跟随系统界面语言（中文系统显示中文，否则英文）；日志统一英文。
- 代码注释继续用英文。

### README（你已确认）

- `README.md` 改为英文（默认）。
- 其他语言单独建文件：现有中文内容移到 `README.zh-CN.md`。
- 两份顶部互相链接，补充语言切换的说明。

## 实施步骤

1. 把本设计保存到 `docs/superpowers/specs/2026-11-28-bilingual-design.md` 并提交，用 `superpowers:writing-plans` 细化任务。
2. 测试先行：改 `SnapshotDifferTests`、`AlertEngineTests`、`MonitorServiceTests`、`ApiTests` 断言代码和参数；`StorageTests` 加“旧格式时间线仍可读”和 `Text` 往返。
3. 后端：`UiText`/`TextCodes` 及上表改动。
4. 网页：`i18n.js`、替换文字、切换按钮。
5. 新增测试（Server.Tests）：读取嵌入的 `i18n.js`，确认每个 `TextCodes` 在两份词典里都有，且两份词典键一致。
6. 控制台输出、README、原设计文档里“界面语言为中文”一句。

## 验证

- `dotnet test` 全部通过。
- 搜索 `src` 中的中文字符，只剩 `i18n.js` 词典和控制台中文文案。
- 用临时 `--data-dir` 启动服务，对临时仓库制造改动、提交、重叠、游离 HEAD、超过 20 个文件的批量改动；在内置浏览器里分别用两种语言检查卡片、关系图、文件列表、diff、时间线、错误提示（添加不存在的目录、非法静默分钟数），切换即时生效且刷新后保持，窄窗口下英文不溢出。
- 放入旧格式时间线文件，确认仍能显示。
