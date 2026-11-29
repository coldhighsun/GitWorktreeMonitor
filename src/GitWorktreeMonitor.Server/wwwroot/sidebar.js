import { translatePage } from './i18n.js';

// The button collapses a panel to a narrow strip and brings it back
function setUpPanelToggle(button, layout, { key, className, expandedGlyph, collapsedGlyph, hideKey, showKey }) {
  function apply(collapsed) {
    layout.classList.toggle(className, collapsed);
    button.textContent = collapsed ? collapsedGlyph : expandedGlyph;
    button.setAttribute('aria-expanded', String(!collapsed));
    button.dataset.i18nTitle = collapsed ? showKey : hideKey;
    translatePage();
  }

  apply(localStorage.getItem(key) === 'true');

  button.addEventListener('click', () => {
    const collapsed = !layout.classList.contains(className);
    localStorage.setItem(key, collapsed);
    apply(collapsed);
  });
}

export function setUpSidebarToggle(button, layout) {
  setUpPanelToggle(button, layout, {
    key: 'gwm.sidebarCollapsed',
    className: 'sidebar-collapsed',
    expandedGlyph: '«',
    collapsedGlyph: '»',
    hideKey: 'ui.hideSidebar',
    showKey: 'ui.showSidebar',
  });
}

export function setUpTimelineToggle(button, layout) {
  setUpPanelToggle(button, layout, {
    key: 'gwm.timelineCollapsed',
    className: 'timeline-collapsed',
    expandedGlyph: '»',
    collapsedGlyph: '«',
    hideKey: 'ui.hideTimeline',
    showKey: 'ui.showTimeline',
  });
}
