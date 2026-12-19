import { StatusChip, SurfaceCard } from '@/shared/components/ui';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import type { CycleStage, StageEvidence } from '../../domain/cycle-stages';
import { DECLARED_BY_TEXT, STAGE_QUESTION, STAGE_STATE_LABEL, STAGE_STATE_TONE } from '../../domain/labels';
import styles from '../engineering-cycle.module.scss';

interface StageSectionProps {
  stage: CycleStage;
  index: number;
  expanded: boolean;
  onToggle: () => void;
  /** O que a etapa mostra por dentro: só existe no DOM com a etapa aberta, para nada ser lido antes de a pessoa pedir. */
  children: ReactNode;
}

export const stageAnchor = (id: string) => `etapa-${id}`;

/** Leva a vista e o foco à etapa: um link de âncora mudaria o endereço do roteador. */
export function goToStage(id: string) {
  const target = document.getElementById(stageAnchor(id));
  target?.scrollIntoView?.({ block: 'start' });
  target?.focus({ preventScroll: true });
}

/**
 * Uma etapa do ciclo: o estado, o que falta, a evidência e a próxima ação ficam sempre à vista; o painel que já existia para aquele
 * assunto abre por dentro. A cor só reforça: o estado está sempre escrito.
 */
export function StageSection({ stage, index, expanded, onToggle, children }: StageSectionProps) {
  const headingId = `${stageAnchor(stage.id)}-titulo`;
  const contentId = `${stageAnchor(stage.id)}-detalhes`;
  return (
    <li id={stageAnchor(stage.id)} tabIndex={-1} className={styles.stage}>
      <SurfaceCard as="section" aria-labelledby={headingId} className={styles.stage}>
        <div className={styles.stageHeader}>
          <h2 id={headingId} className={styles.stageTitle}>
            {index + 1}. {stage.title}
          </h2>
          <StatusChip tone={STAGE_STATE_TONE[stage.state]}>{STAGE_STATE_LABEL[stage.state]}</StatusChip>
        </div>
        <p className={styles.muted}>{STAGE_QUESTION[stage.id]}</p>
        <p className={styles.line}>{stage.headline}</p>
        {stage.reason ? <p className={styles.line}>Motivo: {stage.reason}</p> : null}
        {stage.gaps.length > 0 ? (
          <div>
            <p className={styles.line}>
              <strong>O que falta</strong>
            </p>
            <ul className={styles.list} aria-label={`O que falta em ${stage.title}`}>
              {stage.gaps.map((gap) => (
                <li key={gap}>{gap}</li>
              ))}
            </ul>
          </div>
        ) : null}
        <EvidenceLines evidence={stage.evidence} title={stage.title} />
        <p className={styles.line}>
          <strong>Próxima ação:</strong> {stage.next}
        </p>
        <div className={styles.actions}>
          <Button
            variant="outlined"
            size="small"
            aria-expanded={expanded}
            aria-controls={contentId}
            aria-label={`${expanded ? 'Ocultar detalhes' : 'Ver detalhes'} de ${stage.title}`}
            onClick={onToggle}
          >
            {expanded ? 'Ocultar detalhes' : 'Ver detalhes'}
          </Button>
        </div>
        {expanded ? (
          <div id={contentId} className={styles.content}>
            {children}
          </div>
        ) : null}
      </SurfaceCard>
    </li>
  );
}

function EvidenceLines({ evidence, title }: { evidence: readonly StageEvidence[]; title: string }) {
  if (evidence.length === 0)
    return (
      <p className={styles.muted}>
        <strong>Evidência:</strong> nenhuma registrada.
      </p>
    );
  return (
    <div>
      <p className={styles.line}>
        <strong>Evidência</strong>
      </p>
      <ul className={styles.plain} aria-label={`Evidência de ${title}`}>
        {evidence.map((item) => (
          <li key={item.id} className={styles.row}>
            <span className={styles.rowName}>
              {item.label}
              {item.detail ? `: ${item.detail}` : ''}
            </span>
            <StatusChip tone={item.basis === 'observed' ? 'success' : 'info'}>
              {item.basis === 'observed'
                ? 'Visto pelo Spock'
                : `Declarado ${DECLARED_BY_TEXT[item.by] ?? `por ${item.by}`}`}
            </StatusChip>
            <span className={styles.muted}>{formatEngineDate(item.at)}</span>
          </li>
        ))}
      </ul>
    </div>
  );
}
