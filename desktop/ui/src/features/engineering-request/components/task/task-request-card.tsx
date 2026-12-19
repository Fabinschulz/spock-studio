import { zodResolver } from '@hookform/resolvers/zod';
import { Button, FormProvider, PlayIcon, SearchIcon, TextFormField, useFormContext } from '@mariliz/ui-kit';

import { useModelConfigured } from '@/features/settings';
import type { EngineClient } from '@/shared/api';
import { InlineNotice, SurfaceCard } from '@/shared/components/ui';
import { useId, useMemo } from 'react';

import {
  engineeringRequestFormDefaults,
  engineeringRequestFormSchema,
  type EngineeringRequestFormValues
} from '../../domain/form-schema';
import type { TaskRequestDraft } from '../../domain/task-request';
import { useContextReview } from '../../hooks/use-context-review';
import { useStartEngineeringRequest, type StartedRequest } from '../../hooks/use-start-engineering-request';
import { ContextReviewPanel } from '../context/context-review-panel';
import { ModelOption, RequestOptions } from '../options/compact-request-options';
import styles from './task-request-card.module.scss';

interface TaskRequestCardProps {
  client: EngineClient;
  projectId: string;
  draft: TaskRequestDraft;
  onStarted: (started: StartedRequest) => void;
  onClose: () => void;
  /** O pedido ficou grande para a tela: abre o formulário completo, com o objetivo que já está aqui. */
  onOpenFullForm: (goal: string) => void;
}

function Actions({
  busy,
  reviewing,
  onReview,
  onClose,
  onOpenFullForm
}: {
  busy: boolean;
  reviewing: boolean;
  onReview: (goal: string) => void;
  onClose: () => void;
  onOpenFullForm: (goal: string) => void;
}) {
  const { submitting, isValid, getValues } = useFormContext();
  const starting = busy || submitting;
  const disabled = starting || !isValid;
  const goal = () => String(getValues('goal')).trim();
  return (
    <div className={styles.actions}>
      <Button type="submit" variant="contained" startIcon={<PlayIcon aria-hidden="true" />} disabled={disabled}>
        {starting ? 'Iniciando…' : 'Iniciar pedido'}
      </Button>
      <Button
        type="button"
        variant="outlined"
        color="inherit"
        startIcon={<SearchIcon aria-hidden="true" />}
        disabled={disabled || reviewing}
        onClick={() => onReview(goal())}
      >
        {reviewing ? 'Revisando…' : 'Revisar contexto'}
      </Button>
      <Button type="button" variant="text" onClick={() => onOpenFullForm(goal())}>
        Mais opções
      </Button>
      <Button type="button" variant="text" onClick={onClose}>
        Fechar
      </Button>
    </div>
  );
}

/**
 * O pedido de engenharia de uma tarefa escolhida na lista, na própria conversa: o objetivo já vem escrito, a pessoa confere,
 * revisa o contexto se quiser e inicia. Nada começa sem o clique, e o que sai do computador é o mesmo do formulário completo.
 */
export function TaskRequestCard({
  client,
  projectId,
  draft,
  onStarted,
  onClose,
  onOpenFullForm
}: TaskRequestCardProps) {
  const titleId = useId();
  const { submit, busy, error } = useStartEngineeringRequest(client, projectId, onStarted, draft.bootId);
  const modelConfigured = useModelConfigured(client);
  const context = useContextReview(client, projectId);
  const defaults = useMemo(
    () => ({ ...engineeringRequestFormDefaults, goal: draft.goal, taskType: draft.taskType }),
    [draft]
  );

  return (
    <SurfaceCard as="section" aria-labelledby={titleId} className={styles.card}>
      <div className={styles.head}>
        <h2 id={titleId} className={styles.title}>
          Pedido de engenharia
        </h2>
      </div>
      <p className={styles.hint}>
        O Spock descobre o projeto e analisa o impacto fora do repositório. Nada é gravado sem a sua aprovação na
        execução.
      </p>
      <FormProvider<EngineeringRequestFormValues>
        defaultValues={defaults}
        resolver={zodResolver(engineeringRequestFormSchema)}
        onSubmit={submit}
      >
        <TextFormField name="goal" label="Objetivo" multiline minRows={3} fullWidth required />
        <ModelOption configured={modelConfigured} />
        <RequestOptions />
        {error ? (
          <InlineNotice tone="danger" title="Não foi possível iniciar">
            <p>{error}</p>
            <p>O objetivo e as opções continuam aqui: corrija o que for preciso e tente de novo.</p>
          </InlineNotice>
        ) : null}
        <Actions
          busy={busy}
          reviewing={context.state.status === 'loading'}
          onReview={(goal) => void context.review(goal)}
          onClose={onClose}
          onOpenFullForm={onOpenFullForm}
        />
      </FormProvider>
      <ContextReviewPanel state={context.state} />
    </SurfaceCard>
  );
}
