// Every text of the page, in all languages. The server sends message codes ({ code, args, items, cause })
// and the dictionaries below turn them into sentences.
const KEY = 'gwm.lang';
const LOCALES = { zh: 'zh-CN', zhHant: 'zh-TW', en: 'en-US' };

const plural = (count, word) => `${count} ${Number(count) === 1 ? word : `${word}s`}`;

// One entry per line between the <language> markers; a server test compares the key sets
const MESSAGES = {
  zh: {
    // <zh>
    'list.separator': '、',

    'ui.disconnected': '连接已断开，正在重连…',
    'ui.updateAvailable': p => `发现新版本 v${p.version}（查看）`,
    'ui.addRepository': '添加仓库',
    'ui.addPlaceholder': '仓库或任一 worktree 的路径',
    'ui.add': '添加',
    'ui.adding': '添加中…',
    'ui.baseBranch': '当前仓库的基准分支',
    'ui.basePlaceholder': '留空自动探测',
    'ui.apply': '应用',
    'ui.applying': '应用中…',
    'ui.removeRepository': '移除此仓库',
    'ui.confirmRemove': p => `停止监控“${p.name}”并删除它的时间线？仓库文件不受影响。`,
    'ui.idleMinutes': '静默多少分钟后提醒',
    'ui.notifications': '浏览器通知',
    'ui.pref.newCommit': '新提交',
    'ui.pref.newOverlap': '新的重叠文件',
    'ui.pref.idle': '活跃后静默',
    'ui.enableNotifications': '开启通知权限',
    'ui.notify.unsupported': '当前浏览器不支持通知。',
    'ui.notify.granted': '通知已开启，页面保持打开时生效。',
    'ui.notify.denied': '通知权限被拒绝，请在浏览器的网站设置中允许后刷新页面。',
    'ui.notify.default': '尚未授予通知权限。',
    'ui.empty': '还没有监控任何仓库。请在左侧输入路径添加。',
    'ui.tab.cards': '卡片',
    'ui.tab.topology': '关系图',
    'ui.timeline': '时间线',
    'ui.resizeTimeline': '拖动调整时间线宽度，双击恢复默认',
    'ui.resizeFiles': '拖动调整文件列表宽度，双击恢复默认',
    'ui.hideSidebar': '收起侧栏',
    'ui.showSidebar': '展开侧栏',
    'ui.hideTimeline': '收起时间线',
    'ui.showTimeline': '展开时间线',
    'ui.noTimeline': '暂无记录。工具运行期间的变化会显示在这里。',
    'ui.requestFailed': p => `请求失败（${p.status}）`,

    'ui.never': '无记录',
    'ui.justNow': '刚刚',
    'ui.secondsAgo': p => `${p.count} 秒前`,
    'ui.minutesAgo': p => `${p.count} 分钟前`,
    'ui.hoursAgo': p => `${p.count} 小时前`,

    'ui.detached': '游离 HEAD',
    'ui.detachedWorktree': p => `${p.name}（游离 HEAD）`,
    'ui.activeRepository': '有活跃的 worktree',
    'ui.overlapCount': '重叠改动的文件数',
    'ui.error': '错误',
    'ui.active': '活跃',
    'ui.mainWorktree': '主目录',
    'ui.noCommitYet': '尚无提交',
    'ui.missing': '目录缺失',
    'ui.uncommittedFiles': p => `未提交 ${p.count} 个文件`,
    'ui.sinceBase': p => `相对 ${p.base}：↑${p.ahead} ↓${p.behind} · ${p.count} 个文件`,
    'ui.remoteSync': p => `远端 ${p.upstream}：↑${p.ahead} ↓${p.behind}`,
    'ui.remoteHint': '以最近一次 fetch 的结果为准，本工具不会执行 fetch',
    'ui.baseRemote': p => `${p.base} 相对 ${p.upstream}：↑${p.ahead} ↓${p.behind}`,
    'ui.baseRemoteStale': p => `本地 ${p.base} 落后远端 ${p.behind} 个提交，各 worktree 的“落后”和“需变基”可能偏旧`,
    'ui.omittedFiles': p => `另有 ${p.count} 个文件未列出`,
    'ui.overlappingFiles': p => `⚠ ${p.count} 个文件与其他 worktree 重叠`,
    'ui.lastActivity': '最后活动：',
    'ui.selectWorktree': '请选择一个 worktree。',
    'ui.uncommitted': '未提交',
    'ui.relativeToBase': p => `相对 ${p.base}`,
    'ui.noChanges': '没有改动。',
    'ui.hideUnchanged': '隐藏无内容变化的文件',
    'ui.treeView': '按文件夹层级显示',
    'ui.hiddenCount': p => `已隐藏 ${p.count} 个`,
    'ui.binary': '二进制',
    'ui.alsoModifiedBy': p => `⚠ 也被 ${p.names} 修改`,
    'ui.tooManyFiles': p => `文件过多，另有 ${p.count} 个未列出。`,

    'ui.selectFile': '选择一个文件查看改动。',
    'ui.fileGone': '该文件已不在当前改动列表中。',
    'ui.loading': '正在读取…',
    'ui.binaryDiff': '二进制文件，不显示内容。',
    'ui.emptyDiff': '没有可显示的内容（空文件，或仅重命名、权限变化）。',
    'ui.truncatedDiff': '内容过大，仅显示开头部分。',

    'ui.uncommittedBadge': p => `${p.count} 未提交`,
    'ui.mergedFrom': p => `合并自 ${p.name}`,
    'ui.stackedOn': p => `基于 ${p.name}`,
    'ui.toggleCommits': '展开或收起提交',
    'ui.commitGap': p => `相隔 ${p.count} 个提交`,
    'ui.relation.synced': '已同步',
    'ui.relation.fastForward': '可快进',
    'ui.relation.diverged': '需变基',
    'ui.relation.behind': p => `落后（已含于 ${p.base}）`,
    'ui.moreCommits': p => `显示更早的 ${p.count} 个提交`,
    'ui.noCommits': '还没有可显示的提交。',
    'ui.noBaseBranch': '没有找到基准分支，请在左侧设置。',
    'ui.unrelated': '无法定位（还没有提交、与基准分支没有共同历史，或分叉点早于最近 2000 个提交）：',

    'file.kind.added': '增',
    'file.kind.modified': '改',
    'file.kind.deleted': '删',
    'file.kind.renamed': '移',
    'file.kind.untracked': '新',
    'file.kind.conflicted': '冲',

    'activity.kind.fileChanged': '改动',
    'activity.kind.fileModified': '再次修改',
    'activity.kind.fileReverted': '撤销改动',
    'activity.kind.committed': '新提交',
    'activity.kind.headMoved': 'HEAD 移动',
    'activity.kind.branchSwitched': '切换分支',
    'activity.kind.worktreeAdded': '新增 worktree',
    'activity.kind.worktreeRemoved': '移除 worktree',

    'activity.bulk': p => `${p.count} 个文件，例如 ${p.items}`,
    'activity.branchSwitched': p => `${p.from ?? '游离 HEAD'} → ${p.to ?? '游离 HEAD'}`,
    'activity.detached': '游离 HEAD',

    'alert.title.newCommit': p => `新提交 · ${p.repo}`,
    'alert.title.newOverlap': p => `重叠改动 · ${p.repo}`,
    'alert.title.idle': p => `已静默 · ${p.repo}`,
    'alert.commit': p => `${p.worktree}：${p.commit}`,
    'alert.overlap': p => `${p.path} 同时被 ${p.items} 修改`,
    'alert.overlaps': p => `${p.count} 个文件出现重叠改动，例如 ${p.path}`,
    'alert.idle': p => `${p.worktree} 已 ${p.minutes} 分钟没有变化`,

    'git.timeout': p => `git 执行超时：${p.command}`,
    'git.exit': p => `git 退出码 ${p.code}`,
    'git.startFailed': p => p.cause ? `无法启动 git：${p.cause}` : '无法启动 git。',
    'repo.unavailable': p => `仓库不可用：${p.path}`,
    'repo.directoryMissing': p => `目录不存在：${p.path}`,
    'repo.readFailed': p => `读取仓库失败：${p.cause}`,
    'repo.notMonitorable': p => `不是可监控的 git 仓库（裸仓库需至少有一个 worktree）：${p.path}`,
    'repo.branchNotFound': p => `找不到分支：${p.name}`,
    'repo.pathRequired': '请输入仓库路径。',
    'settings.idleRange': p => `静默提醒时间需在 ${p.min} 到 ${p.max} 分钟之间。`,
    'diff.readFailed': p => `读取 diff 失败：${p.cause}`,
    'diff.invalidScope': '无效的 diff 范围。',
    'ui.about': '关于',
    'ui.about.version': '版本',
    'ui.about.author': '作者',
    'ui.about.license': '许可证',
    'ui.about.repository': '仓库',
    'ui.about.feedback': '反馈',
    'ui.about.issues': '提交 Issue',
    'ui.close': '关闭',
    // </zh>
  },
  zhHant: {
    // <zhHant>
    'list.separator': '、',

    'ui.disconnected': '連線已中斷，正在重新連線…',
    'ui.updateAvailable': p => `發現新版本 v${p.version}（檢視）`,
    'ui.addRepository': '新增儲存庫',
    'ui.addPlaceholder': '儲存庫或任一 worktree 的路徑',
    'ui.add': '新增',
    'ui.adding': '新增中…',
    'ui.baseBranch': '目前儲存庫的基準分支',
    'ui.basePlaceholder': '留空自動偵測',
    'ui.apply': '套用',
    'ui.applying': '套用中…',
    'ui.removeRepository': '移除此儲存庫',
    'ui.confirmRemove': p => `停止監控「${p.name}」並刪除它的時間軸？儲存庫檔案不受影響。`,
    'ui.idleMinutes': '靜默多少分鐘後提醒',
    'ui.notifications': '瀏覽器通知',
    'ui.pref.newCommit': '新提交',
    'ui.pref.newOverlap': '新的重疊檔案',
    'ui.pref.idle': '活躍後靜默',
    'ui.enableNotifications': '開啟通知權限',
    'ui.notify.unsupported': '目前的瀏覽器不支援通知。',
    'ui.notify.granted': '通知已開啟，頁面保持開啟時生效。',
    'ui.notify.denied': '通知權限被拒絕，請在瀏覽器的網站設定中允許後重新整理頁面。',
    'ui.notify.default': '尚未授予通知權限。',
    'ui.empty': '還沒有監控任何儲存庫。請在左側輸入路徑新增。',
    'ui.tab.cards': '卡片',
    'ui.tab.topology': '關係圖',
    'ui.timeline': '時間軸',
    'ui.resizeTimeline': '拖曳調整時間軸寬度，按兩下恢復預設',
    'ui.resizeFiles': '拖曳調整檔案清單寬度，按兩下恢復預設',
    'ui.hideSidebar': '收合側邊欄',
    'ui.showSidebar': '展開側邊欄',
    'ui.hideTimeline': '收合時間軸',
    'ui.showTimeline': '展開時間軸',
    'ui.noTimeline': '尚無記錄。工具執行期間的變化會顯示在這裡。',
    'ui.requestFailed': p => `請求失敗（${p.status}）`,

    'ui.never': '無記錄',
    'ui.justNow': '剛剛',
    'ui.secondsAgo': p => `${p.count} 秒前`,
    'ui.minutesAgo': p => `${p.count} 分鐘前`,
    'ui.hoursAgo': p => `${p.count} 小時前`,

    'ui.detached': '分離 HEAD',
    'ui.detachedWorktree': p => `${p.name}（分離 HEAD）`,
    'ui.activeRepository': '有活躍的 worktree',
    'ui.overlapCount': '重疊變更的檔案數',
    'ui.error': '錯誤',
    'ui.active': '活躍',
    'ui.mainWorktree': '主目錄',
    'ui.noCommitYet': '尚無提交',
    'ui.missing': '目錄遺失',
    'ui.uncommittedFiles': p => `未提交 ${p.count} 個檔案`,
    'ui.sinceBase': p => `相對 ${p.base}：↑${p.ahead} ↓${p.behind} · ${p.count} 個檔案`,
    'ui.remoteSync': p => `遠端 ${p.upstream}：↑${p.ahead} ↓${p.behind}`,
    'ui.remoteHint': '以最近一次 fetch 的結果為準，本工具不會執行 fetch',
    'ui.baseRemote': p => `${p.base} 相對 ${p.upstream}：↑${p.ahead} ↓${p.behind}`,
    'ui.baseRemoteStale': p => `本地 ${p.base} 落後遠端 ${p.behind} 個提交，各 worktree 的「落後」和「需變基」可能偏舊`,
    'ui.omittedFiles': p => `另有 ${p.count} 個檔案未列出`,
    'ui.overlappingFiles': p => `⚠ ${p.count} 個檔案與其他 worktree 重疊`,
    'ui.lastActivity': '最後活動：',
    'ui.selectWorktree': '請選擇一個 worktree。',
    'ui.uncommitted': '未提交',
    'ui.relativeToBase': p => `相對 ${p.base}`,
    'ui.noChanges': '沒有變更。',
    'ui.hideUnchanged': '隱藏無內容變更的檔案',
    'ui.treeView': '依資料夾層級顯示',
    'ui.hiddenCount': p => `已隱藏 ${p.count} 個`,
    'ui.binary': '二進位',
    'ui.alsoModifiedBy': p => `⚠ 也被 ${p.names} 修改`,
    'ui.tooManyFiles': p => `檔案過多，另有 ${p.count} 個未列出。`,

    'ui.selectFile': '選擇一個檔案查看變更。',
    'ui.fileGone': '該檔案已不在目前的變更清單中。',
    'ui.loading': '正在讀取…',
    'ui.binaryDiff': '二進位檔案，不顯示內容。',
    'ui.emptyDiff': '沒有可顯示的內容（空檔案，或僅重新命名、權限變更）。',
    'ui.truncatedDiff': '內容過大，僅顯示開頭部分。',

    'ui.uncommittedBadge': p => `${p.count} 未提交`,
    'ui.mergedFrom': p => `合併自 ${p.name}`,
    'ui.stackedOn': p => `基於 ${p.name}`,
    'ui.toggleCommits': '展開或收合提交',
    'ui.commitGap': p => `相隔 ${p.count} 個提交`,
    'ui.relation.synced': '已同步',
    'ui.relation.fastForward': '可快轉',
    'ui.relation.diverged': '需變基',
    'ui.relation.behind': p => `落後（已包含於 ${p.base}）`,
    'ui.moreCommits': p => `顯示更早的 ${p.count} 個提交`,
    'ui.noCommits': '還沒有可顯示的提交。',
    'ui.noBaseBranch': '找不到基準分支，請在左側設定。',
    'ui.unrelated': '無法定位（還沒有提交、與基準分支沒有共同歷史，或分叉點早於最近 2000 個提交）：',

    'file.kind.added': '增',
    'file.kind.modified': '改',
    'file.kind.deleted': '刪',
    'file.kind.renamed': '移',
    'file.kind.untracked': '新',
    'file.kind.conflicted': '衝',

    'activity.kind.fileChanged': '變更',
    'activity.kind.fileModified': '再次修改',
    'activity.kind.fileReverted': '還原變更',
    'activity.kind.committed': '新提交',
    'activity.kind.headMoved': 'HEAD 移動',
    'activity.kind.branchSwitched': '切換分支',
    'activity.kind.worktreeAdded': '新增 worktree',
    'activity.kind.worktreeRemoved': '移除 worktree',

    'activity.bulk': p => `${p.count} 個檔案，例如 ${p.items}`,
    'activity.branchSwitched': p => `${p.from ?? '分離 HEAD'} → ${p.to ?? '分離 HEAD'}`,
    'activity.detached': '分離 HEAD',

    'alert.title.newCommit': p => `新提交 · ${p.repo}`,
    'alert.title.newOverlap': p => `重疊變更 · ${p.repo}`,
    'alert.title.idle': p => `已靜默 · ${p.repo}`,
    'alert.commit': p => `${p.worktree}：${p.commit}`,
    'alert.overlap': p => `${p.path} 同時被 ${p.items} 修改`,
    'alert.overlaps': p => `${p.count} 個檔案出現重疊變更，例如 ${p.path}`,
    'alert.idle': p => `${p.worktree} 已 ${p.minutes} 分鐘沒有變化`,

    'git.timeout': p => `git 執行逾時：${p.command}`,
    'git.exit': p => `git 結束代碼 ${p.code}`,
    'git.startFailed': p => p.cause ? `無法啟動 git：${p.cause}` : '無法啟動 git。',
    'repo.unavailable': p => `儲存庫無法使用：${p.path}`,
    'repo.directoryMissing': p => `目錄不存在：${p.path}`,
    'repo.readFailed': p => `讀取儲存庫失敗：${p.cause}`,
    'repo.notMonitorable': p => `不是可監控的 git 儲存庫（裸儲存庫需至少有一個 worktree）：${p.path}`,
    'repo.branchNotFound': p => `找不到分支：${p.name}`,
    'repo.pathRequired': '請輸入儲存庫路徑。',
    'settings.idleRange': p => `靜默提醒時間需在 ${p.min} 到 ${p.max} 分鐘之間。`,
    'diff.readFailed': p => `讀取 diff 失敗：${p.cause}`,
    'diff.invalidScope': '無效的 diff 範圍。',
    'ui.about': '關於',
    'ui.about.version': '版本',
    'ui.about.author': '作者',
    'ui.about.license': '授權條款',
    'ui.about.repository': '儲存庫',
    'ui.about.feedback': '回饋',
    'ui.about.issues': '提交 Issue',
    'ui.close': '關閉',
    // </zhHant>
  },
  en: {
    // <en>
    'list.separator': ', ',

    'ui.disconnected': 'Disconnected, reconnecting…',
    'ui.updateAvailable': p => `New version v${p.version} available (view)`,
    'ui.addRepository': 'Add repository',
    'ui.addPlaceholder': 'Repository or worktree path',
    'ui.add': 'Add',
    'ui.adding': 'Adding…',
    'ui.baseBranch': 'Base branch of this repository',
    'ui.basePlaceholder': 'Empty to auto-detect',
    'ui.apply': 'Apply',
    'ui.applying': 'Applying…',
    'ui.removeRepository': 'Remove repository',
    'ui.confirmRemove': p => `Stop monitoring “${p.name}” and delete its timeline? Repository files are not touched.`,
    'ui.idleMinutes': 'Alert after quiet minutes',
    'ui.notifications': 'Browser notifications',
    'ui.pref.newCommit': 'New commits',
    'ui.pref.newOverlap': 'New overlapping files',
    'ui.pref.idle': 'Quiet after activity',
    'ui.enableNotifications': 'Enable notifications',
    'ui.notify.unsupported': 'This browser does not support notifications.',
    'ui.notify.granted': 'Notifications are on while this page stays open.',
    'ui.notify.denied': 'Notifications are blocked. Allow them in the browser site settings, then reload.',
    'ui.notify.default': 'Notification permission not granted yet.',
    'ui.empty': 'No repository is monitored yet. Enter a path on the left to add one.',
    'ui.tab.cards': 'Cards',
    'ui.tab.topology': 'Graph',
    'ui.timeline': 'Timeline',
    'ui.resizeTimeline': 'Drag to resize the timeline, double-click to reset',
    'ui.resizeFiles': 'Drag to resize the file list, double-click to reset',
    'ui.hideSidebar': 'Collapse the sidebar',
    'ui.showSidebar': 'Expand the sidebar',
    'ui.hideTimeline': 'Collapse the timeline',
    'ui.showTimeline': 'Expand the timeline',
    'ui.noTimeline': 'Nothing yet. Changes made while the tool is running show up here.',
    'ui.requestFailed': p => `Request failed (${p.status})`,

    'ui.never': 'never',
    'ui.justNow': 'just now',
    'ui.secondsAgo': p => `${p.count} s ago`,
    'ui.minutesAgo': p => `${p.count} min ago`,
    'ui.hoursAgo': p => `${p.count} h ago`,

    'ui.detached': 'detached HEAD',
    'ui.detachedWorktree': p => `${p.name} (detached HEAD)`,
    'ui.activeRepository': 'Has an active worktree',
    'ui.overlapCount': 'Files with overlapping changes',
    'ui.error': 'Error',
    'ui.active': 'Active',
    'ui.mainWorktree': 'main worktree',
    'ui.noCommitYet': 'no commit yet',
    'ui.missing': 'Directory missing',
    'ui.uncommittedFiles': p => `${plural(p.count, 'uncommitted file')}`,
    'ui.sinceBase': p => `vs ${p.base}: ↑${p.ahead} ↓${p.behind} · ${plural(p.count, 'file')}`,
    'ui.remoteSync': p => `Remote ${p.upstream}: ↑${p.ahead} ↓${p.behind}`,
    'ui.remoteHint': 'As of the last fetch; this tool never fetches',
    'ui.baseRemote': p => `${p.base} vs ${p.upstream}: ↑${p.ahead} ↓${p.behind}`,
    'ui.baseRemoteStale': p => `Local ${p.base} is ${plural(p.behind, 'commit')} behind its remote, so "Behind" and "Needs rebase" below may be out of date`,
    'ui.omittedFiles': p => `${plural(p.count, 'more file')} not listed`,
    'ui.overlappingFiles': p => `⚠ ${plural(p.count, 'file')} overlapping with other worktrees`,
    'ui.lastActivity': 'Last activity: ',
    'ui.selectWorktree': 'Select a worktree.',
    'ui.uncommitted': 'Uncommitted',
    'ui.relativeToBase': p => `vs ${p.base}`,
    'ui.noChanges': 'No changes.',
    'ui.hideUnchanged': 'Hide files with no content change',
    'ui.treeView': 'Group by folder',
    'ui.hiddenCount': p => `${p.count} hidden`,
    'ui.binary': 'binary',
    'ui.alsoModifiedBy': p => `⚠ also changed by ${p.names}`,
    'ui.tooManyFiles': p => `Too many files: ${p.count} more not listed.`,

    'ui.selectFile': 'Select a file to see its changes.',
    'ui.fileGone': 'This file is no longer in the change list.',
    'ui.loading': 'Loading…',
    'ui.binaryDiff': 'Binary file, content not shown.',
    'ui.emptyDiff': 'Nothing to show (empty file, or only a rename or permission change).',
    'ui.truncatedDiff': 'Content too large, only the beginning is shown.',

    'ui.uncommittedBadge': p => `${p.count} uncommitted`,
    'ui.mergedFrom': p => `merged from ${p.name}`,
    'ui.stackedOn': p => `built on ${p.name}`,
    'ui.toggleCommits': 'Show or hide commits',
    'ui.commitGap': p => `${plural(p.count, 'commit')} apart`,
    'ui.relation.synced': 'In sync',
    'ui.relation.fastForward': 'Can fast-forward',
    'ui.relation.diverged': 'Needs rebase',
    'ui.relation.behind': p => `Behind (contained in ${p.base})`,
    'ui.moreCommits': p => `show ${plural(p.count, 'earlier commit')}`,
    'ui.noCommits': 'No commits to show yet.',
    'ui.noBaseBranch': 'No base branch found. Set one on the left.',
    'ui.unrelated': 'Cannot be placed (no commit yet, no shared history with the base branch, or forked before the latest 2000 commits):',

    'file.kind.added': 'A',
    'file.kind.modified': 'M',
    'file.kind.deleted': 'D',
    'file.kind.renamed': 'R',
    'file.kind.untracked': 'U',
    'file.kind.conflicted': 'C',

    'activity.kind.fileChanged': 'Changed',
    'activity.kind.fileModified': 'Modified again',
    'activity.kind.fileReverted': 'Reverted',
    'activity.kind.committed': 'Committed',
    'activity.kind.headMoved': 'HEAD moved',
    'activity.kind.branchSwitched': 'Switched branch',
    'activity.kind.worktreeAdded': 'Worktree added',
    'activity.kind.worktreeRemoved': 'Worktree removed',

    'activity.bulk': p => `${plural(p.count, 'file')}, e.g. ${p.items}`,
    'activity.branchSwitched': p => `${p.from ?? 'detached HEAD'} → ${p.to ?? 'detached HEAD'}`,
    'activity.detached': 'detached HEAD',

    'alert.title.newCommit': p => `New commit · ${p.repo}`,
    'alert.title.newOverlap': p => `Overlapping changes · ${p.repo}`,
    'alert.title.idle': p => `Gone quiet · ${p.repo}`,
    'alert.commit': p => `${p.worktree}: ${p.commit}`,
    'alert.overlap': p => `${p.path} is changed by ${p.items}`,
    'alert.overlaps': p => `${plural(p.count, 'file')} started overlapping, e.g. ${p.path}`,
    'alert.idle': p => `${p.worktree} has not changed for ${plural(p.minutes, 'minute')}`,

    'git.timeout': p => `git timed out: ${p.command}`,
    'git.exit': p => `git exited with code ${p.code}`,
    'git.startFailed': p => p.cause ? `Could not start git: ${p.cause}` : 'Could not start git.',
    'repo.unavailable': p => `Repository unavailable: ${p.path}`,
    'repo.directoryMissing': p => `Directory not found: ${p.path}`,
    'repo.readFailed': p => `Failed to read the repository: ${p.cause}`,
    'repo.notMonitorable': p => `Not a git repository that can be monitored (a bare repository needs at least one worktree): ${p.path}`,
    'repo.branchNotFound': p => `Branch not found: ${p.name}`,
    'repo.pathRequired': 'Enter a repository path.',
    'settings.idleRange': p => `The quiet time must be between ${p.min} and ${p.max} minutes.`,
    'diff.readFailed': p => `Failed to read the diff: ${p.cause}`,
    'diff.invalidScope': 'Invalid diff scope.',
    'ui.about': 'About',
    'ui.about.version': 'Version',
    'ui.about.author': 'Author',
    'ui.about.license': 'License',
    'ui.about.repository': 'Repository',
    'ui.about.feedback': 'Feedback',
    'ui.about.issues': 'Report an issue',
    'ui.close': 'Close',
    // </en>
  },
};

