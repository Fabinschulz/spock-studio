import { InputField } from '@/shared/components';
import { SelectInput } from '@/shared/components/ui';
import type { ReadinessSource } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useId, useState, type FormEvent } from 'react';

import { OWNER_LABEL, SOURCE_OPTIONS } from '../domain/labels';
import type { ReadinessAnswerInput } from '../service/task-readiness-api';
import styles from './task-readiness.module.scss';

interface AnswerFormProps {
  questionId: string;
  number: number;
  busy: boolean;
  /** Só pergunta opcional se dispensa: a obrigatória fecha com resposta suficiente ou quando o ticket passar a dizer o que faltava. */
  dismissable: boolean;
  onAnswer: (input: ReadinessAnswerInput) => Promise<boolean>;
  onDismiss: (questionId: string, reason: string, who?: string) => Promise<boolean>;
}

const MIN_DISMISS = 20;

/**
 * Responder pede o texto e de onde veio a informação; quem respondeu e o link ou documento são opcionais. Dispensar pede um motivo escrito, que fica no registro:
 * o Spock não tem identidade de usuário, então o nome digitado aqui não é conferido.
 */
export function AnswerForm({ questionId, number, busy, dismissable, onAnswer, onDismiss }: AnswerFormProps) {
  const headingId = useId();
  const [mode, setMode] = useState<'answer' | 'dismiss'>('answer');
  const [text, setText] = useState('');
  const [source, setSource] = useState<ReadinessSource>('analyst');
  const [who, setWho] = useState('');
  const [reference, setReference] = useState('');
  const [reason, setReason] = useState('');

  const dismissing = mode === 'dismiss';
  const invalid = dismissing ? reason.trim().length < MIN_DISMISS : text.trim().length === 0;

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (invalid || busy) return;
    const ok = dismissing
      ? await onDismiss(questionId, reason.trim(), who.trim() || undefined)
      : await onAnswer({
          questionId,
          text: text.trim(),
          source,
          ...(who.trim() ? { who: who.trim() } : {}),
          ...(reference.trim() ? { reference: reference.trim() } : {})
        });
    if (ok) {
      setText('');
      setReason('');
      setReference('');
    }
  };

  return (
    <form className={styles.form} aria-labelledby={headingId} onSubmit={(event) => void submit(event)} noValidate>
      <h3 id={headingId} className={styles.formTitle}>
        {dismissing ? `Dispensar a pergunta ${number}` : `Responder a pergunta ${number}`}
      </h3>
      {dismissing ? (
        <InputField
          label="Motivo para dispensar"
          helperText={`Explique por que a informação não é necessária. Ao menos ${MIN_DISMISS} caracteres; fica registrado.`}
          multiline
          minRows={2}
          fullWidth
          value={reason}
          onChange={(event) => setReason(event.target.value)}
          disabled={busy}
          required
        />
      ) : (
        <>
          <InputField
            label="Resposta"
            helperText="Escreva o que foi decidido ou informado. Não cole senhas nem chaves."
            multiline
            minRows={3}
            fullWidth
            value={text}
            onChange={(event) => setText(event.target.value)}
            disabled={busy}
            required
          />
          <SelectInput
            label="De onde vem a informação"
            fullWidth
            value={source}
            onChange={(event) => setSource(String(event.target.value) as ReadinessSource)}
            disabled={busy}
            options={SOURCE_OPTIONS.map((value) => ({ label: OWNER_LABEL[value] ?? value, value }))}
          />
          <InputField
            label="Link ou documento (opcional)"
            fullWidth
            value={reference}
            onChange={(event) => setReference(event.target.value)}
            disabled={busy}
          />
        </>
      )}
      <InputField
        label="Quem respondeu (opcional)"
        helperText="Nome ou área, como você quiser registrar. O Spock não confere."
        fullWidth
        value={who}
        onChange={(event) => setWho(event.target.value)}
        disabled={busy}
      />
      <div className={styles.actions}>
        <Button type="submit" variant="contained" disabled={busy || invalid}>
          {busy ? 'Registrando…' : dismissing ? 'Dispensar com este motivo' : 'Registrar resposta'}
        </Button>
        {dismissable ? (
          <Button
            type="button"
            variant="text"
            disabled={busy}
            onClick={() => setMode(dismissing ? 'answer' : 'dismiss')}
          >
            {dismissing ? 'Voltar para responder' : 'Dispensar a pergunta'}
          </Button>
        ) : null}
      </div>
    </form>
  );
}
