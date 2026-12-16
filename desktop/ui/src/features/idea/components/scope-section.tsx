import { InputField, PageSection, Radio } from '@/shared/components';
import type { ProjectScope } from '@/shared/schema';
import { SelectField } from '@mariliz/ui-kit';
import { useId } from 'react';

import styles from '../idea-page.module.scss';
import {
  API_KIND_LABELS,
  CREATE_LABELS,
  describeScope,
  MAX_LOCATION,
  MAX_SUMMARY,
  WHERE_LABELS,
  type ApiChoice,
  type CreateChoice,
  type ScopeForm,
  type ScopeValidation,
  type WhereChoice
} from '../scope-form';

const LOCATION_LABELS = {
  local: {
    label: 'Pasta do backend existente',
    hint: 'O caminho da pasta no seu computador, por exemplo C:\\codigo\\api-pedidos.'
  },
  repository: {
    label: 'Repositório do sistema existente',
    hint: 'O endereço git, por exemplo https://github.com/loja-nova/api-pedidos.git. Sem usuário, senha nem token.'
  },
  openapi: {
    label: 'Endereço do Swagger/OpenAPI',
    hint: 'O endereço do contrato da API, por exemplo https://api-pedidos.exemplo.com/swagger/v1/swagger.json.'
  }
} as const;

interface ScopeSectionProps {
  form: ScopeForm;
  validation: ScopeValidation;
  /** Projetos já autorizados no Spock que podem servir de referência visual. */
  references: string[];
  disabled: boolean;
  onChange: (changes: Partial<ScopeForm>) => void;
}

/**
 * O que o Spock deve criar, perguntado antes da especificação. Sem isto o modelo propunha um backend novo para quem só queria o
 * frontend de uma API que já existe: o escopo guia o prompt, as verificações e o esqueleto.
 */
export function ScopeSection({ form, validation, references, disabled, onChange }: ScopeSectionProps) {
  const id = useId();
  const { errors, missing } = validation;
  const needsApi = form.api !== '' && form.api !== 'none';
  const location = needsApi ? LOCATION_LABELS[form.api as 'local' | 'repository' | 'openapi'] : null;

  return (
    <PageSection title="Escopo do projeto">
      <div className={styles.scope}>
        <p className={styles.note}>
          Responda antes de gerar: o Spock cria só o que o escopo manda, e o que já existe entra como sistema a
          integrar.
        </p>

        <fieldset className={styles.choices} aria-describedby={`${id}-create-hint`}>
          <legend>1. O que o Spock deve criar?</legend>
          {(['frontend', 'backend', 'both'] as const).map((value) => (
            <Radio
              key={value}
              name={`${id}-create`}
              value={value}
              checked={form.create === value}
              disabled={disabled}
              onChange={() => onChange({ create: value as CreateChoice })}
              label={CREATE_LABELS[value]}
            />
          ))}
          <p id={`${id}-create-hint`} className={styles.note}>
            Se o backend já existe, escolha &quot;Só o frontend&quot;: o Spock não cria outro.
          </p>
        </fieldset>

        <fieldset className={styles.choices} aria-describedby={`${id}-api-hint`}>
          <legend>2. Já existe um sistema ou API para integrar?</legend>
          <Radio
            name={`${id}-api`}
            value="none"
            checked={form.api === 'none'}
            disabled={disabled}
            onChange={() => onChange({ api: 'none' as ApiChoice })}
            label="Não"
          />
          {(['local', 'repository', 'openapi'] as const).map((value) => (
            <Radio
              key={value}
              name={`${id}-api`}
              value={value}
              checked={form.api === value}
              disabled={disabled}
              onChange={() => onChange({ api: value })}
              label={`Sim: ${API_KIND_LABELS[value].toLowerCase()}`}
            />
          ))}
          <p
            id={`${id}-api-hint`}
            className={errors.api ? styles.error : styles.note}
            role={errors.api ? 'alert' : undefined}
          >
            {errors.api ??
              'Com só o frontend, a resposta é obrigatória: o frontend chama a API que já existe. Ao escolher "Sim", os campos do endereço e de "O que esse sistema faz" aparecem logo abaixo.'}
          </p>
        </fieldset>

        {location ? (
          <>
            <InputField
              label={location.label}
              fullWidth
              value={form.location}
              disabled={disabled}
              error={Boolean(errors.location)}
              onChange={(event) => onChange({ location: event.target.value })}
              helperText={errors.location ?? location.hint}
              slotProps={{ htmlInput: { maxLength: MAX_LOCATION, spellCheck: false } }}
            />
            <InputField
              label="O que esse sistema faz (opcional)"
              fullWidth
              value={form.summary}
              disabled={disabled}
              onChange={(event) => onChange({ summary: event.target.value })}
              helperText="Uma frase ajuda o modelo a não inventar o contrato da API."
              slotProps={{ htmlInput: { maxLength: MAX_SUMMARY } }}
            />
          </>
        ) : null}

        <fieldset className={styles.choices}>
          <legend>3. Onde o código do projeto vive?</legend>
          {(['local', 'existing-remote', 'new-remote'] as const).map((value) => (
            <Radio
              key={value}
              name={`${id}-where`}
              value={value}
              checked={form.where === value}
              disabled={disabled}
              onChange={() => onChange({ where: value as WhereChoice })}
              label={WHERE_LABELS[value]}
            />
          ))}
        </fieldset>
        {form.where === 'existing-remote' ? (
          <InputField
            label="Endereço do repositório"
            fullWidth
            value={form.repositoryUrl}
            disabled={disabled}
            error={Boolean(errors.repositoryUrl)}
            onChange={(event) => onChange({ repositoryUrl: event.target.value })}
            helperText={errors.repositoryUrl ?? 'O Spock só registra o endereço: ele não clona nem acessa a rede.'}
            slotProps={{ htmlInput: { maxLength: MAX_LOCATION, spellCheck: false } }}
          />
        ) : null}

        {references.length > 0 ? (
          <>
            <SelectField
              label="4. Projeto de referência visual (opcional)"
              fullWidth
              value={form.reference}
              disabled={disabled}
              onChange={(event) => onChange({ reference: String(event.target.value) })}
              options={[{ label: 'Nenhum', value: '' }, ...references.map((name) => ({ label: name, value: name }))]}
            />
            <p className={styles.note}>
              Um projeto já autorizado no Spock: o agente lê as cores e os raios dele em vez de escolher outros.
            </p>
          </>
        ) : null}

        {missing.length > 0 ? (
          <p className={styles.note} role="status">
            Para gerar, falta responder: {missing.join('; ')}.
          </p>
        ) : null}
      </div>
    </PageSection>
  );
}

/** O escopo decidido, no topo das etapas seguintes. */
export function ScopeSummary({ scope }: { scope: ProjectScope }) {
  return (
    <PageSection title="Escopo do projeto">
      <ul className={styles.list} aria-label="Escopo decidido">
        {describeScope(scope).map((line) => (
          <li key={line}>{line}</li>
        ))}
      </ul>
    </PageSection>
  );
}
