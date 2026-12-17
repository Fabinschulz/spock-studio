import { InputField } from '@/shared/components';

import type { KeyboardEvent } from 'react';

import styles from './request-field.module.scss';

/** O pedido ao agente cabe em até este tanto de caracteres: é o que o motor aceita. */
export const MAX_PROMPT = 8000;

/** Perto do limite o contador muda de cor e o leitor de tela avisa; antes disso ele só informa. */
const NEAR_LIMIT = Math.floor(MAX_PROMPT * 0.9);

const count = (value: number) => value.toLocaleString('pt-BR');

interface RequestFieldProps {
  value: string;
  disabled: boolean;
  onChange: (value: string) => void;
  /** Ctrl+Enter (ou Cmd+Enter) pede o envio, como em qualquer caixa de pedido. */
  onSubmit: () => void;
}

export function RequestField({ value, disabled, onChange, onSubmit }: RequestFieldProps) {
  const nearLimit = value.length >= NEAR_LIMIT;

  const handleKeyDown = (event: KeyboardEvent) => {
    if (event.key === 'Enter' && (event.ctrlKey || event.metaKey)) {
      event.preventDefault();
      onSubmit();
    }
  };

  return (
    <InputField
      label="O que você quer saber"
      placeholder="Ex.: Como funciona a autenticação deste projeto? Quais módulos dependem do serviço de pagamentos?"
      multiline
      minRows={6}
      fullWidth
      value={value}
      disabled={disabled}
      onChange={(event) => onChange(event.target.value)}
      onKeyDown={handleKeyDown}
      helperText={
        <span className={styles.helper}>
          <span>Seja específico: quanto mais claro o pedido, melhor a resposta. A ferramenta usa a conta dela.</span>
          <span className={nearLimit ? styles.nearLimit : styles.counter} role={nearLimit ? 'status' : undefined}>
            {count(value.length)} / {count(MAX_PROMPT)}
          </span>
        </span>
      }
      slotProps={{ htmlInput: { maxLength: MAX_PROMPT } }}
    />
  );
}
