const key = 'study-room-session';

// sessionStorage survives a page refresh, but is scoped to the browser tab.
export function readSession() {
  try {
    const saved = JSON.parse(sessionStorage.getItem(key));
    if (saved?.token && new Date(saved.expiresAtUtc).getTime() > Date.now()) return saved;
  } catch {
    // Missing, malformed, or unavailable browser storage means signed out.
  }
  return null;
}

export function saveSession(session) {
  try {
    if (session) sessionStorage.setItem(key, JSON.stringify(session));
    else sessionStorage.removeItem(key);
  } catch {
    // If storage is blocked, the in-memory session still works until refresh.
  }
}

const pageKey = 'study-room-page';

export function readPage() {
  try {
    return sessionStorage.getItem(pageKey) || 'Rooms';
  } catch {
    return 'Rooms';
  }
}

export function savePage(page) {
  try {
    sessionStorage.setItem(pageKey, page);
  } catch {
    // If storage is blocked, the in-memory page state still works until refresh.
  }
}
