import { useCallback, useEffect, useRef, useState } from 'react';
import { request } from './api.js';
import { readSession, saveSession } from './session.js';
import { Login, Activation } from './Auth.jsx';
import { Rooms, Bookings } from './Bookings.jsx';
import { Groups } from './Sessions.jsx';
import { Admin } from './Admin.jsx';
import { useReveal } from './ui.jsx';

export default function App() {
  const [session, setSession] = useState(readSession);
  const [checking, setChecking] = useState(Boolean(session));
  // Remember the open tab so a browser reload keeps the user on the same screen.
  const [page, setPageState] = useState(() => sessionStorage.getItem('study-room-page') || 'Rooms');
  const setPage = useCallback(name => {
    sessionStorage.setItem('study-room-page', name);
    setPageState(name);
  }, []);
  const [notice, setNotice] = useState('');
  // Activation and reset links use real URLs; other screens use simple tabs.
  const [activation, setActivation] = useState(() => {
    const path = window.location.pathname;
    if (path !== '/activate' && path !== '/reset-password') return null;
    const params = new URLSearchParams(window.location.search);
    return { userId: params.get('userId') || '', token: params.get('token') || '', reset: path === '/reset-password' };
  });

  const endSession = useCallback((message = '') => {
    saveSession(null);
    setSession(null);
    setChecking(false);
    setPage('Rooms');
    setNotice(message);
  }, [setPage]);

  useEffect(() => saveSession(session), [session]);

  // Ask the backend for current roles before showing a restored session.
  useEffect(() => {
    if (!checking || !session) return;
    const controller = new AbortController();
    request('/api/auth/me', { token: session.token, signal: controller.signal })
      .then(user => setSession(current => current ? { ...current, user } : null))
      .catch(error => {
        if (error.name !== 'AbortError') endSession('Could not restore your session. Please sign in again.');
      })
      .finally(() => {
        if (!controller.signal.aborted) setChecking(false);
      });
    return () => controller.abort();
  }, [checking, session?.token, endSession]);

  // A stable function prevents child GET effects from running on every render.
  const api = useCallback(async (path, options = {}) => {
    try {
      return await request(path, { ...options, token: session?.token });
    } catch (error) {
      if (error.status === 401 && session) endSession('Your session ended. Please sign in again.');
      throw error;
    }
  }, [session, endSession]);

  useEffect(() => {
    if (!session) return;
    const remaining = new Date(session.expiresAtUtc).getTime() - Date.now();
    const timer = setTimeout(() => endSession('Your session expired. Please sign in again.'), Math.max(0, remaining));
    return () => clearTimeout(timer);
  }, [session, endSession]);

  function finishActivation() {
    window.history.replaceState({}, '', '/');
    setNotice(activation.reset ? 'Password changed. You can now sign in.' : 'Account activated. You can now sign in.');
    setActivation(null);
  }

  const isAdmin = !checking && session?.user.roles.includes('Admin');
  const pages = isAdmin ? ['Rooms', 'My bookings', 'Groups', 'Admin'] : ['Rooms', 'My bookings', 'Groups'];
  const current = pages.includes(page) ? page : 'Rooms';
  const contentRef = useRef(null);
  useReveal(contentRef, current);
  return <>
    <header className="site-header">
      <div><span className="eyebrow">ITPE3200 · SUBAPP 2</span><h1>Study rooms</h1></div>
      {session && !checking && <div className="account"><span>{session.user.email}</span><button onClick={() => endSession()}>Sign out</button></div>}
    </header>
    <main ref={contentRef}>
      {checking ? <p role="status">Restoring your session…</p> : activation ? <Activation api={api} activation={activation} onDone={finishActivation} /> : !session ?
        <Login api={api} notice={notice} onLogin={value => { setNotice(''); setSession(value); }} /> : <>
          <nav aria-label="Main navigation">{pages.map(name =>
            <button key={name}             aria-current={current === name ? 'page' : undefined} onClick={() => setPage(name)}>{name}</button>)}
          </nav>
                      {current === 'Rooms' && <Rooms api={api} onBooked={() => setPage('My bookings')} />}
                      {current === 'My bookings' && <Bookings api={api} />}
                      {current === 'Groups' && <Groups api={api} />}
                      {current === 'Admin' && <Admin api={api} />}
        </>}
    </main>
    <footer>Study room booking · React test frontend</footer>
  </>;
}
