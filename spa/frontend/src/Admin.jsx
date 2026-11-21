import { useRef, useState } from 'react';
import { ActionForm, LoadState, useData, useReveal } from './ui.jsx';

export function Admin({ api }) {
  return <section><h2>Administration</h2><Students api={api} /><ManagedRooms api={api} /></section>;
}

function Students({ api }) {
  const students = useData(api, '/api/admin/students');
  const [activation, setActivation] = useState(null);
  const activationRef = useRef(null);
  useReveal(activationRef, activation?.activationUrl);
  return <div className="panel">
    <h3>Student accounts</h3>
    <p>Create a student account, replace a pending student's activation link, or manage existing students.</p>
    <ActionForm reset onSubmit={async values => {
      setActivation(null);
      const result = await api('/api/admin/students', { method: 'POST', body: values });
      setActivation(result);
      students.reload();
    }}>
      <label>Student email<input name="email" type="email" required maxLength={256} /></label>
      <button type="submit">Issue activation link</button>
    </ActionForm>
    {activation && <div className="activation-link" ref={activationRef}>
      <p tabIndex="-1" data-reveal-focus>Share this private {activation.reset ? 'password reset link' : 'link'} with {activation.email}. It expires after one hour.</p>
      <a href={activation.activationUrl}>{activation.activationUrl}</a>
    </div>}
    <LoadState resource={students} />
    <ul className="student-list">{students.data?.map(student => <li key={student.userId}>
      <span>{student.email} · {student.suspended ? 'Suspended' : student.activated ? 'Active' : 'Pending activation'}</span>
      <div className="toolbar">
        {student.activated && !student.suspended && <ActionForm onSubmit={async () => {
          setActivation(null);
          const result = await api(`/api/admin/students/${student.userId}/reset-link`, { method: 'POST' });
          setActivation({ ...result, reset: true });
        }}><button className="secondary" type="submit">Issue reset link</button></ActionForm>}
        {student.suspended ? <ActionForm onSubmit={async () => {
          await api(`/api/admin/students/${student.userId}/reactivate`, { method: 'POST' });
          students.reload();
        }}><button className="secondary" type="submit">Reactivate</button></ActionForm> :
          <ActionForm onSubmit={async () => {
            if (!window.confirm(`Suspend ${student.email}? They will be signed out and cannot sign in until reactivated.`)) return;
            await api(`/api/admin/students/${student.userId}/suspend`, { method: 'POST' });
            if (activation?.userId === student.userId) setActivation(null);
            students.reload();
          }}><button className="danger" type="submit">Suspend</button></ActionForm>}
      </div>
    </li>)}</ul>
  </div>;
}

function ManagedRooms({ api }) {
  const rooms = useData(api, '/api/rooms');
  const [editing, setEditing] = useState(null);
  const [formVersion, setFormVersion] = useState(0);
  const editorRef = useRef(null);
  useReveal(editorRef, editing?.roomId);
  function clearEditor() {
    setEditing(null);
    setFormVersion(value => value + 1);
  }
  return <div className="panel" ref={editorRef}>
    <h3 tabIndex="-1" data-reveal-focus>{editing ? `Edit room ${editing.name}` : 'Create a room'}</h3>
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
          if (!window.confirm(`Delete room ${room.name}? This cannot be undone.`)) return;
          await api(`/api/rooms/${room.roomId}`, { method: 'DELETE' });
          if (editing?.roomId === room.roomId) clearEditor();
          rooms.reload();
        }}><button className="danger" type="submit">Delete room</button></ActionForm>
      </div>
    </article>)}</div>
  </div>;
}
