import { CatalogCard, StatusChip } from '@/shared/components';
import { Button, CloudIcon, CpuIcon, PlugIcon } from '@mariliz/ui-kit';

import { KIND_LABEL, type HubEntry, type HubKind } from '../domain/hub-entry';
import styles from '../connections-hub-page.module.scss';

interface HubCardProps {
  entry: HubEntry;
  selected: boolean;
  detailId: string;
  buttonRef: (element: HTMLElement | null) => void;
  onSelect: () => void;
}

const KIND_ICON: Record<HubKind, typeof PlugIcon> = {
  service: PlugIcon,
  cloud: CloudIcon,
  model: CpuIcon
};

export function HubCard({ entry, selected, detailId, buttonRef, onSelect }: HubCardProps) {
  const KindIcon = KIND_ICON[entry.kind];

  return (
    <CatalogCard
      icon={<KindIcon sx={{ fontSize: 18 }} />}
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
