import { CatalogCard, Glyph, StatusChip, type GlyphName } from '@/shared/components';
import { Button } from '@mariliz/ui-kit';

import { KIND_LABEL, type HubEntry, type HubKind } from '../domain/hub-entry';
import styles from '../connections-hub-page.module.scss';

interface HubCardProps {
  entry: HubEntry;
  selected: boolean;
  detailId: string;
  buttonRef: (element: HTMLElement | null) => void;
  onSelect: () => void;
}

const KIND_GLYPH: Record<HubKind, GlyphName> = {
  service: 'plug',
  cloud: 'layers',
  model: 'cpu'
};

export function HubCard({ entry, selected, detailId, buttonRef, onSelect }: HubCardProps) {
  return (
    <CatalogCard
      icon={<Glyph name={KIND_GLYPH[entry.kind]} size={18} />}
      title={entry.name}
      description={`${KIND_LABEL[entry.kind]} · ${entry.detail}`}
      badge={<StatusChip tone={entry.tone}>{entry.statusLabel}</StatusChip>}
      selected={selected}
      buttonRef={buttonRef}
      onSelect={onSelect}
      selectLabel={entry.name}
      aria-expanded={selected}
      aria-controls={selected ? detailId : undefined}
      action={
        <Button variant="outlined" color="inherit" size="small" href={entry.manageTo}>
          {entry.health === 'available' ? 'Conectar' : 'Gerenciar'}
        </Button>
      }
    >
      {entry.failure ? <span className={styles.cardError}>{entry.failure.message}</span> : null}
    </CatalogCard>
  );
}
