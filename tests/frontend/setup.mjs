// Gives the browser modules the few globals they read when they are imported outside a browser.
// Import this file before any module of wwwroot.
const store = new Map();

Object.defineProperty(globalThis, 'localStorage', {
  configurable: true,
  value: {
    getItem: key => store.get(key) ?? null,
    setItem: (key, value) => { store.set(key, String(value)); },
    removeItem: key => { store.delete(key); },
    clear: () => store.clear(),
  },
});

Object.defineProperty(globalThis, 'navigator', {
  configurable: true,
  value: { language: 'en-US' },
});

// Modules under wwwroot, loaded after the globals above exist
export const load = name => import(new URL(`../../src/GitWorktreeMonitor.Server/wwwroot/${name}`, import.meta.url));
