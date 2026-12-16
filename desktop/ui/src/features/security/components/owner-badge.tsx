import { AppIcon, StatusBadge } from '@/shared/components';

import { OWNER_LABEL, type FindingOwner } from '../domain/finding-view';

/** Quem resolve, com ícone: o robô para o que o Spock corrige, a pessoa para o que fica com ela. */
export function OwnerBadge({ owner, variant = 'label' }: { owner: FindingOwner; variant?: 'chip' | 'label' }) {
  return (
    <StatusBadge
      tone={owner === 'spock' ? 'info' : 'neutral'}
      icon={owner === 'spock' ? <AppIcon name="agent" size="inherit" /> : <AppIcon name="person" size="inherit" />}
      variant={variant}
    >
      {OWNER_LABEL[owner]}
    </StatusBadge>
  );
}
