import { useRef, useState } from 'react';
import { query } from './api.js';
import { ActionForm, LoadState, Pager, SessionTime, Slots, useData, useReveal } from './ui.jsx';

function todayLocal() {
  const date = new Date();
  const month = String(date.getMonth() + 1).padStart(2, '0');
  const day = String(date.getDate()).padStart(2, '0');
  return `${date.getFullYear()}-${month}-${day}`;
}

// The same fields serve creation and editing; the server owns IDs and dates.
function BookingForm({ api, rooms, booking, roomId, date, timeSlot, onSaved }) {
  const minDate = todayLocal();
  const bookingHasStarted = booking?.hasStarted;
  async function save(values) {
    const body = {
      ...values,
      roomId: Number(values.roomId),
      timeSlot: Number(values.timeSlot),
      allowParticipants: values.allowParticipants === 'on',
    };
    await api(booking ? `/api/bookings/${booking.id}` : '/api/bookings', {
      method: booking ? 'PUT' : 'POST', body,
    });
    onSaved();
  }
  return <ActionForm onSubmit={save}>
    {bookingHasStarted && <p className="muted" role="note">
      This booking has already started. To save your changes, choose a future date and time.
    </p>}
    <label>Room<select name="roomId" defaultValue={booking?.room.id || roomId} required>
      {rooms.filter(room => room.isAvailable || room.roomId === booking?.room.id).map(room =>
        <option key={room.roomId} value={room.roomId}>{room.name} · {room.capacity} seats{!room.isAvailable ? ' (disabled)' : ''}</option>)}
    </select></label>
    <div className="form-grid">
      <label>Date<input name="date" type="date" min={minDate} defaultValue={booking?.date || date || ''} required /></label>
      <label>Time slot<Slots value={booking?.timeSlot || timeSlot || 1} /></label>
      <label>Subject<input name="subject" defaultValue={booking?.subject || ''} required maxLength={100} /></label>
      <label>Topic<input name="topic" defaultValue={booking?.topic || ''} required maxLength={100} /></label>
    </div>
    <label className="checkbox"><input name="allowParticipants" type="checkbox" defaultChecked={booking ? booking.allowParticipants : true} /> Allow other students to join</label>
    <p className="muted">Choose a future slot. Times follow the backend server's local timezone.</p>
    <button type="submit">{booking ? 'Save booking' : 'Create booking'}</button>
  </ActionForm>;
}

export function Rooms({ api, onBooked }) {
  const minDate = todayLocal();
  const [path, setPath] = useState('/api/rooms/search?pageSize=100');
  const [selected, setSelected] = useState(null);
  const [slot, setSlot] = useState({});
  const bookingPanelRef = useRef(null);
  const rooms = useData(api, path);
  useReveal(bookingPanelRef, selected?.roomId);
  return <section>
    <h2>Find a room</h2>
    <p>Search for a space, then choose a date and time to book it.</p>
    <div className="panel"><ActionForm onSubmit={values => {
      if (Boolean(values.date) !== Boolean(values.timeSlot)) throw new Error('Choose both a date and time slot, or leave both empty.');
      setPath(`/api/rooms/search?${query({ ...values, pageSize: 100 })}`);
      setSlot({ date: values.date, timeSlot: Number(values.timeSlot) || undefined });
      rooms.reload();
      setSelected(null);
    }}>
      <div className="form-grid">
        <label>Room name<input name="name" placeholder="e.g. A101" maxLength={100} /></label>
        <label>Floor<input name="floor" type="number" min="0" max="100" /></label>
        <label>Minimum seats<input name="minCapacity" type="number" min="1" max="1000" /></label>
        <label>Date<input name="date" type="date" min={minDate} /></label>
        <label>Time slot<Slots optional /></label>
      </div>
      <button type="submit">Search rooms</button>
    </ActionForm></div>
    {selected && <div className="panel" key={selected.roomId} ref={bookingPanelRef}>
      <div className="toolbar"><h3 tabIndex="-1" data-reveal-focus>Book {selected.name}</h3><button className="secondary" onClick={() => setSelected(null)}>Close booking form</button></div>
      <BookingForm api={api} rooms={[selected]} roomId={selected.roomId} date={slot.date} timeSlot={slot.timeSlot} onSaved={onBooked} />
    </div>}
    <LoadState resource={rooms} />
    <div className="cards">{rooms.data?.map(room => <article className={room.isAvailable ? 'panel room' : 'panel room off'} key={room.roomId}>
      <h3>{room.name}</h3><p>Floor {room.floor} · {room.capacity} seats · <span className={room.isAvailable ? 'tag open' : 'tag off'}>{room.isAvailable ? 'Free' : 'Not available'}</span></p>
      <button onClick={() => setSelected(room)}>Book {room.name}</button>
    </article>)}</div>
    {rooms.data?.length === 100 && <p>Showing up to 100 rooms. Narrow your search to find a specific room.</p>}
  </section>;
}

export function Bookings({ api }) {
  const [page, setPage] = useState(1);
  const [editing, setEditing] = useState(null);
  const editorRef = useRef(null);
  const bookings = useData(api, `/api/bookings?page=${page}&pageSize=50`);
  const rooms = useData(api, '/api/rooms');
  useReveal(editorRef, editing?.id);
  return <section>
    <div className="toolbar"><h2>My bookings</h2><button className="secondary" onClick={bookings.reload}>Refresh bookings</button></div>
    <LoadState resource={bookings} />
    {editing && <div className="panel" key={editing.id} ref={editorRef}>
      <h3 tabIndex="-1" data-reveal-focus>Edit booking</h3><LoadState resource={rooms} />
      {rooms.data && <BookingForm api={api} rooms={rooms.data} booking={editing} onSaved={() => { setEditing(null); bookings.reload(); }} />}
      <button className="secondary" onClick={() => setEditing(null)}>Close editor</button>
    </div>}
    {bookings.data?.map(booking => <article className="panel" key={booking.id}>
      <h3>{booking.topic}</h3><p>{booking.subject} · {booking.room.name}</p>
      <p><SessionTime item={booking} /></p>
      <p><span className={booking.allowParticipants ? 'tag open' : 'tag'}>{booking.allowParticipants ? 'Open to other students' : 'Private session'}</span></p>
      <div className="toolbar">
        <button className="secondary" onClick={() => setEditing(booking)}>Edit booking</button>
        <ActionForm onSubmit={async () => {
          const session = await api(`/api/sessions/${booking.sessionId}`);
          const otherParticipants = Math.max(0, session.memberCount - 1);
          const impact = otherParticipants > 0
            ? `${otherParticipants} other ${otherParticipants === 1 ? 'participant' : 'participants'} will lose access to the group.`
            : 'No other participants are currently in the group.';
          if (!window.confirm(`Cancel ${booking.topic}?\n\n${impact}\nThe group and its chat will also be deleted.`)) return;
          await api(`/api/bookings/${booking.id}`, { method: 'DELETE' });
          if (editing?.id === booking.id) setEditing(null);
          bookings.reload();
        }}><button className="danger" type="submit">Cancel booking</button></ActionForm>
      </div>
    </article>)}
    {bookings.data && <Pager page={page} count={bookings.data.length} onChange={setPage} />}
  </section>;
}
