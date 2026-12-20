import { StatusChip } from '@/shared/components/ui';
import type { ReadinessQuestion, TaskReadinessView } from '@/shared/schema';

import { buildQuestionText } from '../domain/copy-text';
import { formatMoment, ORIGIN_LABEL, OWNER_LABEL, ownersLabel, STATUS_LABEL } from '../domain/labels';
import type { ReadinessAnswerInput } from '../service/task-readiness-api';
import { AnswerForm } from './answer-form';
import { CopyButton } from './copy-button';
import styles from './task-readiness.module.scss';

interface QuestionCardProps {
  view: TaskReadinessView;
  question: ReadinessQuestion;
  number: number;
  busy: boolean;
  onAnswer: (input: ReadinessAnswerInput) => Promise<boolean>;
  onDismiss: (questionId: string, reason: string, who?: string) => Promise<boolean>;
}

/** Uma pergunta com tudo o que quem vai buscar a resposta precisa: o texto, por que importa, quem costuma saber e de que trecho do ticket ela saiu. */
export function QuestionCard({ view, question, number, busy, onAnswer, onDismiss }: QuestionCardProps) {
  const open = question.status === 'open';
  return (
    <li className={styles.question} aria-label={`Pergunta ${number}`}>
      <div className={styles.questionHead}>
        <span className={styles.number} aria-hidden="true">
          {number}
        </span>
        <p className={styles.questionText}>{question.text}</p>
      </div>
      <div className={styles.chips}>
        <StatusChip tone={question.blocking ? 'danger' : 'neutral'}>
          {question.blocking ? 'Bloqueia' : 'Opcional'}
        </StatusChip>
        <StatusChip tone={open ? 'warning' : 'success'}>{STATUS_LABEL[question.status]}</StatusChip>
        <StatusChip tone="neutral">{ORIGIN_LABEL[question.origin]}</StatusChip>
      </div>
      <dl className={styles.facts}>
        <div>
          <dt>Por que importa</dt>
          <dd>{question.why}</dd>
        </div>
        <div>
          <dt>Quem costuma responder</dt>
          <dd>{ownersLabel(question.owners)}</dd>
        </div>
        {question.evidence ? (
          <div>
            <dt>De onde saiu a pergunta</dt>
            <dd>{question.evidence.excerpt}</dd>
          </div>
        ) : null}
      </dl>
      {question.answers.length > 0 ? (
        <ul className={styles.answers} aria-label={`Respostas da pergunta ${number}`}>
          {question.answers.map((answer) => (
            <li key={`${answer.at}-${answer.kind}`}>
              <strong>
                {answer.kind === 'dismiss' ? 'Dispensada' : answer.valid ? 'Resposta' : 'Resposta que não contou'}
              </strong>
              {' · '}
              {formatMoment(answer.at)}
              {' · '}
              {answer.who ?? 'Quem respondeu: Sem dado'}
              {answer.kind === 'answer' ? ` (${OWNER_LABEL[answer.source] ?? answer.source})` : ''}
              <span className={styles.answerText}>{answer.text}</span>
              {answer.reference ? <span className={styles.answerText}>Fonte: {answer.reference}</span> : null}
              {answer.note ? <span className={styles.answerNote}>{answer.note}</span> : null}
            </li>
          ))}
        </ul>
      ) : null}
      {open ? (
        <>
          {question.blocking ? (
            <p className={styles.answerNote}>
              Pergunta obrigatória: não pode ser dispensada. Ela fecha com uma resposta suficiente ou quando o ticket
              passar a dizer o que falta.
            </p>
          ) : null}
          <AnswerForm
            questionId={question.id}
            number={number}
            busy={busy}
            dismissable={!question.blocking}
            onAnswer={onAnswer}
            onDismiss={onDismiss}
          />
          <div className={styles.actions}>
            <CopyButton
              text={buildQuestionText(view, question)}
              label="Copiar pergunta"
              accessibleName={`Copiar pergunta ${number}`}
              variant="text"
              doneMessage={`Pergunta ${number} copiada.`}
            />
          </div>
        </>
      ) : null}
    </li>
  );
}
