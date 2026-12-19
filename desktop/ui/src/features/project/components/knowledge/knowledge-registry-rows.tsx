import { InlineNotice, InputField, Radio, StatusChip } from '@/shared/components';
import { runningOn, type RunningAction } from '@/shared/hooks';
import type { KnowledgeView } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button, Disclosure } from '@mariliz/ui-kit';
import { useId, useState, type ReactNode } from 'react';

import styles from '../../project-page.module.scss';
import { FRESHNESS_LABELS, kindLabel, STATE_LABELS } from '../../domain/knowledge-registry-labels';

export interface RowActions {
  busy: boolean;
  running: RunningAction | null;
  notice: { text: string; target?: string } | null;
  approve: (
    entry: KnowledgeView,
    decision: { text: string; note: string; supersedes: string | null }
  ) => Promise<boolean>;
  reject: (entry: KnowledgeView, note: string) => Promise<boolean>;
  invalidate: (entry: KnowledgeView, note: string) => Promise<boolean>;
}

function Header({ entry }: { entry: KnowledgeView }) {
  const state = STATE_LABELS[entry.state] ?? { label: entry.state, tone: 'neutral' as const };
  const freshness = FRESHNESS_LABELS[entry.freshness];
  return (
    <span className={styles.rowHead}>
      <span className={styles.rowTitle}>{entry.title}</span>
      <span className={styles.meta}>{kindLabel(entry.kind)}</span>
      <StatusChip tone={state.tone}>{state.label}</StatusChip>
      {freshness ? <StatusChip tone={freshness.tone}>{freshness.label}</StatusChip> : null}
      {entry.shareable ? <StatusChip tone="info">Na biblioteca</StatusChip> : null}
    </span>
  );
}

function Anchors({ entry }: { entry: KnowledgeView }) {
  return (
    <>
      <br />
      <span className={styles.mono}>{entry.anchors.map((anchor) => anchor.path).join(' · ')}</span>
    </>
  );
}

function Origin({ entry }: { entry: KnowledgeView }) {
  const who = entry.origin.source === 'person' ? 'você' : entry.origin.source;
  return (
    <span className={styles.meta}>
      Proposto por {who}
      {entry.origin.model ? ` com ${entry.origin.model}` : ''} em {formatEngineDate(entry.createdAt)}
      {entry.classification === 'inferred' ? ' · inferido por um modelo, ainda sem sua confirmação' : ''}
    </span>
  );
}

/** Quem estava na frente de quem: o texto vem do registro, para a pessoa decidir com os dois lados à vista. */
export function CandidateRow({
  entry,
  conflicts,
  actions
}: {
  entry: KnowledgeView;
  conflicts: KnowledgeView[];
  actions: RowActions;
}) {
  const id = useId();
  const [text, setText] = useState(entry.text);
  const [note, setNote] = useState('');
  const [supersedes, setSupersedes] = useState<string | null>(null);
  const valid = conflicts.filter((item) => item.state === 'valid');
  const unresolved = valid.length > 0 && supersedes === null;
  const running = runningOn(actions.running, entry.id);
  const freshness = FRESHNESS_LABELS[entry.freshness];

  return (
    <li className={styles.row} aria-label={`Candidato ${entry.title}`}>
      <div>
        <Header entry={entry} />
        <br />
        <Origin entry={entry} />
        <Anchors entry={entry} />
        {freshness ? (
          <>
            <br />
            <span className={styles.warning}>{freshness.hint}</span>
          </>
        ) : null}
        <div className={styles.meta}>
          <InputField
            label={`Texto de ${entry.title}`}
            multiline
            minRows={2}
            fullWidth
            value={text}
            onChange={(event) => setText(event.target.value)}
          />
        </div>
        {valid.length > 0 ? (
          <fieldset className={styles.meta}>
            <legend>Já há conhecimento válido sobre o mesmo arquivo, com outro texto. Escolha qual vale.</legend>
            {valid.map((other) => (
              <Radio
                key={other.id}
                name={`${id}-supersedes`}
                value={other.id}
                checked={supersedes === other.id}
                disabled={actions.busy}
                onChange={() => setSupersedes(other.id)}
                label={`Este substitui: ${other.text}`}
              />
            ))}
            {valid.length > 1 ? (
              <p className={styles.meta}>
                Há mais de um. Substitua um agora e invalide os outros antes de aprovar, ou recuse este candidato.
              </p>
            ) : null}
          </fieldset>
        ) : null}
        {conflicts.some((item) => item.state === 'candidate') ? (
          <p className={styles.meta}>
            Outro candidato diz algo diferente sobre o mesmo arquivo; decida um de cada vez.
          </p>
        ) : null}
        <div className={styles.meta}>
          <InputField
            label={`Nota da decisão sobre ${entry.title} (opcional)`}
            size="small"
            fullWidth
            value={note}
            onChange={(event) => setNote(event.target.value)}
          />
          <Button
            type="button"
            variant="contained"
            size="small"
            disabled={actions.busy || unresolved || text.trim() === ''}
            onClick={() => void actions.approve(entry, { text, note, supersedes })}
          >
            {running === 'approve' ? 'Aprovando…' : `Aprovar ${entry.title}`}
          </Button>{' '}
          <Button
            type="button"
            variant="outlined"
            color="inherit"
            size="small"
            disabled={actions.busy}
            onClick={() => void actions.reject(entry, note)}
          >
            {running === 'reject' ? 'Recusando…' : `Recusar ${entry.title}`}
          </Button>
        </div>
        {actions.notice?.target === entry.id ? <InlineNotice tone="success">{actions.notice.text}</InlineNotice> : null}
      </div>
    </li>
  );
}

