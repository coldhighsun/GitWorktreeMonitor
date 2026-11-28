import { el } from './dom.js';
import { t } from './i18n.js';

const MARK = { context: ' ', added: '+', removed: '-' };

export function renderDiff(container, fileDiff) {
  const rows = fileDiff.hunks.flatMap(hunk => [
    el('tr', { class: 'hunk' }, el('td', { colspan: '4' }, hunk.header)),
    ...hunk.lines.map(line => el('tr', { class: line.kind },
      el('td', { class: 'number' }, line.oldNumber ?? ''),
      el('td', { class: 'number' }, line.newNumber ?? ''),
      el('td', { class: 'mark' }, MARK[line.kind]),
      el('td', { class: 'code' }, line.text))),
  ]);

  let note = null;
  if (fileDiff.isBinary) note = t('ui.binaryDiff');
  else if (rows.length === 0) note = t('ui.emptyDiff');

  container.replaceChildren(...[
    el('div', { class: 'diff-head' }, fileDiff.path),
    note && el('p', { class: 'muted' }, note),
    rows.length > 0 && el('table', {}, el('tbody', {}, rows)),
    fileDiff.isTruncated && el('p', { class: 'warn' }, t('ui.truncatedDiff')),
  ].filter(Boolean));
}
