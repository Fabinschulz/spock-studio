import { InputField } from '@/shared/components';
import { Button } from '@mariliz/ui-kit';
import { InlineNotice, StatusChip } from '@/shared/components/ui';
import type { LessonSummary } from '@/shared/schema/delivery-decision';
import { useState } from 'react';

import { LAYER_LABEL, LESSON_STATE_LABEL, LESSON_STATE_TONE, VERDICT_LABEL } from '../domain/labels';
import styles from './delivery-decision-panel.module.scss';

const MIN_APPROVAL = 10;

export interface LessonActions {
  busy: boolean;
  evaluate: (lessonId: string) => void;
  version: (lessonId: string) => void;
  promote: (lessonId: string, approval: string) => void;
  reject: (lessonId: string, note: string) => void;
}

/**
 * As lições propostas pela rejeição. Nenhuma muda o que os agentes seguem sozinha: o botão de promover só aparece quando o motor diz que a lição
 * tem eval sem regressão, versão registrada, e ainda pede a sua aprovação escrita. Lição sem eval que a cubra fica em "Avaliada" e não é promovível.
 */
export function LessonsSection({ lessons, actions }: { lessons: readonly LessonSummary[]; actions: LessonActions }) {
  if (lessons.length === 0) {
    return (
      <p className={styles.muted}>
        Nenhuma lição ainda. Quando você rejeita a implementação, o Spock propõe uma, sem mudar nenhuma instrução por
        conta própria.
      </p>
    );
  }
  return (
    <ul className={styles.list} aria-label="Lições de engenharia">
      {lessons.map((lesson) => (
        <LessonRow key={lesson.id} lesson={lesson} actions={actions} />
      ))}
    </ul>
  );
}

function LessonRow({ lesson, actions }: { lesson: LessonSummary; actions: LessonActions }) {
  const [mode, setMode] = useState<'promote' | 'reject' | null>(null);
  const [text, setText] = useState('');
  const closed = lesson.state === 'promoted' || lesson.state === 'rejected';
  const canVersion = lesson.state === 'evaluated' && lesson.verdict === 'no_regression';
  const noEval = lesson.verdict === 'no_eval_available';
  const valid = text.trim().length >= MIN_APPROVAL;

  const close = () => {
    setMode(null);
    setText('');
  };
  const confirm = () => {
    if (!valid) return;
    if (mode === 'promote') actions.promote(lesson.id, text.trim());
    if (mode === 'reject') actions.reject(lesson.id, text.trim());
    close();
  };

  return (
    <li className={styles.row}>
      <span className={styles.rowHead}>
        <strong>{lesson.title}</strong>
        <StatusChip tone={LESSON_STATE_TONE[lesson.state] ?? 'neutral'}>
          {LESSON_STATE_LABEL[lesson.state] ?? lesson.state}
        </StatusChip>
        <span className={styles.muted}>{LAYER_LABEL[lesson.layer] ?? lesson.layer}</span>
      </span>
      {lesson.verdict ? <p className={styles.muted}>Eval: {VERDICT_LABEL[lesson.verdict] ?? lesson.verdict}</p> : null}
      {lesson.version > 0 ? <p className={styles.muted}>Versão {lesson.version} registrada.</p> : null}
      {noEval && !closed ? (
        <InlineNotice tone="warning">
          Nenhum eval cobre esta camada: a lição não pode ser promovida até existir um. O Spock não promove sem prova.
        </InlineNotice>
      ) : null}

      {!closed && mode === null ? (
        <div className={styles.actions}>
          <Button variant="outlined" size="small" disabled={actions.busy} onClick={() => actions.evaluate(lesson.id)}>
            Rodar o eval
          </Button>
          {canVersion ? (
            <Button variant="outlined" size="small" disabled={actions.busy} onClick={() => actions.version(lesson.id)}>
              Registrar versão
            </Button>
          ) : null}
          {lesson.eligible ? (
            <Button variant="contained" size="small" disabled={actions.busy} onClick={() => setMode('promote')}>
              Promover
            </Button>
          ) : null}
          <Button variant="text" size="small" disabled={actions.busy} onClick={() => setMode('reject')}>
            Rejeitar a lição
          </Button>
        </div>
      ) : null}

      {mode !== null ? (
        <form
          className={styles.form}
          aria-label={mode === 'promote' ? 'Promover a lição' : 'Rejeitar a lição'}
          onSubmit={(event) => {
            event.preventDefault();
            confirm();
          }}
        >
          <InputField
            label={mode === 'promote' ? 'Sua aprovação' : 'Motivo da rejeição'}
            helperText={
              mode === 'promote'
                ? `Escreva por que aprova (ao menos ${MIN_APPROVAL} caracteres). Promover muda o que passa a valer para o projeto.`
                : `Ao menos ${MIN_APPROVAL} caracteres.`
            }
            multiline
            minRows={2}
            fullWidth
            value={text}
            onChange={(event) => setText(event.target.value)}
            disabled={actions.busy}
          />
          <div className={styles.actions}>
            <Button type="button" variant="outlined" size="small" onClick={close} disabled={actions.busy}>
              Cancelar
            </Button>
            <Button
              type="submit"
              variant="contained"
              size="small"
              color={mode === 'reject' ? 'error' : 'primary'}
              disabled={actions.busy || !valid}
            >
              {mode === 'promote' ? 'Aprovar e promover' : 'Rejeitar a lição'}
            </Button>
          </div>
        </form>
      ) : null}
    </li>
  );
}
