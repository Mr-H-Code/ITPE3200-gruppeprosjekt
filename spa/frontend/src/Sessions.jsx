import { useState } from 'react';
import { query } from './api.js';
import { ActionForm, LoadState, Pager, SessionTime, useData } from './ui.jsx';

export function Sessions({ api }) {
  const [filters, setFilters] = useState('');
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState(null);
  const sessions = useData(api, `/api/sessions?page=${page}&pageSize=50&${filters}`);
  return <section>
    <div className="toolbar"><h2>Study groups</h2><button className="secondary" onClick={sessions.reload}>Refresh sessions</button></div>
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
    <div className="cards">{sessions.data?.map(session => <article className="panel room" key={session.id}>
      <div className="tile group">{session.room.name}<small>{6 + session.timeSlot * 2}:00</small></div>
      <div className="text">
        <h3>{session.title}</h3>
        <p><SessionTime item={session} /> · {session.memberCount}/{session.room.capacity} joined</p>
        <div className="tags">
          <span className="tag">{session.subject}</span>
          {session.isOwner ? <span className="tag">Your group</span> : session.isMember ? <span className="tag open">Joined</span> :
            session.isFull ? <span className="tag full">Full</span> : <span className="tag open">{session.room.capacity - session.memberCount} free</span>}
        </div>
      </div>
      <button className="secondary" onClick={() => setSelected(session.id)}>View</button>
    </article>)}</div>
    {sessions.data && <Pager page={page} count={sessions.data.length} onChange={setPage} />}
  </section>;
}

function SessionDetails({ api, id, onChanged, onClose }) {
  const resource = useData(api, `/api/sessions/${id}`);
  const session = resource.data;
  async function membership(method) {
    await api(`/api/sessions/${id}/participants${method === 'DELETE' ? '/me' : ''}`, { method });
    resource.reload();
    onChanged();
  }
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
      <strong>{message.isMine ? 'You' : message.senderName}</strong>
      <time dateTime={message.createdAtUtc}>{new Date(message.createdAtUtc).toLocaleString()}</time>
      <p className="message-content">{message.content}</p>
      {message.isMine && <div className="toolbar">
        <button className="secondary" onClick={() => setEditing(message)}>Edit</button>
        <ActionForm onSubmit={async () => {
          await api(`/api/sessions/${id}/messages/${message.id}`, { method: 'DELETE' });
          if (editing?.id === message.id) setEditing(null);
          messages.reload();
        }}><button className="danger" type="submit">Delete</button></ActionForm>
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
      // Jump to the new message even when the history contains more than 100.
      setAfterId(message.id - 1);
      messages.reload();
    }}>
      <label>New message<textarea name="content" required maxLength={1000} /></label>
      <button type="submit">Send message</button>
    </ActionForm>
  </section>;
}
