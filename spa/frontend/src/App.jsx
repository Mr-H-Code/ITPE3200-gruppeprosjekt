import { useCallback, useEffect, useRef, useState } from 'react';
import { request } from './api.js';
import { readSession, saveSession, readPage, savePage } from './session.js';
import { Login, Activation } from './Auth.jsx';
import { Rooms, Bookings } from './Bookings.jsx';
import { Groups } from './Sessions.jsx';
import { Admin } from './Admin.jsx';
import { useReveal } from './ui.jsx';

export default function App() {
  const [session, setSession] = useState(readSession);
  const [checking, setChecking] = useState(Boolean(session));
  // Remember the open tab so a browser reload keeps the user on the same screen.
  const [page, setPageState] = useState(readPage);
  const setPage = useCallback(name => {
    savePage(name);
    setPageState(name);
  }, []);
  const [restoreError, setRestoreError] = useState('');
  const [restoreAttempt, setRestoreAttempt] = useState(0);
  const [notice, setNotice] = useState('');
  // Activation and reset links use real URLs; other screens use simple tabs.
  const [activation, setActivation] = useState(() => {
    const path = window.location.pathname;
    if (path !== '/activate' && path !== '/reset-password') return null;
    const params = new URLSearchParams(window.location.hash.slice(1) || window.location.search);
    return { userId: params.get('userId') || '', token: params.get('token') || '', reset: path === '/reset-password' };
  });

  const endSession = useCallback((message = '') => {
    saveSession(null);
    setSession(null);
    setChecking(false);
    setRestoreError('');
    setPage('Rooms');
    setNotice(message);
  }, [setPage]);

  useEffect(() => saveSession(session), [session]);

  // Ask the backend for current roles before showing a restored session.
  useEffect(() => {
    if (!checking || !session) return;
    const controller = new AbortController();
    request('/api/auth/me', { token: session.token, signal: controller.signal })
      .then(user => {
        if (controller.signal.aborted) return;
        setSession(current => current ? { ...current, user } : null);
        setChecking(false);
      })
      .catch(error => {
        if (controller.signal.aborted) return;
        if (error.status === 401) endSession('Your session ended. Please sign in again.');
        else setRestoreError('Could not check your session. Try again when the API is available.');
      });
    return () => controller.abort();
  }, [checking, session?.token, endSession, restoreAttempt]);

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
      {checking ? (restoreError ? <section>
        <p role="alert">{restoreError}</p>
        <button onClick={() => { setRestoreError(''); setRestoreAttempt(value => value + 1); }}>Retry</button>
        <button onClick={() => endSession()}>Sign out</button>
      </section> : <p role="status">Restoring your session…</p>) : activation ? <Activation api={api} activation={activation} onDone={finishActivation} /> : !session ?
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
