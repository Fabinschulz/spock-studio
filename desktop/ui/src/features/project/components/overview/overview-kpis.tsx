import { AppIcon, MetricGrid, MetricItem } from '@/shared/components';
import type { Discovery, RunSummary } from '@/shared/schema';
import { runStateLabel } from '@/shared/utils';
import { useState } from 'react';

import { capabilityTotals, gitMetric, stackMetric } from '../../domain/overview-summary';
import { RUN_WINDOW_DAYS, countByState, runsInWindow } from '../../domain/run-mix';
import { runStateTone } from '../../domain/run-labels';
import type { ProjectTab } from '../../domain/project-tabs';
import { ProportionBar } from './proportion-bar';
import styles from './overview-kpis.module.scss';

interface OverviewKpisProps {
  discovery: Discovery;
  runs: readonly RunSummary[];
  onOpenTab: (tab: ProjectTab) => void;
}

/**
 * Quatro números do estado do projeto. Os dois que têm uma aba própria abrem essa aba ao clicar; Git e Stack só informam. As
 * barras mostram a proporção que o número ao lado já diz em texto.
 */
export function OverviewKpis({ discovery, runs, onOpenTab }: OverviewKpisProps) {
  // O relógio é lido uma vez: a janela de 30 dias não anda enquanto a pessoa olha a tela.
  const [now] = useState(() => Date.now());
  const git = gitMetric(discovery.git);
  const stack = stackMetric(discovery.stacks);
  const { managed, total } = capabilityTotals(discovery);
  const recent = runsInWindow(runs, now);
  const states = countByState(recent);

  return (
    <MetricGrid aria-label="Resumo rápido" density="compact">
      <MetricItem
        label="Capacidades gerenciadas"
        icon={<AppIcon name="catalog" size="inherit" />}
        iconTone="info"
        value={total === 0 ? 'Nenhuma' : `${managed} de ${total}`}
        hint={
          total === 0 ? (
            'Nada encontrado nos seis tipos'
          ) : (
            <span className={styles.hint}>
              <ProportionBar segments={[{ key: 'managed', value: managed, tone: 'success' }]} total={total} />
              <span>{managed === total ? 'Todas gerenciadas pelo Spock' : `${total - managed} não gerenciadas`}</span>
            </span>
          )
        }
        onSelect={() => onOpenTab('capabilities')}
        actionLabel={`Capacidades gerenciadas: ${total === 0 ? 'nenhuma' : `${managed} de ${total}`}. Abrir a aba Capacidades`}
      />
      <MetricItem
        label="Execuções"
        icon={<AppIcon name="run" size="inherit" />}
        iconTone={recent.length > 0 ? 'success' : 'info'}
        value={recent.length}
        hint={
          recent.length === 0 ? (
            `Nenhuma nos últimos ${RUN_WINDOW_DAYS} dias`
          ) : (
            <span className={styles.hint}>
              <ProportionBar
                segments={states.map(({ state, count }) => ({ key: state, value: count, tone: runStateTone(state) }))}
              />
              <span>
                Últimos {RUN_WINDOW_DAYS} dias ·{' '}
                {states.map(({ state, count }) => `${runStateLabel(state)}: ${count}`).join(' · ')}
              </span>
            </span>
          )
        }
        onSelect={() => onOpenTab('runs')}
        actionLabel={`Execuções: ${recent.length} nos últimos ${RUN_WINDOW_DAYS} dias. Abrir a aba Execuções`}
      />
      <MetricItem
        label="Git"
        icon={<AppIcon name="branch" size="inherit" />}
        value={git.value}
        hint={git.hint}
        tone={git.warn ? 'warning' : 'neutral'}
        iconTone={git.warn ? 'warning' : 'info'}
      />
      <MetricItem
        label="Stack"
        icon={<AppIcon name="code" size="inherit" />}
        iconTone="info"
        value={stack.value}
        hint={stack.hint}
      />
    </MetricGrid>
  );
}
