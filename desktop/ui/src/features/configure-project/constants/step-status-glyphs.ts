import type { StatusGlyphState } from '@/shared/components/ui';

export const stepStatusGlyphs: Record<string, StatusGlyphState> = {
  pending: 'pending',
  running: 'running',
  completed: 'done',
  failed: 'failed'
};
