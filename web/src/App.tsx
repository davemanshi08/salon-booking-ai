import { FormEvent, useEffect, useMemo, useState } from 'react';
import { api, ApiError, formatTime, groupByTime, SalonService, Slot } from './api';

const today = () => new Date().toISOString().slice(0, 10);

export default function App() {
  const [services, setServices] = useState<SalonService[]>([]);
  const [service, setService] = useState('');
  const [date, setDate] = useState(today());
  const [slots, setSlots] = useState<Slot[]>([]);
  const [chosen, setChosen] = useState<Slot | null>(null);
  const [message, setMessage] = useState<{ kind: 'ok' | 'error'; text: string } | null>(null);
  const [loading, setLoading] = useState(false);
  // One key per booking attempt: double-clicks and network retries can't create two appointments.
  const [attemptKey, setAttemptKey] = useState(() => crypto.randomUUID());

  useEffect(() => {
    api.services().then(s => { setServices(s); setService(s[0]?.code ?? ''); })
      .catch(() => setMessage({ kind: 'error', text: 'Could not load services.' }));
  }, []);

  useEffect(() => {
    if (!service) return;
    let cancelled = false;
    setLoading(true);
    setChosen(null);
    api.availability(service, date)
      .then(s => { if (!cancelled) setSlots(s); })
      .catch(() => { if (!cancelled) setMessage({ kind: 'error', text: 'Could not load availability.' }); })
      .finally(() => { if (!cancelled) setLoading(false); });
    return () => { cancelled = true; };
  }, [service, date]);

  const byTime = useMemo(() => groupByTime(slots), [slots]);
  const selected = services.find(s => s.code === service);

  async function book(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    if (!chosen) return;
    const form = new FormData(e.currentTarget);
    try {
      const appt = await api.book({
        serviceCode: service, staffId: chosen.staffId, startUtc: chosen.startUtc,
        guestName: String(form.get('name')), guestPhone: String(form.get('phone')),
      }, attemptKey);
      setMessage({ kind: 'ok', text: `Booked #${appt.id} with ${chosen.staffName} at ${formatTime(chosen.startUtc)}.` });
      setSlots(prev => prev.filter(s => !(s.staffId === chosen.staffId && s.startUtc === chosen.startUtc)));
      setChosen(null);
      setAttemptKey(crypto.randomUUID());
    } catch (err) {
      const text = err instanceof ApiError && err.status === 409 ? 'Someone just took that slot — pick another.' : (err as Error).message;
      setMessage({ kind: 'error', text });
    }
  }

  return (
    <main>
      <h1>Book an appointment</h1>
      <div className="controls">
        <label>Service
          <select value={service} onChange={e => setService(e.target.value)}>
            {services.map(s => <option key={s.code} value={s.code}>{s.name} · {s.durationMinutes} min · ₹{s.price}</option>)}
          </select>
        </label>
        <label>Date <input type="date" value={date} min={today()} onChange={e => setDate(e.target.value)} /></label>
      </div>

      {message && <p role={message.kind === 'error' ? 'alert' : 'status'} className={message.kind}>{message.text}</p>}
      {loading ? <p>Loading slots…</p> : byTime.size === 0 ? <p>No slots for {selected?.name ?? 'this service'} on this day.</p> : (
        <ul className="slots" aria-label="Available times">
          {[...byTime].map(([start, free]) => (
            <li key={start}>
              <span>{formatTime(start)}</span>
              {free.map(s => (
                <button key={s.staffId} type="button" aria-pressed={chosen === s} onClick={() => setChosen(s)}>{s.staffName}</button>
              ))}
            </li>
          ))}
        </ul>
      )}

      {chosen && (
        <form onSubmit={book} className="confirm">
          <p>{selected?.name} with <strong>{chosen.staffName}</strong> at <strong>{formatTime(chosen.startUtc)}</strong></p>
          <input name="name" placeholder="Your name" required maxLength={80} />
          <input name="phone" placeholder="Phone" required pattern="\+?[0-9 \-]{10,18}" />
          <button type="submit">Confirm booking</button>
        </form>
      )}
    </main>
  );
}