function initialLanguage() {
  const stored = localStorage.getItem(KEY);
  if (Object.hasOwn(MESSAGES, stored)) return stored;
  const browser = navigator.language?.toLowerCase() ?? '';
  if (!browser.startsWith('zh')) return 'en';
  return /hant|-(tw|hk|mo)\b/.test(browser) ? 'zhHant' : 'zh';
}

let current = initialLanguage();

export const language = () => current;

export const locale = () => LOCALES[current];

// An unknown key is shown as is, so a missing translation stays visible
export function t(key, params = {}) {
  if (!Object.hasOwn(MESSAGES[current], key)) return key;
  const message = MESSAGES[current][key];
  return typeof message === 'function' ? message(params) : message;
}

export function formatText(text) {
  if (!text) return '';
  if (text.code === 'raw') return text.args?.text ?? '';
  const params = { ...text.args };
  if (text.items) params.items = text.items.join(t('list.separator'));
  if (text.cause) params.cause = formatText(text.cause);
  return t(text.code, params);
}

// Static elements of index.html name their key in data-i18n, data-i18n-placeholder or data-i18n-title
export function translatePage() {
  document.documentElement.lang = locale();
  for (const node of document.querySelectorAll('[data-i18n]')) node.textContent = t(node.dataset.i18n);
  for (const node of document.querySelectorAll('[data-i18n-placeholder]')) node.placeholder = t(node.dataset.i18nPlaceholder);
  for (const node of document.querySelectorAll('[data-i18n-title]')) {
    node.title = t(node.dataset.i18nTitle);
    node.setAttribute('aria-label', node.title);
  }
  for (const button of document.querySelectorAll('[data-lang]')) {
    button.classList.toggle('selected', button.dataset.lang === current);
    button.setAttribute('aria-pressed', String(button.dataset.lang === current));
  }
}

export function setLanguage(next) {
  current = next;
  localStorage.setItem(KEY, next);
  translatePage();
}
