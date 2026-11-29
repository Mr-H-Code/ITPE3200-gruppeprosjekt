import { useState } from 'react';
import { ActionForm, LoadState, useData } from './ui.jsx';

function PasswordFields() {
  return <>
    <label>Password (15–128 characters)<input name="password" type="password" autoComplete="new-password" required minLength={15} maxLength={128} /></label>
    <label>Confirm password<input name="confirmPassword" type="password" autoComplete="new-password" required minLength={15} maxLength={128} /></label>
  </>;
}

export function Login({ api, onLogin, notice }) {
  const setup = useData(api, '/api/setup');
  const [creatingAdmin, setCreatingAdmin] = useState(false);
  const [message, setMessage] = useState('');
  async function createAdmin(values) {
    await api('/api/setup', { method: 'POST', body: values });
    setCreatingAdmin(false);
    setMessage('Administrator created. Sign in with your new account.');
    setup.reload();
  }
  return <section className="panel auth-panel">
    <span className="eyebrow">WELCOME</span>
    <h2>{creatingAdmin ? 'Create the first administrator' : 'Sign in'}</h2>
    {(notice || message) && <p role="status" className="success">{notice || message}</p>}
    {creatingAdmin ? <ActionForm key="setup" onSubmit={createAdmin}>
      <label>Email<input name="email" type="email" autoComplete="username" required maxLength={256} /></label>
      <PasswordFields />
      {setup.data?.requiresKey !== false &&
        <label>Private setup key<input name="setupKey" type="password" required maxLength={256} autoComplete="off" /></label>}
      <button type="submit">Create administrator</button>
    </ActionForm> : <ActionForm key="login" onSubmit={async values => onLogin(await api('/api/auth/login', { method: 'POST', body: values }))}>
      <label>Email<input name="email" type="email" autoComplete="username" required maxLength={256} /></label>
      <label>Password<input name="password" type="password" autoComplete="current-password" required maxLength={128} /></label>
      <button type="submit">Sign in</button>
    </ActionForm>}
    <LoadState resource={setup} />
    {(setup.data?.available || creatingAdmin) && <button className="secondary" onClick={() => setCreatingAdmin(value => !value)}>
      {creatingAdmin ? 'Back to sign in' : 'Set up the first administrator'}
    </button>}
    <p className="muted">Students receive an activation link from an administrator.</p>
  </section>;
}

export function Activation({ api, activation, onDone }) {
  const validLink = activation.userId && activation.token;
  const { reset, ...credentials } = activation;
  return <section className="panel auth-panel">
    <h2>{reset ? 'Choose a new password' : 'Activate your account'}</h2>
    {validLink ? <ActionForm onSubmit={async values => {
      await api(reset ? '/api/auth/reset-password' : '/api/auth/activate', { method: 'POST', body: { ...credentials, ...values } });
      onDone();
    }}>
      <PasswordFields />
      <button type="submit">Set password</button>
    </ActionForm> : <p role="alert" className="error">This link is missing its user ID or {reset ? 'reset' : 'activation'} token.</p>}
    <a href="/">Back to sign in</a>
  </section>;
}
