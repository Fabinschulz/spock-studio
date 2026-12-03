import { StatusGlyph, ThinkingIndicator } from '@/shared/components/ui';
import { cn } from '@/shared/utils';

import type { StageView } from '../domain/run-workspace';
import styles from './agent-ledger.module.scss';

const GLYPH_TEXT = {
  pending: 'Ainda não começou',
  running: 'Em andamento',
  done: 'Concluída',
  warning: 'Concluída com ressalvas',
  failed: 'Falhou',
  skipped: 'Não concluída'
} as const;

export type LedgerPhase = 'idle' | 'working' | 'waiting' | 'done';

interface AgentLedgerProps {
  stages: readonly StageView[];
  outcome: string;
  /** Fase da execução: controla animação e se o ledger fica “aberto” como trilha viva. */
  phase: LedgerPhase;
}

/**
 * Ledger vivo estilo Cursor/Claude Code: etapas nomeadas, passo corrente em destaque,
 * trilha que preenche conforme o agente avança. Não é spinner de fetch.
 */
export function AgentLedger({ stages, outcome, phase }: AgentLedgerProps) {
  if (stages.length === 0) return null;

  const live = phase === 'working' || phase === 'waiting';
  const doneCount = stages.filter((stage) => stage.glyph === 'done' || stage.glyph === 'warning').length;

  return (
    <div className={styles.root} data-phase={phase}>
      <div className={styles.head}>
        <p className={styles.headTitle}>
          {live ? 'O que o agente está fazendo' : 'O que o agente fez'}
        </p>
        <p className={styles.headMeta}>
          {doneCount} de {stages.length} {stages.length === 1 ? 'etapa' : 'etapas'}
        </p>
      </div>

      <div className={styles.segments} aria-hidden="true">
        {stages.map((stage) => (
          <span key={stage.id} className={styles.segment} data-status={segmentStatus(stage.glyph)} />
        ))}
      </div>

      <ol className={styles.ledger} aria-label={`Etapas (${stages.length})`} aria-live="polite">
        {stages.map((stage, index) => {
          const state = stage.id === 'outcome' ? 'Encerrada' : GLYPH_TEXT[stage.glyph];
          const running = stage.glyph === 'running';
          const previousDone =
            index === 0 ||
            stages[index - 1]?.glyph === 'done' ||
            stages[index - 1]?.glyph === 'warning' ||
            stages[index - 1]?.glyph === 'failed';

          return (
            <li
              key={stage.id}
              className={cn(styles.row, running && styles.rowRunning, stage.glyph === 'failed' && styles.rowFailed)}
              data-state={stage.glyph}
            >
              <div className={styles.rail} aria-hidden="true">
                <span className={cn(styles.railLine, previousDone && styles.railLineDone)} />
                <span className={styles.railMark}>
                  <StatusGlyph state={stage.glyph} label={stage.id === 'outcome' ? outcome : state} />
                </span>
              </div>
              <div className={styles.body}>
                <div className={styles.rowHead}>
                  <p className={styles.stageName}>{stage.label}</p>
                  {running ? (
                    <ThinkingIndicator
                      density="compact"
                      phase={phase === 'waiting' ? 'waiting' : 'working'}
                      label={phase === 'waiting' ? 'Aguardando' : 'Agora'}
                    />
                  ) : null}
                </div>
                <p className={styles.meta}>{[state, stage.detail].filter(Boolean).join(' · ')}</p>
              </div>
            </li>
          );
        })}
      </ol>
    </div>
  );
}

function segmentStatus(glyph: StageView['glyph']): string {
  if (glyph === 'done' || glyph === 'warning') return 'completed';
  if (glyph === 'running') return 'running';
  if (glyph === 'failed') return 'failed';
  return 'pending';
}