export function ValidRow({ entry, actions, extra }: { entry: KnowledgeView; actions: RowActions; extra?: ReactNode }) {
  const [note, setNote] = useState('');
  const running = runningOn(actions.running, entry.id);
  const freshness = FRESHNESS_LABELS[entry.freshness];

  return (
    <li className={styles.row} aria-label={`Válido ${entry.title}`}>
      <div>
        <Header entry={entry} />
        <br />
        <span>{entry.text}</span>
        <Anchors entry={entry} />
        <br />
        <span className={styles.meta}>
          Aprovado{entry.decidedAt ? ` em ${formatEngineDate(entry.decidedAt)}` : ''}
          {entry.supersedes ? ' · substituiu um conhecimento anterior' : ''}
          {entry.decisionNote ? ` · ${entry.decisionNote}` : ''}
        </span>
        {freshness ? (
          <>
            <br />
            <span className={styles.warning}>{freshness.hint}</span>
          </>
        ) : null}
        <Disclosure summary="Invalidar este conhecimento">
          <div className={styles.meta}>
            <InputField
              label={`Nota para invalidar ${entry.title} (opcional)`}
              size="small"
              fullWidth
              value={note}
              onChange={(event) => setNote(event.target.value)}
            />
            <Button
              type="button"
              variant="outlined"
              color="inherit"
              size="small"
              disabled={actions.busy}
              onClick={() => void actions.invalidate(entry, note)}
            >
              {running === 'invalidate' ? 'Invalidando…' : `Invalidar ${entry.title}`}
            </Button>
          </div>
        </Disclosure>
        {extra}
        {actions.notice?.target === entry.id ? <InlineNotice tone="success">{actions.notice.text}</InlineNotice> : null}
      </div>
    </li>
  );
}

/** Superado e invalidado saem do contexto, mas ficam à vista com a nota de quem decidiu: nada é apagado. */
export function ClosedRow({ entry }: { entry: KnowledgeView }) {
  return (
    <li className={styles.row} aria-label={`Fora de uso ${entry.title}`}>
      <div>
        <Header entry={entry} />
        <br />
        <span>{entry.text}</span>
        <br />
        <span className={styles.meta}>
          {entry.decidedAt ? `Decidido em ${formatEngineDate(entry.decidedAt)}` : 'Sem decisão registrada'}
          {entry.supersededBy ? ' · substituído por um conhecimento mais novo' : ''}
          {entry.decisionNote ? ` · ${entry.decisionNote}` : ''}
        </span>
      </div>
    </li>
  );
}
