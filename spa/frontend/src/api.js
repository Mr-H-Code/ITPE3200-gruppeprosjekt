// Keep HTTP details in one place instead of repeating them in every screen.
export async function request(path, { token, body, ...options } = {}) {
  const headers = { Accept: 'application/json' };
  if (token) headers.Authorization = `Bearer ${token}`;
  if (body !== undefined) headers['Content-Type'] = 'application/json';

  let response;
  try {
    response = await fetch(path, {
      ...options,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
    });
  } catch (error) {
    if (error.name === 'AbortError') throw error;
    throw new Error('Cannot reach the API. Check that the backend and frontend are running.');
  }

  const text = await response.text();
  let data = null;
  try {
    data = text ? JSON.parse(text) : null;
  } catch {
    // A failed development proxy can return plain text instead of API JSON.
    if (response.ok && text) throw new Error('Expected API JSON. Use npm run dev and check API_PROXY_TARGET.');
  }

  if (!response.ok) {
    const validation = Object.values(data?.errors || {}).flat().join(' ');
    const error = new Error(validation || data?.detail || data?.title || `API request failed (${response.status}).`);
    error.status = response.status;
    throw error;
  }
  return data; // Successful DELETE/activation requests have no JSON body.
}

// Empty filters must be omitted, rather than sent as invalid dates/numbers.
export function query(values) {
  const entries = Object.entries(values).filter(([, value]) => value !== '');
  return new URLSearchParams(entries).toString();
}
