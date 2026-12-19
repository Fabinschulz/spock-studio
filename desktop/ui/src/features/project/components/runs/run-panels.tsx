import { AppIcon, EmptyPanel, PageSection } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import type { RunSummary } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';

import { newestRuns } from '../../domain/run-mix';
import { RunRows } from './run-rows';

/** Na Central de execuções, só as deste projeto: o parâmetro é o `projeto=1` que a lista de lá lê do endereço. */
const CENTRAL_FOR_PROJECT = `${pathTo('runs')}?projeto=1`;
const RECENT = 5;
const TAB_LIMIT = 20;

function NoRuns() {
  return (
    <EmptyPanel
      compact
      icon={<AppIcon name="run" size="lg" />}
      title="Nenhuma execução ainda"
      actions={
        <Button type="button" variant="contained" href={pathTo('engineeringRequest')}>
          Iniciar um pedido
        </Button>
      }
    >
      Peça uma mudança ou configure o projeto: o acompanhamento aparece aqui.
    </EmptyPanel>
  );
}

/** As cinco mais novas, na visão geral; "Ver todas" abre a aba com a lista do projeto. */
export function RecentRunsPanel({ runs, onSeeAll }: { runs: readonly RunSummary[]; onSeeAll: () => void }) {
  return (
    <PageSection
      variant="panel"
      title="Execuções recentes"
      action={
        runs.length > RECENT ? (
          <Button type="button" variant="text" onClick={onSeeAll}>
            Ver todas
          </Button>
        ) : undefined
      }
    >
      {runs.length === 0 ? <NoRuns /> : <RunRows runs={newestRuns(runs, RECENT)} label="Execuções recentes" />}
    </PageSection>
  );
}

/**
 * A lista do projeto, das mais novas para as mais antigas, com teto: a Central de execuções é quem filtra, ordena e agrupa
 * o histórico inteiro.
 */
export function ProjectRunsPanel({ runs }: { runs: readonly RunSummary[] }) {
  const shown = newestRuns(runs, TAB_LIMIT);
  return (
    <PageSection
      variant="panel"
      title="Execuções deste projeto"
      description={
        runs.length > shown.length
          ? `As ${shown.length} mais recentes de ${runs.length}. A Central de execuções traz o histórico inteiro, com filtros.`
          : 'Pedidos e configurações deste projeto.'
      }
      action={
        <Button type="button" variant="outlined" href={CENTRAL_FOR_PROJECT}>
          Ver todas as execuções
        </Button>
      }
    >
      {runs.length === 0 ? <NoRuns /> : <RunRows runs={shown} label="Execuções do projeto" />}
    </PageSection>
  );
}
