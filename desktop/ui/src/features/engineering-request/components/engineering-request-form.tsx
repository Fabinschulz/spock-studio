import type { McpStatus } from '@/features/agents';
import { zodResolver } from '@hookform/resolvers/zod';
import { Button, CheckboxFormField, FormProvider, TextFormField, Tooltip, useFormContext } from '@mariliz/ui-kit';

import { AppIcon, Disclosure, InlineNotice, PrimaryActionFooter, Term } from '@/shared/components';
import { readHandoff, readHandoffTaskType } from '@/shared/routing';
import { useId, useMemo, type ReactNode } from 'react';
import { useLocation } from 'react-router';

import {
  engineeringRequestFormDefaults,
  engineeringRequestFormSchema,
  type EngineeringRequestFormValues
} from '../domain/form-schema';
import { GOAL_EXAMPLES, optionsSummary } from '../domain/goal-examples';
import styles from '../engineering-request-page.module.scss';
import { AiConnections } from './ai-connections';

interface EngineeringRequestFormProps {
  busy: boolean;
  error: string | null;
  /** Há modelo configurado? `null` até o motor responder. */
  modelConfigured: boolean | null;
  /** A ferramenta de IA da pessoa está ligada ao Spock neste projeto? É outra conexão que o modelo do motor. */
  mcp: McpStatus;
  onSubmit: (values: EngineeringRequestFormValues) => Promise<void>;
  reviewing: boolean;
  onReview: (goal: string) => void;
}

/** Um bloco do formulário: ícone, título, se é obrigatório ou opcional, e uma frase do que ele decide. */
function Block({
  icon,
  title,
  tag,
  hint,
  children
}: {
  icon: ReactNode;
  title: string;
  tag: 'required' | 'optional';
  hint: ReactNode;
  children: ReactNode;
}) {
  const titleId = useId();
  return (
    <section className={styles.block} aria-labelledby={titleId}>
      <div className={styles.blockHead}>
        <span className={styles.blockIcon} aria-hidden="true">
          {icon}
        </span>
        <h2 id={titleId} className={styles.blockTitle}>
          {title}
        </h2>
        <span className={tag === 'required' ? styles.required : styles.optional}>
          {tag === 'required' ? 'Obrigatório' : 'Opcional'}
        </span>
      </div>
      <p className={styles.blockHint}>{hint}</p>
      {children}
    </section>
  );
}

/** Os exemplos só aparecem com o campo vazio: escolher um nunca apaga o que a pessoa já escreveu. */
function GoalExamples() {
  const { watch, setValue } = useFormContext();
  const goal = String(watch('goal') ?? '');
  if (goal.trim().length > 0) return null;
  return (
    <div className={styles.examples} role="group" aria-label="Exemplos de objetivo">
      <span className={styles.examplesLabel}>Comece por um exemplo:</span>
      {GOAL_EXAMPLES.map((example) => (
        <Button
          key={example}
          type="button"
          variant="outlined"
          color="inherit"
          size="small"
          className={styles.example}
          onClick={() => setValue('goal', example, { shouldValidate: true, shouldDirty: true })}
        >
          {example}
        </Button>
      ))}
    </div>
  );
}

/** O que a pessoa precisa saber antes de marcar: o que sai do computador, para onde, e o que o motor faz para limitar. */
export function ModelOption({ configured }: { configured: boolean | null }) {
  return (
    <div className={styles.model}>
      <CheckboxFormField
        name="useModel"
        label="Usar o modelo de IA no planejamento e na análise"
        disabled={configured !== true}
        description="Opcional. Exige modelo em Conexões › Modelos de IA. Sem marcar, nada sai do seu computador."
      />
      <Disclosure summary="O que sai do computador ao usar o modelo">
        <p className={styles.privacy}>
          Se marcado, o pedido e os trechos do projeto recuperados para ele são enviados ao provedor do modelo
          configurado em Conexões › Modelos de IA, com segredos removidos antes. O gasto é limitado ao{' '}
          <Term id="token">teto de tokens</Term> por execução, que você ajusta em Conexões › Modelos de IA, e o Spock
          Studio o contabiliza.
        </p>
      </Disclosure>
    </div>
  );
}

export function RequestOptions() {
  const { watch } = useFormContext();
  const summary = optionsSummary({
    impact: Boolean(watch('impact')),
    requiresApproval: Boolean(watch('requiresApproval'))
  });
  return (
    <Disclosure summary={`Opções do pedido${summary ? ` · ${summary}` : ''}`}>
      <div className={styles.options}>
        <CheckboxFormField
          name="impact"
          label="Incluir análise de impacto técnico"
          description="Lista o que a mudança afeta no código, nos contratos e nos testes."
        />
        <CheckboxFormField
          name="requiresApproval"
          label="Pausar para aprovação antes de concluir"
          description="A execução para no fim e espera a sua decisão na tela de acompanhamento."
        />
      </div>
    </Disclosure>
  );
}

