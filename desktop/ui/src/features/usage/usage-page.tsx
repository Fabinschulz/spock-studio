import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import {
  Disclosure,
  FilterChip,
  FilterChipRow,
  FilterToolbar,
  Page,
  ResourceView,
  SkeletonList
} from '@/shared/components';
import { pathTo } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import { UsageReport } from './components/usage-report';
import { DEFAULT_PERIOD, PERIODS, periodPhrase, type PeriodId } from './domain/usage-period';
import { useUsage } from './hooks/use-usage';

function formatUsageMeta(period: PeriodId, scoped: boolean, projectName: string | null): string {
  const label = PERIODS.find((option) => option.value === period)?.label ?? period;
  return scoped && projectName ? `${projectName} · ${label}` : label;
}

/** É leitura do diário de execuções: abrir esta tela nunca chama um modelo. Tokens, latência, erros e custo estimado local. */
export function UsagePage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  const [period, setPeriod] = useState<PeriodId>(DEFAULT_PERIOD);
  const [onlyProject, setOnlyProject] = useState(false);

  const scoped = onlyProject && project !== null;
  const usage = useUsage(client, { period, projectId: scoped ? project.projectId : null });

  return (
    <Page
      width="wide"
      title="Gestão de uso"
      meta={`Gestão · ${formatUsageMeta(period, scoped, project?.displayName ?? null)}`}
      description={
        scoped
          ? `${project.displayName} · tokens dos modelos de IA ${periodPhrase(period)}.`
          : `Tokens dos modelos de IA, por projeto e por modelo, ${periodPhrase(period)}.`
      }
      details={
        <Disclosure summary="O que entra neste relatório">
          <p>
            Conta o que o diário de execuções registrou. Não entram o entendimento do pedido no Centro, o desenho de
            infraestrutura com IA e a revisão de código.
          </p>
          <p>
            A medida principal é em tokens; latência e erros vêm do diário. O valor em dólares, quando aparece, é
            estimativa local, não a fatura do provedor. O limite fica em{' '}
            <Button type="button" variant="text" size="small" href={pathTo('connectionsModels')}>
              Modelos de IA
            </Button>
            .
          </p>
        </Disclosure>
      }
    >
      <FilterToolbar>
        <FilterChipRow aria-label="Filtrar por período">
          {PERIODS.map((option) => (
            <FilterChip
              key={option.value}
              label={option.label}
              selected={period === option.value}
              onClick={() => setPeriod(option.value)}
            />
          ))}
        </FilterChipRow>
        {project ? (
          <FilterChipRow aria-label="Filtrar por projeto">
            <FilterChip label="Todos os projetos" selected={!onlyProject} onClick={() => setOnlyProject(false)} />
            <FilterChip
              label={`Só ${project.displayName}`}
              selected={onlyProject}
              onClick={() => setOnlyProject(true)}
            />
          </FilterChipRow>
        ) : null}
      </FilterToolbar>

      <ResourceView
        resource={usage}
        loading="Lendo o uso de modelos…"
        fallbackError="Não foi possível ler o uso de modelos."
        skeleton={<SkeletonList label="Lendo o uso de modelos…" metrics={4} rows={6} />}
      >
        {(value) => <UsageReport usage={value} />}
      </ResourceView>
    </Page>
  );
}
