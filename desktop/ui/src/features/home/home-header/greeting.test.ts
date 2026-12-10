import { describe, expect, it } from 'vitest';

import { greetingFor } from './greeting';

const at = (hour: number) => new Date(2026, 10, 29, hour, 30);

describe('greetingFor', () => {
  it.each([
    [5, 'Bom dia'],
    [11, 'Bom dia'],
    [12, 'Boa tarde'],
    [17, 'Boa tarde'],
    [18, 'Boa noite'],
    [23, 'Boa noite'],
    [3, 'Boa noite']
  ])('às %ih diz "%s"', (hour, expected) => {
    expect(greetingFor(at(hour))).toBe(expected);
  });
});
