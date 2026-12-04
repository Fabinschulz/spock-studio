import { zodResolver } from '@hookform/resolvers/zod';
import { Button, CheckboxFormField, FormProvider, TextFormField, useFormContext } from '@mariliz/ui-kit';

import { Disclosure, InlineNotice, Term } from '@/shared/components';
import { pathTo, readHandoff } from '@/shared/routing';
import { useMemo } from 'react';
import { useLocation, useNavigate } from 'react-router';

import {
  engineeringRequestFormDefaults,
  engineeringRequestFormSchema,
  type EngineeringRequestFormValues
} from '../domain/form-schema';
import styles from '../engineering-request-page.module.scss';

interface EngineeringRequestFormProps {
  busy: boolean;
  error: string | null;
  /** Há modelo configurado? `null` até o motor responder. */
  modelConfigured: boolean | null;
  onSubmit: (values: EngineeringRequestFormValues) => Promise<void>;
  reviewing: boolean;
  onReview: (goal: string) => void;
}

/** O que a pessoa precisa saber antes de marcar: o que sai do computador, para onde, e o que o motor faz para limitar. */
function ModelOption({ configured }: { configured: boolean | null }) {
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

function FormActions({
  busy,
  reviewing,
  onReview
}: {
  busy: boolean;
  reviewing: boolean;
  onReview: (goal: string) => void;
}) {
  const navigate = useNavigate();
  const { submitting, isValid, getValues } = useFormContext();

  const disabled = busy || submitting || !isValid;

  return (
    <div className={styles.actions}>
      <Button type="submit" variant="contained" disabled={disabled}>
        {busy || submitting ? 'Iniciando…' : 'Iniciar pedido'}
      </Button>
      <Button
        type="button"
        variant="outlined"
        color="inherit"
        disabled={disabled || reviewing}
        onClick={() => onReview(String(getValues('goal')).trim())}
      >
        {reviewing ? 'Revisando…' : 'Revisar contexto'}
      </Button>
      <Button type="button" variant="text" color="inherit" onClick={() => navigate(pathTo('configure'))}>
        Configurar projeto
      </Button>
    </div>
  );
}

export function EngineeringRequestForm({
  busy,
  error,
  modelConfigured,
  onSubmit,
  reviewing,
  onReview
}: EngineeringRequestFormProps) {
  const navigate = useNavigate();
  const { state } = useLocation();
  // Quem chegou pela entrada de pedidos já escreveu o objetivo: ele vem preenchido, e nada começa sem o clique.
  const defaults = useMemo(
    () => ({ ...engineeringRequestFormDefaults, goal: readHandoff(state) ?? engineeringRequestFormDefaults.goal }),
    [state]
  );

  return (
    <FormProvider<EngineeringRequestFormValues>
      defaultValues={defaults}
      resolver={zodResolver(engineeringRequestFormSchema)}
      onSubmit={onSubmit}
    >
      <div className={styles.form}>
        <TextFormField
          name="goal"
          label="Objetivo"
          placeholder="Ex.: descrever impacto de alterar o contrato de autenticação"
          multiline
          minRows={4}
          fullWidth
          required
          helperText="O pedido começa quando o objetivo estiver descrito."
        />

        {modelConfigured === false ? (
          <InlineNotice tone="info" title="Sem modelo de IA configurado">
            <p className={styles.noticeBody}>
              O pedido começa assim mesmo, sem planejamento automático nem análise com modelo, e nada é enviado ao
              provedor.
            </p>
            <Button
              type="button"
              variant="contained"
              size="small"
              onClick={() => navigate(pathTo('connectionsModels'))}
            >
              Configurar modelo
            </Button>
          </InlineNotice>
        ) : null}

        <ModelOption configured={modelConfigured} />

        <Disclosure summary="Opções do pedido">
          <div className={styles.options}>
            <CheckboxFormField name="impact" label="Incluir análise de impacto técnico" />
            <CheckboxFormField name="requiresApproval" label="Pausar para aprovação antes de concluir" />
          </div>
        </Disclosure>

        {error ? (
          <InlineNotice tone="danger" title="Não foi possível iniciar">
            {error}
          </InlineNotice>
        ) : null}

        <FormActions busy={busy} reviewing={reviewing} onReview={onReview} />
      </div>
    </FormProvider>
  );
}
