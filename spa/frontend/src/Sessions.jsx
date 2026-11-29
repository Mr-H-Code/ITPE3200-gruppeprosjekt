import { useCallback, useRef, useState } from 'react';
import { query } from './api.js';
import { ActionForm, LoadState, Pager, SessionTime, useData } from './ui.jsx';

export function Groups({ api }) {
  const [view, setView] = useState('open');
  return <div>
    <nav aria-label="Study group views">
      <button aria-current={view === 'open' ? 'page' : undefined} onClick={() => setView('open')}>Open groups</button>
      <button aria-current={view === 'mine' ? 'page' : undefined} onClick={() => setView('mine')}>My groups</button>
    </nav>
    {view === 'open' ? <OpenGroups api={api} /> : <MyGroups api={api} />}
  </div>;
}

function OpenGroups({ api }) {
  const [filters, setFilters] = useState('');
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState(null);
  const sessions = useData(api, `/api/sessions?page=${page}&pageSize=50&${filters}`);
  return <section>
    <div className="toolbar"><h2>Open study groups</h2><button type="button" className="secondary" disabled={sessions.loading} onClick={sessions.reload}>{sessions.loading ? 'Refreshing…' : 'Refresh groups'}</button></div>
    <p>Join a session that's already booked, or start your own.</p>
    <div className="panel"><ActionForm onSubmit={values => { setFilters(query(values)); setPage(1); sessions.reload(); }}>
      <div className="form-grid">
        <label>Subject<input name="subject" maxLength={100} /></label>
        <label>Room ID<input name="roomId" type="number" min="1" /></label>
        <label>Floor<input name="floor" type="number" min="0" max="100" /></label>
        <label>From<input name="from" type="date" /></label>
        <label>To<input name="to" type="date" /></label>
        <label>Minimum free seats<input name="minFreeSeats" type="number" min="0" max="1000" /></label>
      </div>
      <button type="submit">Search sessions</button>
    </ActionForm></div>
    {selected && <SessionDetails key={selected} api={api} id={selected} onChanged={sessions.reload} onClose={() => setSelected(null)} />}
    <LoadState resource={sessions} />
    <div className="cards">{sessions.data?.map(session => <article className="panel" key={session.id}>
      <h3>{session.title}</h3><p>{session.subject} · {session.room.name}</p>
      <p><SessionTime item={session} /></p>
      <p>{session.memberCount}/{session.room.capacity} seats occupied · <span className={session.isFull && !session.isMember ? 'tag full' : 'tag open'}>{session.isOwner ? 'Your session' : session.isMember ? 'Joined' : session.isFull ? 'Full' : 'Open'}</span></p>
      {session.isMember ? <button onClick={() => setSelected(session.id)}>Open chat</button> : session.isFull ?
        <button disabled>Full</button> :
        <ActionForm onSubmit={async () => {
          await api(`/api/sessions/${session.id}/participants`, { method: 'POST' });
          sessions.reload();
          setSelected(session.id);
        }}><button type="submit">Join</button></ActionForm>}
    </article>)}</div>
    {sessions.data && <Pager page={page} count={sessions.data.length} onChange={setPage} />}
  </section>;
}

function MyGroups({ api }) {
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState(null);
  const groups = useData(api, `/api/sessions/mine?page=${page}&pageSize=50`);
  return <section>
    <div className="toolbar"><h2>My study groups</h2><button type="button" className="secondary" disabled={groups.loading} onClick={groups.reload}>{groups.loading ? 'Refreshing…' : 'Refresh groups'}</button></div>
    <p>Sessions you own or have joined, including private and completed groups.</p>
    {selected && <SessionDetails key={selected} api={api} id={selected} onChanged={groups.reload} onClose={() => setSelected(null)} />}
    <LoadState resource={groups} />
    <div className="cards">{groups.data?.map(session => <article className="panel" key={session.id}>
      <h3>{session.title}</h3><p>{session.subject} · {session.room.name}</p>
      <p><SessionTime item={session} /></p>
      <p>{session.memberCount}/{session.room.capacity} seats occupied · {session.isOwner ? 'Owner' : 'Participant'} · {session.allowParticipants ? 'Open' : 'Private'}</p>
      <button onClick={() => setSelected(session.id)}>View session</button>
    </article>)}</div>
    {groups.data && <Pager page={page} count={groups.data.length} onChange={setPage} />}
  </section>;
}

