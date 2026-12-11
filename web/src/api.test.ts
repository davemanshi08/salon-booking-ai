import { describe, expect, it } from 'vitest';
import { groupByTime, Slot } from './api';

const slot = (staffId: number, start: string): Slot =>
  ({ staffId, staffName: `S${staffId}`, startUtc: start, endUtc: start });

describe('groupByTime', () => {
  it('groups stylists under the same start time, keeping order', () => {
    const map = groupByTime([slot(1, '09:00'), slot(2, '09:00'), slot(1, '09:15')]);
    expect([...map.keys()]).toEqual(['09:00', '09:15']);
    expect(map.get('09:00')!.map(s => s.staffId)).toEqual([1, 2]);
  });

  it('returns an empty map for no slots', () => {
    expect(groupByTime([]).size).toBe(0);
  });
});
