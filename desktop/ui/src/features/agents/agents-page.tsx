import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { NoProjectState } from '@/features/project-selection';
import {
  Disclosure,
  ErrorState,
  FormSection,
  InlineNotice,
  LoadingState,
  Page,
  PageSection,
  ResourceView,
  SkeletonCards,
  StatusChip,
  SurfaceCard,
  Term
} from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import { pathTo, readHandoff } from '@/shared/routing';
import { runStateLabel } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useMemo, useState, type FormEvent } from 'react';
import { useLocation } from 'react-router';

import styles from './agents-page.module.scss';
import { MAX_PROMPT, RequestField } from './components/request-field';
import { ToolPicker } from './components/tool-picker';
import { describeReadiness } from './domain/tool-view';
import { useAgentRun, type AgentRun } from './hooks/use-agent-run';
import { createAgentApi, type AgentApi } from './service/agent-api';

const FAILURE: Record<string, string> = {
  AGENT_NOT_INSTALLED: 'A ferramenta não foi encontrada neste computador.',
  AGENT_TIMEOUT: 'A ferramenta passou de 10 minutos sem terminar e foi encerrada.',
  AGENT_FAILED: 'A ferramenta terminou com erro. A saída acima mostra o que ela disse; muitas vezes é falta de login.'
};

export function AgentsPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  const api = useMemo(() => createAgentApi(client), [client]);
  if (!project) {
    return (
      <Page
        title="Pedir"
        description="Escolha uma ferramenta de IA deste computador para ler o projeto e responder."
        details="Para ligar o Spock na Cursor, Claude Code ou outra IDE, use a aba Usar na IDE."
        actions={
          <Button type="button" variant="outlined" size="small" href={pathTo('agentsIde')}>
            Usar na IDE
          </Button>
        }
      >
        <NoProjectState />
      </Page>
    );
  }
  return <ProjectAgents key={project.projectId} api={api} project={project} />;
}

function ProjectAgents({ api, project }: { api: AgentApi; project: SelectedProject }) {
  const tools = useAsyncResource(useCallback(() => api.tools(), [api]));
  const { run, start, cancel } = useAgentRun(api);
  const [chosen, setChosen] = useState<string | null>(null);
  const { state } = useLocation();
  const [prompt, setPrompt] = useState(() => readHandoff(state)?.slice(0, MAX_PROMPT) ?? '');
  const busy = run.status === 'starting' || run.status === 'running';
  const chosenName = (tools.status === 'ready' && tools.value.find((tool) => tool.id === chosen)?.name) || null;
  const ready = Boolean(chosen) && prompt.trim().length > 0;

  const send = () => {
    if (!busy && chosen && prompt.trim()) void start(project.projectId, chosen, prompt);
  };

  const submit = (event: FormEvent) => {
    event.preventDefault();
    send();
  };

  return (
    <Page
      title="Pedir"
      description={`Peça a uma ferramenta de IA deste computador que leia ${project.displayName} e responda.`}
      details={
        <>
          Ela trabalha só para leitura: não muda arquivos nem roda comandos. Mudanças no projeto passam pelo{' '}
          <Term id="harness" />, com plano e aprovação.
        </>
      }
      actions={
        <Button type="button" variant="outlined" size="small" href={pathTo('agentsIde')}>
          Usar na IDE
        </Button>
      }
    >
      <form className={styles.form} aria-label="Pedido a um agente" onSubmit={submit}>
        <FormSection
          step={1}
          level={2}
          done={Boolean(chosen)}
          title="Escolha a ferramenta"
          description="Ela lê o projeto e responde com a conta dela, que já deve estar com login feito."
        >
          <ResourceView
            resource={tools}
            loading="Procurando as ferramentas…"
            fallbackError="Não foi possível listar as ferramentas."
            skeleton={<SkeletonCards label="Procurando as ferramentas…" cards={4} />}
          >
            {(list) => (
              <ToolPicker
                tools={list}
                chosen={chosen}
                disabled={busy}
                onChoose={setChosen}
                onRescan={() => tools.reload()}
              />
            )}
          </ResourceView>
        </FormSection>

        <FormSection
          step={2}
          level={2}
          done={prompt.trim().length > 0}
          title="Escreva o pedido"
          description="Uma pergunta sobre o projeto aberto. O pedido vai como está para a ferramenta escolhida."
        >
          <RequestField value={prompt} disabled={busy} onChange={setPrompt} onSubmit={send} />
        </FormSection>

        <div className={styles.submitBar}>
          <p className={styles.readiness} aria-live="polite">
            {describeReadiness(chosenName, prompt)}
          </p>
          <div className={styles.actions}>
            {run.status === 'running' ? (
              <Button type="button" variant="outlined" color="inherit" onClick={() => void cancel()}>
                Cancelar
              </Button>
            ) : null}
            <Button type="submit" variant="contained" disabled={busy || !ready}>
              {busy ? 'Pedindo…' : 'Pedir ao agente'}
            </Button>
          </div>
        </div>
      </form>

      <RunView run={run} />
    </Page>
  );
}

function RunView({ run }: { run: AgentRun }) {
  if (run.status === 'idle') return null;
  if (run.status === 'starting') return <LoadingState>Iniciando a ferramenta…</LoadingState>;
  if (run.status === 'failed') return <ErrorState>{run.message}</ErrorState>;

  const finished = run.status === 'finished';
  return (
    <PageSection
      title="Resposta"
      action={
        finished ? (
          <StatusChip tone={run.state === 'completed' ? 'success' : 'neutral'}>{runStateLabel(run.state)}</StatusChip>
        ) : undefined
      }
    >
      {finished && run.result?.error ? (
        <InlineNotice tone="danger" title="O agente não concluiu">
          {FAILURE[run.result.error] ?? 'A ferramenta não concluiu o pedido.'}
        </InlineNotice>
      ) : null}
      {finished && run.result?.answer ? (
        <SurfaceCard tone="quiet">
          <p className={styles.answer}>{run.result.answer}</p>
        </SurfaceCard>
      ) : null}
      <Disclosure
        className={styles.output}
        defaultOpen={!finished}
        summary={finished ? 'O que a ferramenta escreveu' : 'A ferramenta está escrevendo…'}
      >
        <pre className={styles.log} aria-live="off">
          {run.lines.length > 0 ? run.lines.join('\n') : 'Nada ainda.'}
        </pre>
      </Disclosure>
      {finished ? (
        <p className={styles.hint}>
          O pedido ficou registrado em Execuções.{' '}
          <Button type="button" variant="text" size="small" href={pathTo('runs')}>
            Execuções
          </Button>
        </p>
      ) : null}
    </PageSection>
  );
}
