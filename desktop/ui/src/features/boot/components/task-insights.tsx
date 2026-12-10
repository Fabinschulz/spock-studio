import { MetricGrid, MetricItem } from '@/shared/components';
import { FlagIcon, HourglassIcon, NaturalPersonIcon } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import {
  sameFocus,
  STALE_AFTER_DAYS,
  TASK_KIND_PLURAL,
  type TaskFocus,
  type TaskSummary
} from '../domain/task-insights';
import { taskKindIcon } from './task-kind-tag';

interface TaskInsightsProps {
  summary: TaskSummary;
  focus: TaskFocus | null;
  /** Clicar no número que já está ligado desliga o recorte. */
  onFocus: (focus: TaskFocus | null) => void;
}

type Tone = 'neutral' | 'warning' | 'danger' | 'info';

interface Metric {
  key: string;
  focus: TaskFocus;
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
    focus: { by: 'kind', kind },
    label: TASK_KIND_PLURAL[kind],
    only: TASK_KIND_PLURAL[kind].toLowerCase(),
    value: count,
    tone: kind === 'bug' ? 'danger' : kind === 'feature' ? 'info' : 'neutral',
    icon: taskKindIcon(kind)
  }));
  const signals: Metric[] = [
    {
      key: 'highPriority',
      focus: { by: 'highPriority' },
      label: 'Prioridade alta',
      only: 'as de prioridade alta',
      value: summary.highPriority,
      tone: 'warning',
      icon: <FlagIcon fontSize="inherit" />
    },
    {
      key: 'unassigned',
      focus: { by: 'unassigned' },
      label: 'Sem responsável',
      only: 'as sem responsável',
      value: summary.unassigned,
      tone: 'neutral',
      icon: <NaturalPersonIcon fontSize="inherit" />
    },
    {
      key: 'stale',
      focus: { by: 'stale' },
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
 * atenção. Cada número vem da lista que o provedor deu, sem nota nem estimativa do Spock, e serve de filtro.
 */
export function TaskInsights({ summary, focus, onFocus }: TaskInsightsProps) {
  return (
    <MetricGrid density="compact" aria-label="Resumo das tarefas abertas">
      {metricsOf(summary).map((metric) => {
        const on = sameFocus(focus, metric.focus);
        return (
          <MetricItem
            key={metric.key}
            label={metric.label}
            value={metric.value}
            hint={metric.hint}
            tone={metric.tone}
            icon={metric.icon}
            selected={on}
            onSelect={() => onFocus(on ? null : metric.focus)}
            actionLabel={`${metric.label}: ${metric.value}. ${on ? 'Mostrar todas as tarefas' : `Mostrar só ${metric.only}`}`}
          />
        );
      })}
    </MetricGrid>
  );
}
