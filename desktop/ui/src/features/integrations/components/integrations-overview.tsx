import { MetricGrid, MetricItem } from '@/shared/components';
import type { SelectedProject } from '@/features/project-selection';
import type { Connection } from '@/shared/schema';

import { needsAttention } from '../domain/catalog-view';

/** A saúde das integrações numa olhada: só números que o motor já devolve, sem faixa inventada. */
export function IntegrationsOverview({
  project,
  connections,
  catalogSize
}: {
  project: SelectedProject | null;
  connections: readonly Connection[];
  /** Quantos serviços o Spock sabe conectar. */
  catalogSize: number;
}) {
  const active = connections.filter((connection) => connection.status === 'connected').length;
  const attention = connections.filter(needsAttention);
  const withError = attention.some((connection) => connection.status === 'error');
  const links = connections.reduce((sum, connection) => sum + connection.projects, 0);

  return (
    <MetricGrid aria-label="Resumo das integrações">
      <MetricItem label="Projeto" value={project?.displayName ?? 'Nenhum'} hint={project?.displayPath} />
      <MetricItem
        label="Conexões ativas"
        value={`${active}/${connections.length}`}
        hint={`${catalogSize} ${catalogSize === 1 ? 'serviço disponível' : 'serviços disponíveis'} para conectar`}
      />
      <MetricItem
        label="Vínculos"
        value={links}
        hint={links === 0 ? 'Nenhum projeto lê dados ainda' : 'Recortes que projetos podem ler'}
      />
      <MetricItem
        label="Atenção"
        value={attention.length}
        tone={attention.length === 0 ? 'neutral' : withError ? 'danger' : 'warning'}
        hint={attention.length === 0 ? 'Nenhuma pendência' : 'Com erro ou sem credencial'}
      />
    </MetricGrid>
  );
}
