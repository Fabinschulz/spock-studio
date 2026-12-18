import { AppIcon, type AppIconName, CatalogCard, ProviderLogo, StatusChip } from '@/shared/components';
import { Button } from '@mariliz/ui-kit';
import { useNavigate } from 'react-router';

import { KIND_LABEL, type HubEntry, type HubKind } from '../domain/hub-entry';
import styles from '../connections-hub-page.module.scss';

interface HubCardProps {
  entry: HubEntry;
  selected: boolean;
  detailId: string;
  buttonRef: (element: HTMLElement | null) => void;
  onSelect: () => void;
}

const KIND_ICON: Record<HubKind, AppIconName> = {
  service: 'service',
  cloud: 'cloud',
  model: 'model'
};

export function HubCard({ entry, selected, detailId, buttonRef, onSelect }: HubCardProps) {
  const kindIcon = KIND_ICON[entry.kind];
  const available = entry.health === 'available';
  const navigate = useNavigate();
  // Serviço e nuvem têm formulário no destino: o clique já leva a ele. Modelos de IA listam os provedores na própria tela.
  const opensForm = available && entry.kind !== 'model';

  return (
    <CatalogCard
      icon={<ProviderLogo provider={entry.provider} fallback={<AppIcon name={kindIcon} />} />}
      title={entry.name}
      description={`${KIND_LABEL[entry.kind]} · ${entry.detail}`}
      badge={<StatusChip tone={entry.tone}>{entry.statusLabel}</StatusChip>}
      selected={selected}
      buttonRef={buttonRef}
      onSelect={onSelect}
      aria-expanded={selected}
      aria-controls={selected ? detailId : undefined}
      action={
        // Conectar é o que falta fazer; Gerenciar é só um atalho e não precisa de fundo.
        opensForm ? (
          <Button
            type="button"
            variant="outlined"
            color="inherit"
            size="small"
            aria-label={`Conectar ${entry.name}`}
            onClick={() => void navigate(`${entry.manageTo}?conectar=${encodeURIComponent(entry.provider)}`)}
          >
            Conectar
          </Button>
        ) : (
          <Button variant={available ? 'outlined' : 'text'} color="inherit" size="small" href={entry.manageTo}>
            {available ? 'Conectar' : 'Gerenciar'}
          </Button>
        )
      }
    >
      {entry.failure ? <span className={styles.cardError}>{entry.failure.message}</span> : null}
    </CatalogCard>
  );
}
