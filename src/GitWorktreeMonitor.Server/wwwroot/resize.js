const KEY = 'gwm.timelineWidth';
const PROPERTY = '--timeline-width';
const MIN = 220;
const MAX = 800;
// Sidebar plus the narrowest main area, matching the column limit in styles.css
const RESERVED = 630;
const STEP = 16;

// Drag, double click and arrow keys on the handle set the width of the timeline column
export function setUpTimelineResizer(handle, layout) {
  const timeline = layout.querySelector('.timeline');
  const maxWidth = () => Math.max(MIN, Math.min(MAX, layout.clientWidth - RESERVED));
  let drag = null;

  function describe() {
    handle.setAttribute('aria-valuemin', MIN);
    handle.setAttribute('aria-valuemax', maxWidth());
    handle.setAttribute('aria-valuenow', timeline.offsetWidth);
  }

  function apply(width) {
    layout.style.setProperty(PROPERTY, `${width}px`);
    describe();
  }

  const clamp = width => Math.round(Math.min(maxWidth(), Math.max(MIN, width)));
  const save = width => localStorage.setItem(KEY, width);

  // The stored width is the preference; styles.css narrows it while the window is too small
  const stored = Number(localStorage.getItem(KEY));
  if (stored >= MIN && stored <= MAX) apply(stored);
  else describe();

  handle.addEventListener('pointerdown', event => {
    if (event.button !== 0) return;
    // Keeps the drag from selecting text
    event.preventDefault();
    handle.focus();
    handle.setPointerCapture(event.pointerId);
    handle.classList.add('dragging');
    drag = { x: event.clientX, start: timeline.offsetWidth, width: null };
  });

  handle.addEventListener('pointermove', event => {
    if (!drag || (drag.width === null && event.clientX === drag.x)) return;
    drag.width = clamp(drag.start + drag.x - event.clientX);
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
    localStorage.removeItem(KEY);
    layout.style.removeProperty(PROPERTY);
    describe();
  });

  handle.addEventListener('keydown', event => {
    const direction = { ArrowLeft: 1, ArrowRight: -1 }[event.key];
    if (!direction) return;
    event.preventDefault();
    const width = clamp(timeline.offsetWidth + direction * STEP);
    apply(width);
    save(width);
  });

  window.addEventListener('resize', describe);
}