function SessionDetails({ api: baseApi, id, onChanged, onClose }) {
  const [deleted, setDeleted] = useState(false);
  const onChangedRef = useRef(onChanged);
  const deletedRef = useRef(false);
  onChangedRef.current = onChanged;
  // A 404 from any session call means the owner cancelled the booking while this panel was open.
  const api = useCallback(async (path, options) => {
    try {
      return await baseApi(path, options);
    } catch (error) {
      if (error.status === 404 && !deletedRef.current) {
        const gone = await baseApi(`/api/sessions/${id}`, { cache: 'no-store' }).then(() => false, check => check.status === 404);
        if (gone) {
          deletedRef.current = true;
          setDeleted(true);
          onChangedRef.current();
        }
      }
      throw error;
    }
  }, [baseApi, id]);
  const resource = useData(api, `/api/sessions/${id}`);
  const session = resource.data;
  async function membership(method) {
    if (method === 'DELETE' && !window.confirm(`Leave ${session.title}? You will lose access to the group chat.`)) return;
    await api(`/api/sessions/${id}/participants${method === 'DELETE' ? '/me' : ''}`, { method });
    resource.reload();
    onChanged();
  }
  if (deleted) return <div className="panel session-detail">
    <div className="toolbar"><h3>Session details</h3><button className="secondary" onClick={onClose}>Close details</button></div>
    <p role="alert" className="error">This study group no longer exists. The owner may have cancelled the booking.</p>
  </div>;
  return <div className="panel session-detail">
    <div className="toolbar"><h3>Session details</h3><button className="secondary" onClick={onClose}>Close details</button></div>
    <LoadState resource={resource} />
    {session && <>
      <h3>{session.title}</h3><p>{session.subject} · {session.room.name} · {session.memberCount}/{session.room.capacity} members</p>
      <p><SessionTime item={session} /></p>
      {session.isOwner ? <p>You own this session. Change or cancel it from My bookings.</p> : session.isMember ?
        <ActionForm onSubmit={() => membership('DELETE')}><button className="secondary" type="submit">Leave session</button></ActionForm> :
        <ActionForm onSubmit={() => membership('POST')}><button type="submit" disabled={session.isFull || !session.allowParticipants}>Join session</button></ActionForm>}
      {session.isMember ? <Chat api={api} id={id} /> : <p>Join this session to read and send messages.</p>}
    </>}
  </div>;
}

function Chat({ api, id }) {
  const [afterId, setAfterId] = useState(0);
  const [editing, setEditing] = useState(null);
  const messages = useData(api, `/api/sessions/${id}/messages?afterId=${afterId}&take=100`);
  return <section className="chat">
    <div className="toolbar"><h4>Session chat</h4><button className="secondary" onClick={messages.reload}>Refresh messages</button></div>
    <p className="muted">Messages refresh when you press Refresh messages.</p>
    <LoadState resource={messages} />
    <ol className="messages">{messages.data?.map(message => <li key={message.id} className={message.isMine ? 'mine' : undefined}>
      <strong>{message.senderName}{message.isMine ? ' (you)' : ''}</strong>
      <time dateTime={message.createdAtUtc}>{new Date(message.createdAtUtc).toLocaleString()}</time>
      <p className="message-content">{message.content}</p>
      {message.isMine && <div className="toolbar">
        <button className="secondary" onClick={() => setEditing(message)}>Edit message</button>
        <ActionForm onSubmit={async () => {
          if (!window.confirm('Delete this message? This cannot be undone.')) return;
          await api(`/api/sessions/${id}/messages/${message.id}`, { method: 'DELETE' });
          if (editing?.id === message.id) setEditing(null);
          messages.reload();
        }}><button className="danger" type="submit">Delete message</button></ActionForm>
      </div>}
    </li>)}</ol>
    <div className="toolbar">
      <button className="secondary" disabled={afterId === 0} onClick={() => setAfterId(0)}>First messages</button>
      <button className="secondary" disabled={messages.data?.length !== 100} onClick={() => setAfterId(messages.data.at(-1).id)}>Next 100 messages</button>
    </div>
    {editing && <ActionForm key={editing.id} onSubmit={async values => {
      await api(`/api/sessions/${id}/messages/${editing.id}`, { method: 'PUT', body: values });
      setEditing(null);
      messages.reload();
    }}>
      <label>Edit your message<textarea name="content" required maxLength={1000} defaultValue={editing.content} /></label>
      <div className="toolbar"><button type="submit">Save message</button><button type="button" className="secondary" onClick={() => setEditing(null)}>Close editor</button></div>
    </ActionForm>}
    <ActionForm reset success="Message sent." onSubmit={async values => {
      const message = await api(`/api/sessions/${id}/messages`, { method: 'POST', body: values });
      // Keep the current page when the new message fits; only jump when the page is full.
      if ((messages.data?.length ?? 0) >= 100) setAfterId(message.id - 1);
      messages.reload();
    }}>
      <label>New message<textarea name="content" required maxLength={1000} /></label>
      <button type="submit">Send message</button>
    </ActionForm>
  </section>;
}
