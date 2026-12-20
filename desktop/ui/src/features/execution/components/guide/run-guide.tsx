import {
  DetailsDrawer,
  StatusChip,
  StatusGlyph,
  SurfaceCard,
  ThinkingIndicator,
  type StatusGlyphState
} from '@/shared/components/ui';
import type { RememberedRequest } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';

import type { CheckState, GuideActionId, JourneyState, RunGuide as Guide } from '../../domain/run-guide';
import styles from './run-guide.module.scss';

const GLYPH: Record<JourneyState, StatusGlyphState> = {
  done: 'done',
  current: 'running',
  upcoming: 'pending',
  attention: 'warning',
  failed: 'failed',
  skipped: 'skipped'
};

const GLYPH_TEXT: Record<JourneyState, string> = {
  done: 'Concluída',
  current: 'Em andamento',
  upcoming: 'Ainda não começou',
  attention: 'Concluída com ressalvas',
  failed: 'Falhou',
  skipped: 'Não chegou a rodar'
};

const ACTION_LABEL: Record<GuideActionId, string> = {
  'jump-approval': 'Revisar e aprovar',
  'see-result': 'Ver o resultado',
  implement: 'Implementar com o agente',
  'answer-questions': 'Responder as perguntas da tarefa',
  'show-handoff': 'Ver o pedido ao agente',
  'check-delivery': 'Conferir a entrega',
  'find-pr': 'Procurar o PR',
  'open-pr': 'Abrir o PR',
  'see-pr': 'Ver o PR no Spock',
  'configure-model': 'Configurar modelo de IA',
  'retry-with-model': 'Refazer com modelo',
  retry: 'Tentar de novo',
  'new-request': 'Novo pedido'
};

const BUSY_LABEL: Partial<Record<GuideActionId, string>> = { 'find-pr': 'Procurando o PR…' };

const CHECK_LABEL: Record<CheckState, string> = { ok: 'Confere', info: 'Nota', warning: 'Atenção' };

const LONG_GOAL = 280;

const NO_REQUEST =
  'Não disponível: o texto do pedido só fica neste computador, e esta execução não foi iniciada por aqui.';

interface RunGuideProps {
  guide: Guide;
  request: RememberedRequest | null;
  onAction: (action: GuideActionId) => void;
  /** A ação que está rodando: o botão fica parado e diz que está procurando. */
  busyAction?: GuideActionId | null;
}

/**
 * O estado do pedido de relance: a frase do momento, a trilha de etapas, o resultado em chips e as ações que a pessoa
 * pode tomar. O texto explicativo fica no painel lateral, para quem quiser ler.
 */
export function RunGuide({ guide, request, onAction, busyAction = null }: RunGuideProps) {
  return (
    <SurfaceCard as="section" aria-label="Onde estamos" className={styles.root} data-tone={guide.tone}>
      <div className={styles.headline} data-testid="execution-presence">
        {guide.live ? (
          <ThinkingIndicator phase={guide.live} label={guide.headline} />
        ) : (
          <h2 className={styles.headlineText}>{guide.headline}</h2>
        )}
      </div>

      <ol className={styles.journey} aria-label="Etapas do pedido">
        {guide.journey.map((step) => (
          <li
            key={step.id}
            className={styles.step}
            data-state={step.state}
            aria-current={step.state === 'current' ? 'step' : undefined}
          >
            <StatusGlyph state={GLYPH[step.state]} label={GLYPH_TEXT[step.state]} />
            <span>{step.label}</span>
          </li>
        ))}
      </ol>

      {guide.chips.length > 0 ? (
        <ul className={styles.chips} aria-label="Resultado de relance">
          {guide.chips.map((chip) => (
            <li key={chip.id}>
              <StatusChip tone={chip.tone}>{chip.label}</StatusChip>
            </li>
          ))}
        </ul>
      ) : null}

      <div className={styles.actions}>
        {guide.actions.map((action, index) => (
          <Button
            key={action}
            type="button"
            size="small"
            variant={index === 0 ? 'contained' : 'outlined'}
            color={index === 0 ? 'primary' : 'inherit'}
            disabled={busyAction === action}
            onClick={() => onAction(action)}
          >
            {busyAction === action ? (BUSY_LABEL[action] ?? ACTION_LABEL[action]) : ACTION_LABEL[action]}
          </Button>
        ))}
        <DetailsDrawer trigger="Entender esta execução" title="Entender esta execução" description={guide.detail}>
          <Explanation guide={guide} request={request} />
        </DetailsDrawer>
      </div>
    </SurfaceCard>
  );
}

function Explanation({ guide, request }: { guide: Guide; request: RememberedRequest | null }) {
  return (
    <div className={styles.explanation}>
      <dl className={styles.facts}>
        <div className={styles.fact}>
          <dt>Seu pedido</dt>
          <dd>{request ? <RequestSummary request={request} /> : NO_REQUEST}</dd>
        </div>
        <div className={styles.fact}>
          <dt>O que fazer agora</dt>
          <dd>{guide.next}</dd>
        </div>
        <div className={styles.fact}>
          <dt>O que mudou no projeto</dt>
          <dd>{guide.changes}</dd>
        </div>
        <div className={styles.fact}>
          <dt>O que é esta execução</dt>
          <dd>{guide.nature}</dd>
        </div>
      </dl>
      {guide.checks.length > 0 ? (
        <ul className={styles.checks} aria-label="O pedido e o que foi feito">
          {guide.checks.map((check) => (
            <li key={check.id} className={styles.check} data-state={check.state}>
              <strong>{CHECK_LABEL[check.state]}:</strong> {check.text}
            </li>
          ))}
        </ul>
      ) : null}
    </div>
  );
}

function RequestSummary({ request }: { request: RememberedRequest }) {
  const long = request.goal.length > LONG_GOAL;
  return (
    <>
      {long ? (
        <details className={styles.goalDetails}>
          <summary>{`${request.goal.slice(0, LONG_GOAL).trimEnd()}…`}</summary>
          <p className={styles.goal}>{request.goal}</p>
        </details>
      ) : (
        <p className={styles.goal}>{request.goal}</p>
      )}
      <span className={styles.options}>
        <StatusChip tone="neutral">{request.useModel ? 'Com modelo' : 'Sem modelo'}</StatusChip>
        {request.impact ? <StatusChip tone="neutral">Avaliar impacto</StatusChip> : null}
        {request.requiresApproval ? <StatusChip tone="neutral">Exigir aprovação</StatusChip> : null}
      </span>
    </>
  );
}