const OUTCOME: readonly { icon: ReactNode; text: string }[] = [
  { icon: <AppIcon name="run" size="inherit" />, text: 'O motor planeja e analisa fora do repositório.' },
  { icon: <AppIcon name="show" size="inherit" />, text: 'Você acompanha cada etapa na tela de execução.' },
  { icon: <AppIcon name="safe" size="inherit" />, text: 'Nada é gravado no repositório sem a sua aprovação.' }
];

function RequestOutcome() {
  return (
    <div className={styles.outcome}>
      <h2 className={styles.outcomeTitle}>O que acontece ao iniciar</h2>
      <ul className={styles.outcomeList}>
        {OUTCOME.map((item) => (
          <li key={item.text}>
            <span aria-hidden="true">{item.icon}</span>
            {item.text}
          </li>
        ))}
      </ul>
    </div>
  );
}

function FormActions({
  busy,
  reviewing,
  onReview
}: {
  busy: boolean;
  reviewing: boolean;
  onReview: (goal: string) => void;
}) {
  const { submitting, isValid, getValues } = useFormContext();
  const starting = busy || submitting;
  const disabled = starting || !isValid;

  return (
    <PrimaryActionFooter hint={isValid ? undefined : 'Descreva o objetivo para iniciar ou revisar o pedido.'}>
      <Tooltip
        title="Mostra o que iria ao modelo e quanto custaria, sem iniciar nada."
        disabled={disabled || reviewing}
      >
        <Button
          type="button"
          variant="outlined"
          color="inherit"
          startIcon={<AppIcon name="search" size="sm" />}
          disabled={disabled || reviewing}
          onClick={() => onReview(String(getValues('goal')).trim())}
        >
          {reviewing ? 'Revisando…' : 'Revisar contexto'}
        </Button>
      </Tooltip>
      <Button type="submit" variant="contained" startIcon={<AppIcon name="run" size="sm" />} disabled={disabled}>
        {starting ? 'Iniciando…' : 'Iniciar pedido'}
      </Button>
    </PrimaryActionFooter>
  );
}

export function EngineeringRequestForm({
  busy,
  error,
  modelConfigured,
  mcp,
  onSubmit,
  reviewing,
  onReview
}: EngineeringRequestFormProps) {
  const { state } = useLocation();
  // Quem chegou pela entrada de pedidos já escreveu o objetivo: ele vem preenchido, e nada começa sem o clique.
  const defaults = useMemo(
    () => ({
      ...engineeringRequestFormDefaults,
      goal: readHandoff(state) ?? engineeringRequestFormDefaults.goal,
      taskType: readHandoffTaskType(state) ?? undefined
    }),
    [state]
  );

  return (
    <FormProvider<EngineeringRequestFormValues>
      defaultValues={defaults}
      resolver={zodResolver(engineeringRequestFormSchema)}
      onSubmit={onSubmit}
    >
      <div className={styles.form}>
        <Block
          icon={<AppIcon name="goal" size="inherit" />}
          title="Objetivo"
          tag="required"
          hint="Diga o que precisa mudar ou ser analisado, e onde. Quanto mais concreto, melhor o planejamento."
        >
          <TextFormField
            name="goal"
            label="Objetivo"
            placeholder="Ex.: descrever impacto de alterar o contrato de autenticação"
            multiline
            minRows={4}
            fullWidth
            required
            helperText="Uma ou duas frases bastam. O pedido começa quando o objetivo estiver descrito."
          />
          <GoalExamples />
        </Block>

        <Block
          icon={<AppIcon name="intelligence" size="inherit" />}
          title="IA no planejamento"
          tag="optional"
          hint="São duas conexões diferentes, e nenhuma é obrigatória: ligar a sua ferramenta ao Spock não configura o modelo que o motor usa para planejar, e o contrário também."
        >
          <AiConnections mcp={mcp} modelConfigured={modelConfigured} />
          <ModelOption configured={modelConfigured} />
        </Block>

        <RequestOptions />

        {error ? (
          <InlineNotice tone="danger" title="Não foi possível iniciar">
            <p className={styles.noticeBody}>{error}</p>
            <p className={styles.noticeBody}>
              O objetivo e as opções continuam aqui: corrija o que for preciso e tente de novo.
            </p>
          </InlineNotice>
        ) : null}

        <RequestOutcome />
        <FormActions busy={busy} reviewing={reviewing} onReview={onReview} />
      </div>
    </FormProvider>
  );
}
