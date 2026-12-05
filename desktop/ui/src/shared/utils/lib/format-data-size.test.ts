import { describe, expect, it } from 'vitest';

import { formatDataSize } from './format-data-size';

describe('formatDataSize', () => {
  it.each([
    [0, '0 B'],
    [900, '900 B'],
    [1536, '1,5 KB'],
    [8 * 1024 * 1024, '8 MB'],
    [3.25 * 1024 ** 3, '3,3 GB'],
    [-5, '0 B']
  ])('%d bytes viram %s', (bytes, expected) => {
    expect(formatDataSize(bytes)).toBe(expected);
  });
});
