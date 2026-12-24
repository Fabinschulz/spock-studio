import { InputField } from '@/shared/components';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import shared from '../modernization/modernization.module.scss';
import {
  PARITY_REASON_MAX,
  VERDICT,
  declarationSentence,
  reasonRequired,
  type DeclarationSubject
} from '../../domain/parity';
import styles from './parity.module.scss';

interface ParityDeclareFormProps {
  subject: DeclarationSubject;
  busy: boolean;
  onSubmit: (reason: string) => void;
  onCancel: () => void;
}

/**
 * A confirmação de uma declaração. Escolher o veredicto não grava nada: a pessoa lê o que vai ser gravado, escreve o motivo
 * (obrigatório quando a declaração tira a funcionalidade da conta) e só então confirma. A declaração não se edita depois.
 */
export function ParityDeclareForm({ subject, busy, onSubmit, onCancel }: ParityDeclareFormProps) {
  const [reason, setReason] = useState('');
  const required = reasonRequired(subject.verdict);
  const missing = required && reason.trim() === '';

  return (
    <form
      className={styles.declare}
      aria-label="Confirmar a declaração"
      onSubmit={(event) => {
        event.preventDefault();
        if (!missing) onSubmit(reason);
      }}
    >
      <p className={styles.reason}>
        {VERDICT[subject.verdict].action}: {declarationSentence(subject)}
      </p>
      <p className={shared.lead}>
        A declaração fica gravada em seu nome, com a data, e não pode ser editada nem apagada. Para mudar de ideia,
        declare de novo o mesmo assunto: a anterior continua no histórico. A sua declaração vence a evidência lida, que
        continua listada.
      </p>
      <InputField
        label={required ? 'Motivo' : 'Motivo (opcional)'}
        helperText={
          required
            ? 'Obrigatório: o que substitui a funcionalidade, ou por que ela não se aplica ao destino.'
            : 'O que tiver cara de segredo é trocado por uma marca antes de gravar.'
        }
        multiline
        minRows={2}
        fullWidth
        required={required}
        disabled={busy}
        value={reason}
        onChange={(event) => setReason(event.target.value)}
        slotProps={{ htmlInput: { maxLength: PARITY_REASON_MAX } }}
      />
      <div className={shared.decideActions}>
        <Button type="submit" variant="contained" disabled={busy || missing}>
          {busy ? 'Gravando…' : 'Gravar declaração'}
        </Button>
        <Button type="button" variant="outlined" color="inherit" disabled={busy} onClick={onCancel}>
          Cancelar
        </Button>
      </div>
    </form>
  );
}
