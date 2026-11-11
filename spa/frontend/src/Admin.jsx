import { useState } from 'react';
import { ActionForm, LoadState, useData } from './ui.jsx';

export function Admin({ api }) {
  return <section><h2>Administration</h2><Students api={api} /><ManagedRooms api={api} /></section>;
}

function Students({ api }) {
  const students = useData(api, '/api/admin/students');
  const [activation, setActivation] = useState(null);
  return <div className="panel">
    <h3>Student accounts</h3>
    <p>Create a student account or replace a pending student's activation link.</p>
    <ActionForm reset onSubmit={async values => {
      setActivation(null);
      const result = await api('/api/admin/students', { method: 'POST', body: values });
      setActivation(result);
      students.reload();
    }}>
      <label>Student email<input name="email" type="email" required maxLength={256} /></label>
      <button type="submit">Issue activation link</button>
    </ActionForm>
    {activation && <div className="activation-link">
      <p>Share this private link with {activation.email}. It expires after one hour.</p>
      <a href={activation.activationUrl}>{activation.activationUrl}</a>
    </div>}
    <LoadState resource={students} />
    <ul className="student-list">{students.data?.map(student => <li key={student.userId}>
      <span className={student.suspended ? 'tag full' : student.activated ? 'tag open' : 'tag'}>{student.suspended ? 'Suspended' : student.activated ? 'Active' : 'Pending'}</span> {student.email}
    </li>)}</ul>
  </div>;
}

function ManagedRooms({ api }) {
  const rooms = useData(api, '/api/rooms');
  const [editing, setEditing] = useState(null);
  const [formVersion, setFormVersion] = useState(0);
  function clearEditor() {
    setEditing(null);
    setFormVersion(value => value + 1);
  }
  return <div className="panel">
    <h3>{editing ? `Edit room ${editing.name}` : 'Create a room'}</h3>
    <ActionForm key={`${editing?.roomId || 'new'}-${formVersion}`} onSubmit={async values => {
      const body = { ...values, floor: Number(values.floor), capacity: Number(values.capacity), isAvailable: values.isAvailable === 'on' };
      await api(editing ? `/api/rooms/${editing.roomId}` : '/api/rooms', { method: editing ? 'PUT' : 'POST', body });
      clearEditor();
      rooms.reload();
    }}>
      <div className="form-grid">
        <label>Name<input name="name" required maxLength={100} defaultValue={editing?.name || ''} /></label>
        <label>Floor<input name="floor" type="number" required min="0" max="100" defaultValue={editing?.floor ?? 0} /></label>
        <label>Capacity<input name="capacity" type="number" required min="1" max="1000" defaultValue={editing?.capacity || 2} /></label>
      </div>
      <label className="checkbox"><input name="isAvailable" type="checkbox" defaultChecked={editing ? editing.isAvailable : true} /> Enabled for booking</label>
      <div className="toolbar"><button type="submit">{editing ? 'Save room' : 'Create room'}</button>
        {editing && <button type="button" className="secondary" onClick={clearEditor}>Close room editor</button>}
      </div>
    </ActionForm>
    <LoadState resource={rooms} />
    <div className="room-list">{rooms.data?.map(room => <article key={room.roomId}>
      <p><strong>{room.name}</strong> · ID {room.roomId} · Floor {room.floor} · {room.capacity} seats · {room.isAvailable ? 'Enabled' : 'Disabled'}</p>
      <div className="toolbar"><button className="secondary" onClick={() => setEditing(room)}>Edit room</button>
        <ActionForm onSubmit={async () => {
          await api(`/api/rooms/${room.roomId}`, { method: 'DELETE' });
          if (editing?.roomId === room.roomId) clearEditor();
          rooms.reload();
        }}><button className="danger" type="submit">Delete room</button></ActionForm>
      </div>
    </article>)}</div>
  </div>;
}
