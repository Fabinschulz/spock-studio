import type { EngineClient } from '@/shared/api';
import { EmptyState, InlineNotice, InputField, PageSection, ResourceView, SelectInput } from '@/shared/components';
import { useAction } from '@/shared/hooks';
import { pathTo } from '@/shared/routing';
import type { AssessmentExecution, Publication, PublicationTarget } from '@/shared/schema';
import { Button, Checkbox } from '@mariliz/ui-kit';
import { useState } from 'react';

import { scenarioStateLabel } from '../../domain/labels';
import { screenshotsOf } from '../../domain/evidence';
import {
  EMPTY_DRAFT,
  canBeDefect,
  draftProblem,
  formatBytes,
  imageTarget,
  isPreview,
  type PublicationDraft
} from '../../domain/publication';
import { useExecution, usePublicationTargets, usePublications } from '../../hooks/use-assessments';
import { confirmPublication, previewPublication } from '../../service/assessment-api';
import styles from './report.module.scss';
import commonStyles from '../common/common.module.scss';
import { PublicationView } from './publication-view';

interface PublicationPanelProps {
  client: EngineClient;
  projectId: string;
  assessmentId: string;
}

type Scenario = AssessmentExecution['scenarios'][number];

const noSpell = { spellCheck: false } as const;

interface FormProps {
  targets: PublicationTarget[];
  scenarios: Scenario[];
  draft: PublicationDraft;
  onChange: (draft: PublicationDraft) => void;
}

const toggle = (list: string[], value: string, on: boolean): string[] =>
  on ? [...list.filter((item) => item !== value), value] : list.filter((item) => item !== value);

function PublicationForm({ targets, scenarios, draft, onChange }: FormProps) {
  const target = targets.find((item) => item.integrationId === draft.integrationId);
  const writable = target?.writable === true;
  const defects = scenarios.filter(canBeDefect);
  const shots = scenarios.flatMap((scenario) => screenshotsOf(scenario).map((shot) => ({ scenario, shot })));

  return (
    <div className={commonStyles.fields}>
      {targets.length > 1 ? (
        <SelectInput
          label="Jira onde publicar"
          fullWidth
          value={draft.integrationId}
          onChange={(event) => onChange({ ...draft, integrationId: String(event.target.value) })}
          options={targets.map((item) => ({
            label: `${item.connectionName}, projeto ${item.projectKey}`,
            value: item.integrationId
          }))}
        />
      ) : target ? (
        <p className={commonStyles.muted}>
          {`Destino: ${target.connectionName}, ${target.site}, projeto ${target.projectKey} (${target.projectName}).`}
        </p>
      ) : null}

      {target && !writable ? (
        <InlineNotice tone="warning">
          {target.reason ??
            `Esta conexão não escreve no Jira. Para publicar, use um token com o escopo ${target.requiredScopes.join(' e ')}.`}
        </InlineNotice>
      ) : null}
      {target && writable ? (
        <p className={commonStyles.muted}>
          {`O Spock só descobre se o token pode escrever quando você confirma o envio. Para publicar, o token precisa do escopo ${target.requiredScopes.join(' e ')}.`}
        </p>
      ) : null}

      <Checkbox
        label="Comentar o resumo da avaliação numa tarefa"
        checked={draft.summary}
        disabled={!writable}
        onChange={(_, checked) => onChange({ ...draft, summary: checked })}
      />
      {draft.summary ? (
        <InputField
          label="Tarefa que recebe o comentário"
          value={draft.taskKey}
          disabled={!writable}
          helperText="A chave da tarefa no Jira, por exemplo APP-12."
          onChange={(event) => onChange({ ...draft, taskKey: event.target.value })}
          slotProps={{ htmlInput: { ...noSpell, placeholder: 'APP-12' } }}
        />
      ) : null}

      <fieldset className={styles.publicationGroup}>
        <legend>Abrir um item no Jira para cada cenário que não passou</legend>
        {defects.length === 0 ? (
          <p className={commonStyles.muted}>Todos os cenários passaram: não há defeito a reportar.</p>
        ) : (
          defects.map((scenario) => (
            <Checkbox
              key={scenario.scenarioId}
              label={`${scenario.title} (${scenarioStateLabel(scenario.state)})`}
              checked={draft.defects.includes(scenario.scenarioId)}
              disabled={!writable}
              onChange={(_, checked) =>
                onChange({ ...draft, defects: toggle(draft.defects, scenario.scenarioId, checked) })
              }
            />
          ))
        )}
      </fieldset>
      {draft.defects.length > 0 ? (
        <InputField
          label="Tipo do item novo"
          value={draft.issueType}
          disabled={!writable}
          helperText="Como o projeto chama o tipo, por exemplo Bug ou Defeito."
          onChange={(event) => onChange({ ...draft, issueType: event.target.value })}
          slotProps={{ htmlInput: noSpell }}
        />
      ) : null}

      {shots.length > 0 ? (
        <fieldset className={styles.publicationGroup}>
          <legend>Anexar imagens da tela</legend>
          <p className={commonStyles.muted}>
            Nenhuma imagem é enviada sem você marcar. A imagem mostra a tela como estava no teste, inclusive valores que
            a aplicação exibia: confira antes de anexar. Ela vai para o item do cenário, ou para o comentário do resumo.
          </p>
          {shots.map(({ scenario, shot }) => {
            const where = imageTarget(draft, scenario.scenarioId);
            return (
              <Checkbox
                key={shot.file}
                label={`${scenario.title}, depois do passo ${shot.stepIndex + 1} (${formatBytes(shot.bytes)})${
                  draft.images.includes(shot.file) && where
                    ? `, vai para ${where === 'defect' ? 'o item do cenário' : 'o resumo'}`
                    : ''
                }`}
                checked={draft.images.includes(shot.file)}
                disabled={!writable}
                onChange={(_, checked) => onChange({ ...draft, images: toggle(draft.images, shot.file, checked) })}
              />
            );
          })}
        </fieldset>
      ) : null}
    </div>
  );
}

