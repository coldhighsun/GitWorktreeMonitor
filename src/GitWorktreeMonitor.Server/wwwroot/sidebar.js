import { translatePage } from './i18n.js';

const KEY = 'gwm.sidebarCollapsed';

// The button collapses the sidebar to a narrow strip and brings it back
export function setUpSidebarToggle(button, layout) {
  function apply(collapsed) {
    layout.classList.toggle('sidebar-collapsed', collapsed);
    button.textContent = collapsed ? '»' : '«';
    button.setAttribute('aria-expanded', String(!collapsed));
    button.dataset.i18nTitle = collapsed ? 'ui.showSidebar' : 'ui.hideSidebar';
    translatePage();
  }

  apply(localStorage.getItem(KEY) === 'true');

  button.addEventListener('click', () => {
    const collapsed = !layout.classList.contains('sidebar-collapsed');
    localStorage.setItem(KEY, collapsed);
    apply(collapsed);
  });
}
