import { InputField, SelectInput } from '@/shared/components';
import type { PlanStep } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useState, type FormEvent } from 'react';

import {
  A11Y_RULES,
  EMPTY_STEP_DRAFT,
  LOCATOR_KINDS,
  LOCATOR_ROLES,
  PRESS_KEYS,
  RESPONSE_METHODS,
  SECRET_LABELS,
  STEP_KIND_LABELS,
  STEP_KINDS,
  fieldsOf,
  stepFromDraft,
  type StepDraft
} from '../../domain/plan-draft';
import styles from './plan.module.scss';
import commonStyles from '../common/common.module.scss';

interface StepFormProps {
  /** Para o nome acessível dos campos dizer a que cenário o passo vai. */
  scenarioTitle: string;
  onAdd: (step: PlanStep) => void;
  onCancel: () => void;
}

const noSpell = { spellCheck: false } as const;

/** Na tela só se acrescenta chamada de leitura: a escrita precisa ser declarada no cenário, o que é do plano do agente. */
const API_FORM_METHODS = ['GET', 'HEAD'] as const;

const options = (items: readonly string[]) => items.map((item) => ({ label: item, value: item }));

/**
 * Acrescenta um passo ao cenário. O vocabulário é o do motor e é fechado: só aparecem os campos do passo escolhido, e quem
 * confere o resultado é o motor, ao salvar o plano.
 */
export function StepForm({ scenarioTitle, onAdd, onCancel }: StepFormProps) {
  const [draft, setDraft] = useState<StepDraft>(EMPTY_STEP_DRAFT);
  const fields = fieldsOf(draft.kind);
  const set = (change: Partial<StepDraft>) => setDraft((current) => ({ ...current, ...change }));
  const withSecret = fields.secret && draft.secret !== '';

  const ready =
    (!fields.target || draft.value.trim() !== '') &&
    (!fields.path || draft.path.trim() !== '') &&
    (!fields.text || withSecret || draft.text !== '') &&
    (!fields.status || /^[1-5]\d\d$/.test(draft.status));

  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (ready) onAdd(stepFromDraft(draft));
  };

  return (
    <form className={styles.stepForm} onSubmit={submit} aria-label={`Novo passo em ${scenarioTitle}`}>
      <SelectInput
        label="Tipo de passo"
        fullWidth
        value={draft.kind}
        onChange={(event) => set({ kind: String(event.target.value) })}
        options={STEP_KINDS.map((kind) => ({ label: STEP_KIND_LABELS[kind] ?? kind, value: kind }))}
      />
      {fields.target ? (
        <>
          <SelectInput
            label="Como achar o elemento"
            fullWidth
            value={draft.by}
            onChange={(event) => set({ by: String(event.target.value) })}
            options={LOCATOR_KINDS.map((kind) => ({ label: kind.label, value: kind.value }))}
          />
          {draft.by === 'role' ? (
            <SelectInput
              label="Papel do elemento"
              fullWidth
              value={draft.role}
              onChange={(event) => set({ role: String(event.target.value) })}
              options={options(LOCATOR_ROLES)}
            />
          ) : null}
          <InputField
            label={
              draft.by === 'role' ? 'Nome do elemento' : draft.by === 'label' ? 'Rótulo do campo' : 'Identificador'
            }
            fullWidth
            value={draft.value}
            onChange={(event) => set({ value: event.target.value })}
            slotProps={{ htmlInput: noSpell }}
          />
        </>
      ) : null}
      {fields.secret ? (
        <SelectInput
          label="Valor digitado"
          fullWidth
          value={draft.secret}
          onChange={(event) => set({ secret: String(event.target.value) })}
          options={[
            { label: 'Um texto', value: '' },
            ...Object.entries(SECRET_LABELS).map(([value, label]) => ({ label: `Usar ${label}`, value }))
          ]}
        />
      ) : null}
      {fields.text && !withSecret ? (
        draft.kind === 'press' ? (
          <SelectInput
            label="Tecla"
            fullWidth
            value={draft.text}
            onChange={(event) => set({ text: String(event.target.value) })}
            options={[{ label: 'Escolha…', value: '' }, ...options(PRESS_KEYS)]}
          />
        ) : (
          <InputField
            label="Texto"
            fullWidth
            value={draft.text}
            onChange={(event) => set({ text: event.target.value })}
            slotProps={{ htmlInput: noSpell }}
          />
        )
      ) : null}
      {fields.path ? (
        <InputField
          label="Caminho"
          fullWidth
          value={draft.path}
          helperText="A partir da raiz da aplicação, como /pedidos."
          onChange={(event) => set({ path: event.target.value })}
          slotProps={{ htmlInput: { ...noSpell, placeholder: '/pedidos' } }}
        />
      ) : null}
      {fields.method ? (
        <SelectInput
          label="Método"
          fullWidth
          value={draft.method}
          onChange={(event) => set({ method: String(event.target.value) })}
          options={options(draft.kind === 'request' ? API_FORM_METHODS : RESPONSE_METHODS)}
        />
      ) : null}
      {draft.kind === 'request' ? (
        <p className={commonStyles.muted}>
          Chamadas que alteram dados (POST, PUT, PATCH, DELETE) vêm do plano do agente, com a escrita declarada.
        </p>
      ) : null}
      {fields.auth ? (
        <SelectInput
          label="Autenticação da chamada"
          fullWidth
          value={draft.auth}
          onChange={(event) => set({ auth: String(event.target.value) })}
          options={[
            { label: 'Sem autenticação', value: '' },
            { label: 'Básica, com o usuário e a senha de teste', value: 'basic' }
          ]}
        />
      ) : null}
      {fields.rule ? (
        <SelectInput
          label="Regra de acessibilidade"
          fullWidth
          value={draft.rule}
          onChange={(event) => set({ rule: String(event.target.value) })}
          options={[
            { label: 'Todas as regras', value: '' },
            ...A11Y_RULES.map((rule) => ({ label: rule.label, value: rule.value }))
          ]}
        />
      ) : null}
      {fields.status ? (
        <InputField
          label="Código da resposta"
          fullWidth
          value={draft.status}
          onChange={(event) => set({ status: event.target.value })}
          slotProps={{ htmlInput: { ...noSpell, inputMode: 'numeric' } }}
        />
      ) : null}
      <div className={commonStyles.actions}>
        <Button type="button" variant="outlined" size="small" onClick={onCancel}>
          Desistir
        </Button>
        <Button type="submit" variant="contained" size="small" disabled={!ready}>
          Acrescentar passo
        </Button>
      </div>
    </form>
  );
}
