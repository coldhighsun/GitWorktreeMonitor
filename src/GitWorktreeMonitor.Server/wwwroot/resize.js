const STEP = 16;

// Narrowest main area; styles.css uses the same value in the timeline column limit
const MIN_MAIN = 400;
// Handle column plus the narrowest diff pane, matching the column limit in styles.css
const RESERVED_DIFF = 150;

export function setUpTimelineResizer(handle, layout) {
  const sidebar = layout.querySelector('.sidebar');
  setUpResizer(handle, {
    container: layout,
    column: layout.querySelector('.timeline'),
    key: 'gwm.timelineWidth',
    property: '--timeline-width',
    min: 220,
    max: () => Math.min(800, layout.clientWidth - sidebar.offsetWidth - MIN_MAIN),
    // The column is right of the handle, so dragging left widens it
    grows: -1,
  });
}

export function setUpFilesResizer(handle, detail) {
  setUpResizer(handle, {
    container: detail,
    column: detail.querySelector('.files'),
    key: 'gwm.filesWidth',
    property: '--files-width',
    min: 220,
    max: () => detail.clientWidth - RESERVED_DIFF,
    grows: 1,
  });
}

// Drag, double click and arrow keys on the handle set the width of a column
function setUpResizer(handle, { container, column, key, property, min, max, grows }) {
  const maxWidth = () => Math.max(min, max());
  let drag = null;

  function describe() {
    handle.setAttribute('aria-valuemin', min);
    handle.setAttribute('aria-valuemax', maxWidth());
    handle.setAttribute('aria-valuenow', column.offsetWidth);
  }

  function apply(width) {
    container.style.setProperty(property, `${width}px`);
    describe();
  }

  const clamp = width => Math.round(Math.min(maxWidth(), Math.max(min, width)));
  const save = width => localStorage.setItem(key, width);

  // The stored width is the preference; styles.css narrows the column while there is too little room.
  // It is not checked against the maximum, which depends on the current size of the page.
  const stored = Number(localStorage.getItem(key));
  if (stored >= min) apply(stored);

  handle.addEventListener('pointerdown', event => {
    if (event.button !== 0) return;
    // Keeps the drag from selecting text
    event.preventDefault();
    handle.focus();
    handle.setPointerCapture(event.pointerId);
    handle.classList.add('dragging');
    drag = { x: event.clientX, start: column.offsetWidth, width: null };
  });

  handle.addEventListener('pointermove', event => {
    if (!drag || (drag.width === null && event.clientX === drag.x)) return;
    drag.width = clamp(drag.start + grows * (event.clientX - drag.x));
    apply(drag.width);
  });

  // Fires after pointerup and pointercancel alike
  handle.addEventListener('lostpointercapture', () => {
    // A click without movement keeps the preference untouched
    if (drag && drag.width !== null) save(drag.width);
    drag = null;
    handle.classList.remove('dragging');
  });

  handle.addEventListener('dblclick', () => {
    localStorage.removeItem(key);
    container.style.removeProperty(property);
    describe();
  });

  handle.addEventListener('keydown', event => {
    const direction = { ArrowLeft: -1, ArrowRight: 1 }[event.key];
    if (!direction) return;
    event.preventDefault();
    const width = clamp(column.offsetWidth + grows * direction * STEP);
    apply(width);
    save(width);
  });

  // Covers window resizes, the sidebar toggle and the content becoming visible
  const observer = new ResizeObserver(describe);
  observer.observe(container);
  observer.observe(column);
}