/**
 * Publicar o resultado no Jira: a pessoa escolhe o que sai, vê a prévia com o texto exato e só então confirma. A confirmação
 * vale para aquela prévia: qualquer mudança na escolha a descarta, e confirmar de novo exige outra prévia. O que foi
 * enviado, e o que o Jira devolveu, fica no histórico da avaliação.
 */
export function PublicationPanel({ client, projectId, assessmentId }: PublicationPanelProps) {
  const targets = usePublicationTargets(client, projectId);
  const execution = useExecution(client, projectId, assessmentId);
  const history = usePublications(client, projectId, assessmentId);
  const [draft, setDraft] = useState<PublicationDraft>(EMPTY_DRAFT);
  const [current, setCurrent] = useState<Publication | null>(null);
  const previewing = useAction(() => undefined);
  const confirming = useAction(history.reload);

  const scenarios = execution.status === 'ready' ? (execution.value.execution?.scenarios ?? []) : [];
  const targetList = targets.status === 'ready' ? targets.value : [];
  const effective: PublicationDraft = {
    ...draft,
    integrationId:
      draft.integrationId || (targetList.find((item) => item.writable) ?? targetList[0])?.integrationId || ''
  };
  const target = targetList.find((item) => item.integrationId === effective.integrationId);
  const problem = draftProblem(effective, scenarios);

  // O que a pessoa está vendo é o que será enviado: mexer na escolha descarta a prévia em vez de deixar uma prévia velha confirmável.
  const change = (next: PublicationDraft) => {
    setDraft(next);
    setCurrent((shown) => (shown && isPreview(shown) ? null : shown));
  };

  const preview = async () => {
    let made: Publication | null = null;
    await previewing.run(async () => {
      made = await previewPublication(client, projectId, assessmentId, {
        integrationId: effective.integrationId,
        taskKey: effective.taskKey.trim(),
        summary: effective.summary,
        defectScenarioIds: effective.defects,
        issueType: effective.issueType.trim(),
        imageFiles: effective.images
      });
    }, 'Não foi possível montar a prévia.');
    if (made) setCurrent(made);
  };

  const confirm = async (publication: Publication) => {
    let done: Publication | null = null;
    const ok = await confirming.run(async () => {
      done = await confirmPublication(client, projectId, assessmentId, publication);
    }, 'Não foi possível publicar.');
    // Recusa do motor (a prévia mudou, já foi usada): a prévia não vale mais e uma nova precisa ser pedida. Falha do Jira não cai aqui:
    // ela volta como publicação com o motivo, e a tela a mostra com o texto que ia sair.
    setCurrent(ok ? done : null);
  };

  return (
    <PageSection
      title="Publicar no Jira"
      description="Nada é enviado antes de você ver a prévia e confirmar. O texto passa por um filtro que omite chaves e senhas, e a senha de teste nunca é enviada."
    >
      <div className={commonStyles.stack}>
        <ResourceView resource={targets} loading="Lendo os destinos…" fallbackError="Não foi possível ler os destinos.">
          {(list) =>
            list.length === 0 ? (
              <EmptyState
                title="Nenhum Jira vinculado"
                action={
                  <Button type="button" variant="outlined" size="small" href={pathTo('integrations')}>
                    Abrir Conexões › Serviços
                  </Button>
                }
              >
                Vincule um Jira em Serviços para publicar o resultado desta avaliação.
              </EmptyState>
            ) : (
              <>
                <PublicationForm targets={list} scenarios={scenarios} draft={effective} onChange={change} />
                {problem ? <p className={commonStyles.muted}>{problem}</p> : null}
                {previewing.error ? <InlineNotice tone="danger">{previewing.error}</InlineNotice> : null}
                <div className={commonStyles.actions}>
                  <Button
                    type="button"
                    variant="outlined"
                    disabled={previewing.busy || confirming.busy || problem !== null || target?.writable !== true}
                    onClick={() => void preview()}
                  >
                    {previewing.busy ? 'Montando a prévia…' : 'Ver a prévia'}
                  </Button>
                </div>
              </>
            )
          }
        </ResourceView>

        {confirming.error ? <InlineNotice tone="danger">{confirming.error}</InlineNotice> : null}
        {current ? (
          <>
            <PublicationView
              publication={current}
              heading={isPreview(current) ? 'Prévia do que será enviado' : 'Resultado da publicação'}
            />
            {isPreview(current) ? (
              <div className={commonStyles.actions}>
                <Button
                  type="button"
                  variant="contained"
                  disabled={confirming.busy}
                  onClick={() => void confirm(current)}
                >
                  {confirming.busy ? 'Publicando…' : 'Confirmar e publicar no Jira'}
                </Button>
                <Button type="button" variant="text" disabled={confirming.busy} onClick={() => setCurrent(null)}>
                  Descartar a prévia
                </Button>
              </div>
            ) : null}
          </>
        ) : null}

        <ResourceView
          resource={history}
          loading="Lendo o histórico de publicações…"
          fallbackError="Não foi possível ler o histórico de publicações."
        >
          {(records) => {
            const past = records.filter((record) => record.id !== current?.id && !isPreview(record)).reverse();
            return (
              <section className={commonStyles.stack} aria-label="Histórico de publicações">
                <h3 className={styles.publicationHeading}>Histórico de publicações</h3>
                {past.length === 0 ? (
                  <p className={commonStyles.muted}>Nenhuma publicação anterior desta avaliação.</p>
                ) : (
                  past.map((record) => (
                    <PublicationView key={record.id} publication={record} heading={`Publicação ${record.id}`} />
                  ))
                )}
              </section>
            );
          }}
        </ResourceView>
      </div>
    </PageSection>
  );
}
