import { useState } from 'react';
import { query } from './api.js';
import { ActionForm, LoadState, Pager, SessionTime, Slots, useData } from './ui.jsx';

// The same fields serve creation and editing; the server owns IDs and dates.
function BookingForm({ api, rooms, booking, roomId, onSaved }) {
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
    <label>Room<select name="roomId" defaultValue={booking?.room.id || roomId} required>
      {rooms.filter(room => room.isAvailable || room.roomId === booking?.room.id).map(room =>
        <option key={room.roomId} value={room.roomId}>{room.name} · {room.capacity} seats{!room.isAvailable ? ' (disabled)' : ''}</option>)}
    </select></label>
    <div className="form-grid">
      <label>Date<input name="date" type="date" defaultValue={booking?.date || ''} required /></label>
      <label>Time slot<Slots value={booking?.timeSlot || 1} /></label>
      <label>Subject<input name="subject" defaultValue={booking?.subject || ''} required maxLength={100} /></label>
      <label>Topic<input name="topic" defaultValue={booking?.topic || ''} required maxLength={100} /></label>
    </div>
    <label className="checkbox"><input name="allowParticipants" type="checkbox" defaultChecked={booking ? booking.allowParticipants : true} /> Allow other students to join</label>
    <p className="muted">Choose a future slot. Times follow the backend server's local timezone.</p>
    <button type="submit">{booking ? 'Save booking' : 'Create booking'}</button>
  </ActionForm>;
}

export function Rooms({ api, onBooked }) {
  const [path, setPath] = useState('/api/rooms/search?pageSize=100');
  const [selected, setSelected] = useState(null);
  const rooms = useData(api, path);
  return <section>
    <h2>Find a quiet place</h2>
    <p>Search by name, floor, seats, date and time. Green rooms are free to book.</p>
    <div className="panel"><ActionForm onSubmit={values => {
      if (Boolean(values.date) !== Boolean(values.timeSlot)) throw new Error('Choose both a date and time slot, or leave both empty.');
      setPath(`/api/rooms/search?${query({ ...values, pageSize: 100 })}`);
      rooms.reload();
      setSelected(null);
    }}>
      <div className="form-grid">
        <label>Room name<input name="name" placeholder="e.g. A101" maxLength={100} /></label>
        <label>Floor<input name="floor" type="number" min="0" max="100" /></label>
        <label>Minimum seats<input name="minCapacity" type="number" min="1" max="1000" /></label>
        <label>Date<input name="date" type="date" /></label>
        <label>Time slot<Slots optional /></label>
      </div>
      <button type="submit">Search rooms</button>
    </ActionForm></div>
    {selected && <div className="panel" key={selected.roomId}>
      <div className="toolbar"><h3>Book {selected.name}</h3><button className="secondary" onClick={() => setSelected(null)}>Close booking form</button></div>
      <BookingForm api={api} rooms={[selected]} roomId={selected.roomId} onSaved={onBooked} />
    </div>}
    <LoadState resource={rooms} />
    <div className="cards">{rooms.data?.map(room => <article className="panel room" key={room.roomId}>
      <div className={room.isAvailable ? 'tile free' : 'tile busy'}>{room.name}<small>{room.isAvailable ? 'free' : 'taken'}</small></div>
      <div className="text"><h3>Room {room.name}</h3><p>Floor {room.floor} · {room.capacity} seats</p></div>
      {room.isAvailable && <button className="secondary" onClick={() => setSelected(room)}>Book</button>}
    </article>)}</div>
    {rooms.data?.length === 100 && <p>Showing up to 100 rooms. Narrow your search to find a specific room.</p>}
  </section>;
}

export function Bookings({ api }) {
  const [page, setPage] = useState(1);
  const [editing, setEditing] = useState(null);
  const bookings = useData(api, `/api/bookings?page=${page}&pageSize=50`);
  const rooms = useData(api, '/api/rooms');
  return <section>
    <div className="toolbar"><h2>My bookings</h2><button className="secondary" onClick={bookings.reload}>Refresh bookings</button></div>
    <LoadState resource={bookings} />
    {editing && <div className="panel" key={editing.id}>
      <h3>Edit booking</h3><LoadState resource={rooms} />
      {rooms.data && <BookingForm api={api} rooms={rooms.data} booking={editing} onSaved={() => { setEditing(null); bookings.reload(); }} />}
      <button className="secondary" onClick={() => setEditing(null)}>Close editor</button>
    </div>}
    <div className="cards">{bookings.data?.map(booking => <article className="panel room" key={booking.id}>
      <div className="tile group">{booking.room.name}<small>{6 + booking.timeSlot * 2}:00</small></div>
      <div className="text">
        <h3>{booking.topic}</h3>
        <p><SessionTime item={booking} /></p>
        <div className="tags">
          <span className="tag">{booking.subject}</span>
          <span className={booking.allowParticipants ? 'tag open' : 'tag off'}>{booking.allowParticipants ? 'Open' : 'Private'}</span>
        </div>
      </div>
      <div className="toolbar">
        <button className="secondary" onClick={() => setEditing(booking)}>Edit</button>
        <ActionForm onSubmit={async () => {
          await api(`/api/bookings/${booking.id}`, { method: 'DELETE' });
          if (editing?.id === booking.id) setEditing(null);
          bookings.reload();
        }}><button className="danger" type="submit">Cancel</button></ActionForm>
      </div>
    </article>)}</div>
    {bookings.data && <Pager page={page} count={bookings.data.length} onChange={setPage} />}
  </section>;
}
