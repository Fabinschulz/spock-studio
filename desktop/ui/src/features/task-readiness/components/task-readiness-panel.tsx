import { errorMessage, type EngineClient } from '@/shared/api';
import { Disclosure, ErrorState, InlineNotice, StatusChip, SurfaceCard } from '@/shared/components/ui';
import type { TaskReadinessView } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useId } from 'react';

import { buildContextText, openQuestions } from '../domain/copy-text';
import { STATE_LABEL, STATE_TONE } from '../domain/labels';
import { useTaskReadiness } from '../hooks/use-task-readiness';
import { CopyButton } from './copy-button';
import { History } from './history';
import { QuestionCard } from './question-card';
import { TicketRecord } from './ticket-record';
import styles from './task-readiness.module.scss';

interface TaskReadinessPanelProps {
  client: EngineClient;
  projectId: string;
  taskKey: string;
  onChanged?: () => void;
}

function lead(view: TaskReadinessView, blocking: number): string {
  if (view.state === 'blocked')
    return `Esta tarefa está impedida: ${blocking === 1 ? 'falta 1 informação obrigatória' : `faltam ${blocking} informações obrigatórias`} antes de implementar. Quem busca a resposta registra aqui e o Spock reavalia a cada resposta, até a tarefa ficar implementável.`;
  if (view.state === 'implementable')
    return 'Nenhuma pergunta obrigatória em aberto: a tarefa pode seguir para a implementação.';
  if (view.state === 'no_impact')
    return 'O Spock não achou sinal de impacto no pedido nem no mapa do projeto. Isso não prova que não há impacto, só que nada aponta para ele.';
  return 'O Spock ainda não avaliou esta tarefa. A avaliação lê o ticket já sincronizado, decide por regra escrita se a mudança toca algo que importa e lista o que falta.';
}

/**
 * A tarefa impedida na tela: o estado, as perguntas com o porquê e quem costuma responder, o formulário de resposta, o histórico e o texto pronto para copiar.
 * Nada aqui é decidido pelo modelo: as perguntas obrigatórias saem de regras escritas; o modelo, se houver, só sugere perguntas opcionais.
 */
export function TaskReadinessPanel({ client, projectId, taskKey, onChanged }: TaskReadinessPanelProps) {
  const headingId = useId();
  const state = useTaskReadiness(client, projectId, taskKey, onChanged);
  const { resource, view } = state;

  return (
    <SurfaceCard as="section" aria-labelledby={headingId}>
      <div className={styles.panel}>
        <div className={styles.head}>
          <h2 id={headingId} className={styles.title}>
            Pronta para implementar?
          </h2>
          {view ? <StatusChip tone={STATE_TONE[view.state]}>{STATE_LABEL[view.state]}</StatusChip> : null}
        </div>
        {resource.status === 'loading' && !view ? <p className={styles.muted}>Lendo a avaliação da tarefa…</p> : null}
        {resource.status === 'error' && !view ? (
          <ErrorState onRetry={state.reload}>
            {errorMessage(resource.error, 'Não consegui ler a avaliação da tarefa.')}
          </ErrorState>
        ) : null}
        {view ? <Body client={client} projectId={projectId} taskKey={taskKey} view={view} state={state} /> : null}
        {state.error ? <InlineNotice tone="danger">{state.error}</InlineNotice> : null}
        {state.notice ? (
          <p role="status" className={styles.muted}>
            {state.notice.text}
          </p>
        ) : null}
      </div>
    </SurfaceCard>
  );
}

function Body({
  client,
  projectId,
  taskKey,
  view,
  state
}: {
  client: EngineClient;
  projectId: string;
  taskKey: string;
  view: TaskReadinessView;
  state: ReturnType<typeof useTaskReadiness>;
}) {
  const { blocking, optional } = openQuestions(view);
  const open = [...blocking, ...optional];
  const closed = (view.round?.questions ?? []).filter((question) => question.status !== 'open');
  const evaluated = view.round !== null;
  const unavailable = view.round?.model.state === 'unavailable' || !view.modelConfigured;
  const askedModel = view.round?.model.state === 'used' || view.round?.model.state === 'failed';

  return (
    <>
      <p className={styles.lead}>{lead(view, blocking.length)}</p>
      {view.title ? <p className={styles.muted}>{`${view.taskKey}: ${view.title}`}</p> : null}
      {view.reason && !evaluated ? <InlineNotice tone="warning">{view.reason.message}</InlineNotice> : null}
      <div className={styles.headActions}>
        <Button
          type="button"
          variant={evaluated ? 'outlined' : 'contained'}
          disabled={state.busy}
          onClick={() => void state.evaluate(false)}
        >
          {state.busy ? 'Avaliando…' : evaluated ? 'Avaliar de novo' : 'Avaliar a tarefa'}
        </Button>
        {open.length > 0 ? (
          <CopyButton
            text={buildContextText(view)}
            label="Copiar contexto da tarefa impedida"
            variant="contained"
            doneMessage="Contexto da tarefa copiado. Cole onde quiser pedir a informação."
          />
        ) : null}
        {evaluated ? (
          <Button
            type="button"
            variant="text"
            disabled={state.busy || !view.modelConfigured}
            onClick={() => void state.evaluate(true)}
          >
            Pedir mais perguntas ao modelo
          </Button>
        ) : null}
      </div>
      {evaluated && unavailable ? (
        <p className={styles.muted}>
          Perguntas por modelo indisponíveis: nenhum modelo configurado. As perguntas acima vêm só das regras do Spock.
        </p>
      ) : null}
      {askedModel && view.round?.model.state === 'failed' ? (
        <p className={styles.muted}>O modelo não respondeu desta vez; as perguntas das regras continuam valendo.</p>
      ) : null}
      {open.length > 0 ? (
        <ol className={styles.questions} aria-label="Perguntas em aberto">
          {open.map((question, index) => (
            <QuestionCard
              key={question.id}
              view={view}
              question={question}
              number={index + 1}
              busy={state.busy}
              onAnswer={state.answer}
              onDismiss={state.dismiss}
            />
          ))}
        </ol>
      ) : null}
      {closed.length > 0 ? (
        <Disclosure summary={`Perguntas já tratadas (${closed.length})`}>
          <ol className={styles.questions} aria-label="Perguntas já tratadas">
            {closed.map((question, index) => (
              <QuestionCard
                key={question.id}
                view={view}
                question={question}
                number={open.length + index + 1}
                busy={state.busy}
                onAnswer={state.answer}
                onDismiss={state.dismiss}
              />
            ))}
          </ol>
        </Disclosure>
      ) : null}
      {view.round ? (
        <Disclosure summary="Como o Spock decidiu">
          <ul className={styles.answers} aria-label="Critérios da decisão">
            {view.round.impact.notes.map((note) => (
              <li key={note}>{note}</li>
            ))}
            <li>
              Arquivos que dependem do que a tarefa toca:{' '}
              {view.round.impact.dependents === null ? 'Sem dado' : view.round.impact.dependents}. Testes ligados:{' '}
              {view.round.impact.tests === null ? 'Sem dado' : view.round.impact.tests}.
            </li>
            <li>Conjunto de regras: {view.round.ruleSet}. Nenhum modelo decidiu o estado.</li>
          </ul>
        </Disclosure>
      ) : null}
      {evaluated ? (
        <TicketRecord client={client} projectId={projectId} taskKey={taskKey} view={view} onView={state.adopt} />
      ) : null}
      <History view={view} />
    </>
  );
}
