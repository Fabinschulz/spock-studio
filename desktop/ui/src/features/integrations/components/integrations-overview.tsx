import { MetricGrid, MetricItem } from '@/shared/components';
import type { Connection } from '@/shared/schema';
import { AppsAddIcon, CheckCircleIcon, PlugIcon, SeverityErrorIcon, SeverityWarningIcon } from '@mariliz/ui-kit';

import { summarizeConnections } from '../domain/catalog-view';

/** A saúde das integrações numa olhada: só números que o motor já devolve, sem faixa inventada. */
export function IntegrationsOverview({
  connections,
  availableCount
}: {
  connections: readonly Connection[];
  /** Quantos serviços o Spock sabe conectar e ainda não estão conectados. */
  availableCount: number;
}) {
  const { active, failing, withoutCredential, withoutLink } = summarizeConnections(connections);
  const pending = withoutCredential + withoutLink;

  return (
    <MetricGrid aria-label="Resumo das integrações" density="compact">
      <MetricItem
        label="Conexões ativas"
        icon={<PlugIcon sx={{ fontSize: 18 }} />}
        iconTone={active > 0 ? 'success' : 'neutral'}
        value={connections.length === 0 ? '0' : `${active}/${connections.length}`}
        hint={
          connections.length === 0 ? 'Nenhum serviço conectado ainda' : 'Aceitas pelo provedor na última conferência'
        }
      />
      <MetricItem
        label="Serviços disponíveis"
        icon={<AppsAddIcon sx={{ fontSize: 18 }} />}
        value={availableCount}
        hint={availableCount === 0 ? 'Todos já estão conectados' : 'Prontos para conectar'}
      />
      <MetricItem
        label="Com problemas"
        icon={failing === 0 ? <CheckCircleIcon sx={{ fontSize: 18 }} /> : <SeverityErrorIcon sx={{ fontSize: 18 }} />}
        tone={failing === 0 ? 'neutral' : 'danger'}
        iconTone={failing === 0 ? 'success' : 'danger'}
        value={failing}
        hint={failing === 0 ? 'Nenhuma falha de conexão' : 'O provedor recusou a credencial'}
      />
      <MetricItem
        label="Pendências"
        icon={<SeverityWarningIcon sx={{ fontSize: 18 }} />}
        tone={pending === 0 ? 'neutral' : 'warning'}
        iconTone={pending === 0 ? 'neutral' : 'warning'}
        value={pending}
        hint={pendingHint(withoutCredential, withoutLink)}
      />
    </MetricGrid>
  );
}

function pendingHint(withoutCredential: number, withoutLink: number): string {
  const parts = [
    withoutCredential > 0 ? `${withoutCredential} sem credencial` : null,
    withoutLink > 0 ? `${withoutLink} sem vínculo com projeto` : null
  ].filter((part): part is string => part !== null);
  return parts.length === 0 ? 'Nada a configurar' : parts.join(' · ');
}
