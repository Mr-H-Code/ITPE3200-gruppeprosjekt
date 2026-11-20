import { useEffect, useState } from 'react';

export function useReveal(ref, trigger) {
  useEffect(() => {
    if (!trigger) return;
    const frame = requestAnimationFrame(() => {
      const target = ref.current;
      if (!target) return;
      const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
      target.scrollIntoView({ behavior: reduceMotion ? 'auto' : 'smooth', block: 'start' });
      target.querySelector('[data-reveal-focus]')?.focus({ preventScroll: true });
    });
    return () => cancelAnimationFrame(frame);
  }, [ref, trigger]);
}

// GET data again when the URL, login token, or refresh counter changes.
export function useData(api, path) {
  const [data, setData] = useState(null);
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(false);
  const [version, setVersion] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    setData(null);
    setError('');
    setLoading(false);
    if (!path) return;
    setLoading(true);
    api(path, { signal: controller.signal, cache: 'no-store' })
      .then(value => {
        if (!controller.signal.aborted) setData(value);
      })
      .catch(error => {
        if (!controller.signal.aborted && error.name !== 'AbortError') setError(error.message);
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [api, path, version]);
  return { data, error, loading, reload: () => setVersion(value => value + 1) };
}

export function LoadState({ resource }) {
  if (resource.loading) return <p role="status">Loading…</p>;
  if (resource.error) return <p role="alert" className="error">{resource.error} <button onClick={resource.reload}>Retry</button></p>;
  if (Array.isArray(resource.data) && resource.data.length === 0) return <p>No results found.</p>;
  return null;
}

// All forms share submission, duplicate-click prevention, and error feedback.
export function ActionForm({ onSubmit, children, success = '', reset = false }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [done, setDone] = useState(false);
  async function submit(event) {
    event.preventDefault();
    const form = event.currentTarget;
    const values = Object.fromEntries(new FormData(form));
    setBusy(true);
    setError('');
    setDone(false);
    try {
      await onSubmit(values);
      if (reset) form.reset();
      setDone(true);
    } catch (error) {
      setError(error.message);
    } finally {
      setBusy(false);
    }
  }
  return <form onSubmit={submit}>
    <fieldset disabled={busy} aria-busy={busy}>{children}</fieldset>
    {busy && <p role="status">Working…</p>}
    {error && <p role="alert" className="error">{error}</p>}
    {done && success && <p role="status" className="success">{success}</p>}
  </form>;
}

export function Slots({ optional = false, value = 1 }) {
  return <select name="timeSlot" defaultValue={optional ? '' : value}>
    {optional && <option value="">Any time</option>}
    {[8, 10, 12, 14, 16].map((hour, index) =>
      <option key={hour} value={index + 1}>{hour}:00–{hour + 2}:00</option>)}
  </select>;
}

export function Pager({ page, count, onChange }) {
  return <div className="toolbar" aria-label="Pagination">
    <button disabled={page === 1} onClick={() => onChange(page - 1)}>Previous</button>
    <span>Page {page}</span>
    <button disabled={count !== 50} onClick={() => onChange(page + 1)}>Next</button>
  </div>;
}

export function SessionTime({ item }) {
  const hour = 6 + item.timeSlot * 2;
  return <span>{item.date} · {hour}:00–{hour + 2}:00 · {item.timeZone}</span>;
}
