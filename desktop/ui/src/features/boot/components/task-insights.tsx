import { MetricGrid, MetricItem } from '@/shared/components';
import { FlagIcon, HourglassIcon, NaturalPersonIcon } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import { clearing, isFilterOn, NO_ASSIGNEE, type TaskFilters } from '../domain/task-filters';
import { STALE_AFTER_DAYS, TASK_KIND_PLURAL, type TaskSummary } from '../domain/task-insights';
import { taskKindIcon } from './task-kind-tag';

interface TaskInsightsProps {
  summary: TaskSummary;
  filters: TaskFilters;
  /** Clicar no número que já está ligado desliga o filtro dele. */
  onFilter: (patch: Partial<TaskFilters>) => void;
}

type Tone = 'neutral' | 'warning' | 'danger' | 'info';

interface Metric {
  key: string;
  filter: Partial<TaskFilters>;
  label: string;
  /** O que o filtro mostra, em minúsculas, para o nome acessível: "Mostrar só bugs". */
  only: string;
  value: number;
  tone: Tone;
  icon: ReactNode;
  hint?: string;
}

function metricsOf(summary: TaskSummary): Metric[] {
  const kinds = summary.kinds.map(({ kind, count }): Metric => ({
    key: `kind:${kind}`,
    filter: { kind },
    label: TASK_KIND_PLURAL[kind],
    only: TASK_KIND_PLURAL[kind].toLowerCase(),
    value: count,
    tone: kind === 'bug' ? 'danger' : kind === 'feature' ? 'info' : 'neutral',
    icon: taskKindIcon(kind)
  }));
  const signals: Metric[] = [
    {
      key: 'highPriority',
      filter: { priority: 'high' },
      label: 'Prioridade alta',
      only: 'as de prioridade alta',
      value: summary.highPriority,
      tone: 'warning',
      icon: <FlagIcon fontSize="inherit" />
    },
    {
      key: 'unassigned',
      filter: { assignee: NO_ASSIGNEE },
      label: 'Sem responsável',
      only: 'as sem responsável',
      value: summary.unassigned,
      tone: 'neutral',
      icon: <NaturalPersonIcon fontSize="inherit" />
    },
    {
      key: 'stale',
      filter: { stale: true },
      label: 'Paradas',
      only: `as sem mudança há ${STALE_AFTER_DAYS} dias ou mais`,
      value: summary.stale,
      tone: 'warning',
      icon: <HourglassIcon fontSize="inherit" />,
      hint: `Sem mudança há ${STALE_AFTER_DAYS}+ dias`
    }
  ];
  return [...kinds, ...signals.filter((metric) => metric.value > 0)];
}

/**
 * O retrato das tarefas abertas para decidir em qual atuar: quantas são bugs, funcionalidades ou tarefas e quantas pedem
 * atenção. Cada número vem da lista que o provedor deu, sem nota nem estimativa do Spock, e serve de atalho de filtro.
 */
export function TaskInsights({ summary, filters, onFilter }: TaskInsightsProps) {
  return (
    <MetricGrid density="compact" aria-label="Resumo das tarefas abertas">
      {metricsOf(summary).map((metric) => {
        const on = isFilterOn(filters, metric.filter);
        return (
          <MetricItem
            key={metric.key}
            label={metric.label}
            value={metric.value}
            hint={metric.hint}
            tone={metric.tone}
            icon={metric.icon}
            selected={on}
            onSelect={() => onFilter(on ? clearing(metric.filter) : metric.filter)}
            actionLabel={`${metric.label}: ${metric.value}. ${on ? 'Mostrar todas as tarefas' : `Mostrar só ${metric.only}`}`}
          />
        );
      })}
    </MetricGrid>
  );
}
