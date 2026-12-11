export interface SalonService { code: string; name: string; durationMinutes: number; price: number }
export interface Slot { staffId: number; staffName: string; startUtc: string; endUtc: string }
export interface BookRequest { serviceCode: string; staffId: number; startUtc: string; guestName: string; guestPhone: string }

const BASE = import.meta.env.VITE_API_URL ?? 'http://localhost:5090';

export class ApiError extends Error {
  constructor(public status: number, message: string) { super(message); }
}

async function json<T>(res: Response): Promise<T> {
  if (!res.ok) {
    const body = await res.json().catch(() => ({}));
    throw new ApiError(res.status, body.detail ?? `Request failed (${res.status})`);
  }
  return res.json() as Promise<T>;
}

export const api = {
  services: () => fetch(`${BASE}/api/services`).then(r => json<SalonService[]>(r)),
  availability: (serviceCode: string, date: string) =>
    fetch(`${BASE}/api/availability?serviceCode=${encodeURIComponent(serviceCode)}&date=${date}`).then(r => json<Slot[]>(r)),
  book: (req: BookRequest, idempotencyKey: string) =>
    fetch(`${BASE}/api/appointments`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'Idempotency-Key': idempotencyKey },
      body: JSON.stringify(req),
    }).then(r => json<{ id: number }>(r)),
};

/** Groups slots by start time so the UI shows one button per time with the free stylists. */
export function groupByTime(slots: Slot[]): Map<string, Slot[]> {
  const map = new Map<string, Slot[]>();
  for (const s of slots) map.set(s.startUtc, [...(map.get(s.startUtc) ?? []), s]);
  return map;
}

export const formatTime = (iso: string) =>
  new Date(iso).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit', timeZone: 'UTC' });
