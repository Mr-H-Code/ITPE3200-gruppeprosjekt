import assert from 'node:assert/strict';
import { afterEach, beforeEach, test } from 'node:test';
import { readSession, saveSession, readPage, savePage } from '../src/session.js';

// Give each test isolated browser-like storage; no actual token is used.
const original = Object.getOwnPropertyDescriptor(globalThis, 'sessionStorage');
let values;
beforeEach(() => {
  values = new Map();
  Object.defineProperty(globalThis, 'sessionStorage', {
    configurable: true,
    value: {
      getItem: key => values.get(key) ?? null,
      setItem: (key, value) => values.set(key, value),
      removeItem: key => values.delete(key),
    },
  });
});
afterEach(() => {
  delete globalThis.sessionStorage;
  if (original) Object.defineProperty(globalThis, 'sessionStorage', original);
});

test('a valid saved session survives another read, as it would after refresh', () => {
  const session = { token: 'test-token', expiresAtUtc: new Date(Date.now() + 60000).toISOString(), user: { email: 'test@example.test' } };
  saveSession(session);
  assert.deepEqual(readSession(), session);
});

test('logout removes the saved token', () => {
  saveSession({ token: 'test-token' });
  saveSession(null);
  assert.equal(values.size, 0);
  assert.equal(readSession(), null);
});

test('expired and invalid expiries cannot restore a session', () => {
  for (const expiresAtUtc of ['2000-01-01T00:00:00Z', 'not-a-date']) {
    saveSession({ token: 'test-token', expiresAtUtc });
    assert.equal(readSession(), null);
  }
});

test('absent and corrupted storage are treated as signed out', () => {
  assert.equal(readSession(), null);
  values.set('study-room-session', '{invalid JSON');
  assert.equal(readSession(), null);
});

test('blocked browser storage does not break in-memory login or logout', () => {
  Object.defineProperty(globalThis, 'sessionStorage', {
    configurable: true,
    get() { throw new Error('Storage is blocked'); },
  });
  assert.doesNotThrow(() => saveSession({ token: 'test-token' }));
  assert.doesNotThrow(() => saveSession(null));
  assert.equal(readPage(), 'Rooms');
  assert.doesNotThrow(() => savePage('Groups'));
  assert.equal(readSession(), null);
});
