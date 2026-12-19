import type { RunFeedItem } from '../../domain/run';

export interface ActivitySectionProps {
  feed: readonly RunFeedItem[];
  startedAt: number;
}
