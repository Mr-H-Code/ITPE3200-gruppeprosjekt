import assert from 'node:assert/strict';
import test from 'node:test';
import { query, request } from '../src/api.js';

// Replace only fetch: test the actual request helper without a running API.
test('JSON writes include the JWT, serialize fields, and preserve the method', async t => {
  t.mock.method(globalThis, 'fetch', async (path, options) => {
    assert.equal(path, '/api/bookings');
    assert.equal(options.method, 'POST');
    assert.equal(options.headers.Authorization, 'Bearer test-token');
    assert.equal(options.headers['Content-Type'], 'application/json');
    assert.deepEqual(JSON.parse(options.body), { roomId: 3, allowParticipants: true });
    return Response.json({ id: 42 });
  });
  assert.deepEqual(await request('/api/bookings', {
    token: 'test-token', method: 'POST', body: { roomId: 3, allowParticipants: true },
  }), { id: 42 });
});

test('anonymous GET does not invent a token or a request body', async t => {
  t.mock.method(globalThis, 'fetch', async (path, options) => {
    assert.equal(options.headers.Authorization, undefined);
    assert.equal(options.headers['Content-Type'], undefined);
    assert.equal(options.body, undefined);
    return Response.json({ available: false });
  });
  assert.deepEqual(await request('/api/setup'), { available: false });
});

test('204 succeeds without trying to parse an empty JSON document', async t => {
  t.mock.method(globalThis, 'fetch', async () => new Response(null, { status: 204 }));
  assert.equal(await request('/api/bookings/42', { method: 'DELETE' }), null);
});

test('ASP.NET field validation is exposed with the HTTP status', async t => {
  t.mock.method(globalThis, 'fetch', async () => Response.json({
    errors: { Email: ['Email is invalid.'], Password: ['Password is required.'] },
  }, { status: 400 }));
  await assert.rejects(request('/api/auth/login'), error =>
    error.status === 400 && error.message.includes('Email is invalid.') && error.message.includes('Password is required.'));
});

test('business conflicts preserve the server message and 409 status', async t => {
  t.mock.method(globalThis, 'fetch', async () => Response.json({ title: 'Room already booked.' }, { status: 409 }));
  await assert.rejects(request('/api/bookings'), error => error.status === 409 && error.message === 'Room already booked.');
});

test('a text proxy failure still reports its HTTP status', async t => {
  t.mock.method(globalThis, 'fetch', async () => new Response('Bad gateway', { status: 502 }));
  await assert.rejects(request('/api/rooms'), error => error.status === 502 && error.message.includes('502'));
});

test('HTML from a wrong API route is not accepted as successful JSON', async t => {
  t.mock.method(globalThis, 'fetch', async () => new Response('<html>Wrong server</html>'));
  await assert.rejects(request('/api/rooms'), /Expected API JSON/);
});

test('network failures give an actionable message', async t => {
  t.mock.method(globalThis, 'fetch', async () => { throw new TypeError('fetch failed'); });
  await assert.rejects(request('/api/rooms'), /Cannot reach the API/);
});

test('cancellation preserves AbortError and forwards the signal', async t => {
  const controller = new AbortController();
  controller.abort();
  t.mock.method(globalThis, 'fetch', async (path, options) => {
    assert.equal(options.signal, controller.signal);
    throw new DOMException('Cancelled', 'AbortError');
  });
  await assert.rejects(request('/api/rooms', { signal: controller.signal }), error => error.name === 'AbortError');
});

test('query omits blank filters, retains zero, and escapes special characters', () => {
  const values = new URLSearchParams(query({ subject: 'A & B', floor: 0, from: '' }));
  assert.equal(values.get('subject'), 'A & B');
  assert.equal(values.get('floor'), '0');
  assert.equal(values.has('from'), false);
});
