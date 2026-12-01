import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { Page, ResourceView } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import { SelectField } from '@mariliz/ui-kit';
import { useState } from 'react';
import { Link } from 'react-router';

import { UsageReport } from './components/usage-report';
import { DEFAULT_PERIOD, PERIODS, periodPhrase, type PeriodId } from './domain/usage-period';
import { useUsage } from './hooks/use-usage';
import styles from './usage-page.module.scss';

const FILTER_SX = { minWidth: '12rem' };

/** É leitura do diário de execuções: abrir esta tela nunca chama um modelo. Só tokens, sem valor em dinheiro. */
export function UsagePage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  const [period, setPeriod] = useState<PeriodId>(DEFAULT_PERIOD);
  const [onlyProject, setOnlyProject] = useState(false);

  const scoped = onlyProject && project !== null;
  const usage = useUsage(client, { period, projectId: scoped ? project.projectId : null });

  return (
    <Page
      width="wide"
      title="Uso de modelos"
      description={
        scoped
          ? `${project.displayName} · tokens consumidos pelos modelos de IA ${periodPhrase(period)}.`
          : `Tokens consumidos pelos modelos de IA, por projeto e por modelo, ${periodPhrase(period)}.`
      }
    >
      <div className={styles.filters} role="group" aria-label="Filtros">
        <SelectField
          label="Período"
          size="small"
          fullWidth={false}
          sx={FILTER_SX}
          value={period}
          onChange={(event) => setPeriod(event.target.value as PeriodId)}
          options={[...PERIODS]}
        />
        {project ? (
          <SelectField
            label="Projeto"
            size="small"
            fullWidth={false}
            sx={FILTER_SX}
            value={onlyProject ? 'one' : 'all'}
            onChange={(event) => setOnlyProject(event.target.value === 'one')}
            options={[
              { label: 'Todos os projetos', value: 'all' },
              { label: `Só ${project.displayName}`, value: 'one' }
            ]}
          />
        ) : null}
      </div>

      <ResourceView
        resource={usage}
        loading="Lendo o uso de modelos…"
        fallbackError="Não foi possível ler o uso de modelos."
      >
        {(value) => <UsageReport usage={value} />}
      </ResourceView>

      <div className={styles.notes}>
        <p>
          Conta o que o diário de execuções registrou. Não entram o entendimento do pedido no Início, o desenho de
          infraestrutura com IA e a revisão de código.
        </p>
        <p>
          A medida é em tokens: o Spock Studio não tem o preço dos modelos e não calcula valor em dinheiro. O limite de
          tokens de cada execução fica em <Link to={pathTo('connectionsModels')}>Conexões › Modelos de IA</Link>.
        </p>
      </div>
    </Page>
  );
}
