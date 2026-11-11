import { useCallback, useEffect, useState } from 'react';
import { request } from './api.js';
import { readSession, saveSession } from './session.js';
import { Login, Activation } from './Auth.jsx';
import { Rooms, Bookings } from './Bookings.jsx';
import { Sessions } from './Sessions.jsx';
import { Admin } from './Admin.jsx';

export default function App() {
  const [session, setSession] = useState(readSession);
  const [checking, setChecking] = useState(Boolean(session));
  const [page, setPage] = useState('Rooms');
  const [notice, setNotice] = useState('');
  // Activation links use a real /activate URL; other screens use simple tabs.
  const [activation, setActivation] = useState(() => {
    if (window.location.pathname !== '/activate') return null;
    const params = new URLSearchParams(window.location.search);
    return { userId: params.get('userId') || '', token: params.get('token') || '' };
  });

  const endSession = useCallback((message = '') => {
    saveSession(null);
    setSession(null);
    setChecking(false);
    setPage('Rooms');
    setNotice(message);
  }, []);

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
    setActivation(null);
    setNotice('Account activated. You can now sign in.');
  }

  const isAdmin = !checking && session?.user.roles.includes('Admin');
  const pages = isAdmin ? ['Rooms', 'My bookings', 'Sessions', 'Admin'] : ['Rooms', 'My bookings', 'Sessions'];
  return <>
    <header className="site-header">
      <div className="inner">
        <h1>StudyRoom</h1>
        {session && !checking && <div className="account">
          <span>{session.user.email}</span>
          <button onClick={() => endSession()}>Sign out</button>
          <div className="avatar" aria-hidden="true">{session.user.email.charAt(0).toUpperCase()}</div>
        </div>}
      </div>
    </header>
    <main>
      {checking ? <p role="status">Restoring your session…</p> : activation ? <Activation api={api} activation={activation} onDone={finishActivation} /> : !session ?
        <Login api={api} notice={notice} onLogin={value => { setNotice(''); setSession(value); }} /> : <>
          <nav aria-label="Main navigation">{pages.map(name =>
            <button key={name} aria-current={page === name ? 'page' : undefined} onClick={() => setPage(name)}>{name}</button>)}
          </nav>
          {page === 'Rooms' && <Rooms api={api} onBooked={() => setPage('My bookings')} />}
          {page === 'My bookings' && <Bookings api={api} />}
          {page === 'Sessions' && <Sessions api={api} />}
          {page === 'Admin' && isAdmin && <Admin api={api} />}
        </>}
    </main>
    <footer>StudyRoom · book a room, study together.</footer>
  </>;
}
