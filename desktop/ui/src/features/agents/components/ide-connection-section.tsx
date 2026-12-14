import type { SelectedProject } from '@/features/project-selection';
import { errorMessage } from '@/shared/api';
import {
  CatalogCard,
  DetailsDrawer,
  Disclosure,
  InlineNotice,
  LinkButton,
  PageSection,
  ResourceView,
  SurfaceCard,
  WizardSteps
} from '@/shared/components';
import { useAsyncResource, useCopyToClipboard } from '@/shared/hooks';
import { pathTo } from '@/shared/routing';
import type { IdeConnection, IdeSetupResult } from '@/shared/schema';
import { ArrowBackIcon, Button, DoneIcon } from '@mariliz/ui-kit';
import { useCallback, useState } from 'react';

import { CURSOR_MCP_PATHS, honestyLimits } from '../domain/cursor-limits';
import {
  IDE_GUIDE_STEPS,
  IDE_NAMES,
  ideSetups,
  isRegistered,
  outcomeTitle,
  RESTART_CHECKS,
  scopedServerName,
  type IdeGuideStepId,
  type IdeSetup
} from '../domain/ide-setup';
import type { AgentApi } from '../service/agent-api';
import { recordMcpRegistration } from '../service/mcp-registrations';
import styles from './ide-connection-section.module.scss';

/** Para onde a pessoa volta ao terminar, quando veio de outra tela configurar o MCP. */
export interface IdeReturn {
  /** Completa "Voltar para …". */
  label: string;
  go: () => void;
}

export function IdeConnectionSection({
  api,
  project = null,
  returnTo = null
}: {
  api: AgentApi;
  project?: SelectedProject | null;
  returnTo?: IdeReturn | null;
}) {
  const connection = useAsyncResource(useCallback(() => api.ideConnection(), [api]));
  return (
    <PageSection
      title="O Spock dentro da sua ferramenta"
      description="Use o Spock na IDE ou no CLI: a ferramenta consulta o projeto aberto."
    >
      <ResourceView
        resource={connection}
        loading="Preparando o passo a passo…"
        fallbackError="Não foi possível montar o passo a passo."
      >
        {(value) => {
          const command = value.launcher ?? value.command;
          if (!command)
            return (
              <InlineNotice tone="warning" title="Passo a passo indisponível">
                O motor não conseguiu descobrir onde está instalado. Reinstale o Spock e volte a esta tela.
              </InlineNotice>
            );
          // A conexão sempre vale para um projeto só: sem --project o servidor não sobe e nenhum projeto vai para a IDE.
          if (!project || !value.projectArgument)
            return (
              <InlineNotice tone="info" title="Abra um projeto para ligar a sua ferramenta">
                Cada conexão lê um projeto só. Abra a pasta do projeto no Spock e volte a esta tela para copiar o passo.
              </InlineNotice>
            );
          return (
            <>
              {!value.launcher && (
                <InlineNotice tone="info" title="Comando spock não encontrado">
                  O passo abaixo usa o caminho do motor nesta máquina. Instale ou atualize o Spock Studio para usar o
                  comando spock, que vale em qualquer máquina e nos arquivos do projeto.
                </InlineNotice>
              )}
              <Setup
                api={api}
                connection={value}
                command={command}
                projectArgument={value.projectArgument}
                project={project}
                launcher={Boolean(value.launcher)}
                returnTo={returnTo}
              />
            </>
          );
        }}
      </ResourceView>
    </PageSection>
  );
}

/** O resultado do clique vale para a ferramenta em que foi pedido: trocar de ferramenta no meio não o empresta à outra. */
interface AutoSetup {
  ide: string;
  running: boolean;
  result: IdeSetupResult | null;
  error: string | null;
}

function Setup({
  api,
  connection,
  command,
  projectArgument,
  project,
  launcher,
  returnTo
}: {
  api: AgentApi;
  connection: IdeConnection;
  command: string;
  projectArgument: string;
  project: SelectedProject;
  launcher: boolean;
  returnTo: IdeReturn | null;
}) {
  const serverName = scopedServerName(project);
  const setups = ideSetups(command, [...connection.args, projectArgument, project.projectId], serverName);
  const [chosen, setChosen] = useState(setups[0]!.id);
  const [step, setStep] = useState<IdeGuideStepId>('choose');
  const setup = setups.find((item) => item.id === chosen) ?? setups[0]!;
  const { state, copy } = useCopyToClipboard({ resetAfterMs: 3000 });
  const { state: verifyState, copy: copyVerify } = useCopyToClipboard({ resetAfterMs: 3000 });
  const [auto, setAuto] = useState<AutoSetup | null>(null);
  const current = auto?.ide === setup.id ? auto : null;

  const goToStep = (next: IdeGuideStepId) => {
    setStep(next);
    document.getElementById(`ide-step-${next}`)?.scrollIntoView?.({ behavior: 'smooth', block: 'start' });
  };

  const selectIde = (id: string) => {
    setChosen(id);
    goToStep('copy');
  };

  const copySnippet = async () => {
    await copy(setup.snippet);
    goToStep('restart');
  };

  const configureAutomatically = async () => {
    const ide = setup.id;
    setAuto({ ide, running: true, result: null, error: null });
    try {
      const result = await api.ideConfigure(ide, project.projectId, serverName);
      setAuto({ ide, running: false, result, error: null });
      if (isRegistered(result.outcome)) {
        recordMcpRegistration(project.projectId, ide);
        goToStep('restart');
      }
    } catch (cause) {
      setAuto({ ide, running: false, result: null, error: errorMessage(cause, 'Não foi possível configurar agora.') });
    }
  };

  return (
    <div className={styles.layout}>
      <aside className={styles.guide} aria-label="Orientação da conexão">
        <p className={styles.guideTitle}>Conecte com orientação</p>
        <WizardSteps
          steps={IDE_GUIDE_STEPS}
          currentId={step}
          label="Etapas para ligar o Spock na IDE"
          onSelect={(id) => goToStep(id as IdeGuideStepId)}
        />
        <p className={styles.trust}>
          <DoneIcon sx={{ fontSize: 14 }} />
          Local e sob seu controle: a IDE só lê o projeto aberto no Spock.
        </p>
      </aside>

      <div className={styles.main}>
        <section id="ide-step-choose" className={styles.block} aria-labelledby="ide-choose-title">
          <h3 id="ide-choose-title" className={styles.blockTitle}>
            1. Onde você quer usar o Spock?
          </h3>
          <ul className={styles.ideGrid} role="list">
            {setups.map((item) => (
              <IdePickCard
                key={item.id}
                setup={item}
                selected={item.id === chosen}
                onSelect={() => selectIde(item.id)}
              />
            ))}
          </ul>
        </section>

        <section id="ide-step-copy" className={styles.block} aria-labelledby="ide-copy-title">
          <div className={styles.blockHead}>
            <h3 id="ide-copy-title" className={styles.blockTitle}>
              2. Configure no {setup.name}
            </h3>
            <LinkButton icon={<ArrowBackIcon fontSize="inherit" />} onClick={() => goToStep('choose')}>
              Trocar de ferramenta
            </LinkButton>
          </div>
          <SurfaceCard className={styles.panel}>
            <div className={styles.part}>
              <div className={styles.partHead}>
                <div className={styles.partText}>
                  <p className={styles.partTitle}>Configuração automática</p>
                  <p className={styles.how}>{setup.auto}</p>
                </div>
                <Button
                  type="button"
                  variant="contained"
                  size="small"
                  disabled={current?.running === true}
                  onClick={() => void configureAutomatically()}
                >
                  {current?.running ? 'Configurando…' : 'Configurar automaticamente'}
                </Button>
              </div>
              <div role="status">
                {current?.result ? (
                  <InlineNotice
                    tone={isRegistered(current.result.outcome) ? 'success' : 'warning'}
                    title={outcomeTitle(current.result.outcome, setup.name)}
                  >
                    {current.result.message}
                  </InlineNotice>
                ) : null}
                {current?.error ? (
                  <InlineNotice tone="danger" title="Não foi possível configurar">
                    {current.error} Use o passo manual abaixo.
                  </InlineNotice>
                ) : null}
              </div>
            </div>

            <div className={styles.part}>
              <div className={styles.partHead}>
                <div className={styles.partText}>
                  <p className={styles.partTitle}>Ou faça você mesmo</p>
                  <p className={styles.how}>{setup.how}</p>
                  {launcher && setup.id === 'claude-code' && (
                    <p className={styles.how}>
                      Com o Harness do Spock aplicado neste projeto, o .mcp.json dele já liga o servidor “spock” no
                      Claude Code e este passo não é necessário.
                    </p>
                  )}
                </div>
                <Button
                  type="button"
                  variant="outlined"
                  color="inherit"
                  size="small"
                  onClick={() => void copySnippet()}
                >
                  {state === 'copied' ? 'Copiado' : 'Copiar'}
                </Button>
              </div>
              <pre className={styles.snippet} aria-label={`Configuração para ${setup.name}`}>
                {setup.snippet}
              </pre>
              <span role="status" className={styles.status}>
                {state === 'failed' ? 'Não foi possível copiar. Selecione o texto acima e copie com Ctrl+C.' : ''}
              </span>
            </div>
          </SurfaceCard>
          <IdeHonestyPanel api={api} projectId={project.projectId} ideId={setup.id} ideName={setup.name} />
        </section>

        <section id="ide-step-restart" className={styles.block} aria-labelledby="ide-restart-title">
          <div className={styles.blockHead}>
            <h3 id="ide-restart-title" className={styles.blockTitle}>
              3. Reinicie e confirme
            </h3>
            <LinkButton icon={<ArrowBackIcon fontSize="inherit" />} onClick={() => goToStep('copy')}>
              Voltar à configuração
            </LinkButton>
          </div>
          <p className={styles.how}>
            Depois, reinicie {setup.name}. Ela passa a mostrar o servidor “{serverName}” com estas ferramentas, que só
            enxergam {project.displayName}:
          </p>
          <ol className={styles.checks}>
            {RESTART_CHECKS.map((text) => (
              <li key={text} className={styles.check}>
                {text}
              </li>
            ))}
          </ol>
          <SurfaceCard className={styles.panel}>
            <div className={styles.part}>
              <div className={styles.partHead}>
                <div className={styles.partText}>
                  <p className={styles.partTitle}>Pedido de teste</p>
                  <p className={styles.how}>{setup.verifyPrompt}</p>
                </div>
                <Button
                  type="button"
                  variant="outlined"
                  color="inherit"
                  size="small"
                  onClick={() => void copyVerify(setup.verifyPrompt)}
                >
                  {verifyState === 'copied' ? 'Pedido copiado' : 'Copiar pedido'}
                </Button>
              </div>
            </div>
          </SurfaceCard>
          <div className={styles.footer}>
            <DetailsDrawer
              trigger="Ver as ferramentas e o que cada uma faz"
              title="Ferramentas que a IDE passa a enxergar"
              description={`Todas leem só ${project.displayName}.`}
            >
              <ul className={styles.tools}>
                {connection.tools.map((tool) => (
                  <li key={tool.name}>
                    <strong>{tool.title}</strong>: {tool.description}
                  </li>
                ))}
              </ul>
            </DetailsDrawer>
            {returnTo ? (
              <Button type="button" variant="contained" size="small" onClick={returnTo.go}>
                Voltar para {returnTo.label}
              </Button>
            ) : null}
          </div>
        </section>
      </div>
    </div>
  );
}

function IdePickCard({ setup, selected, onSelect }: { setup: IdeSetup; selected: boolean; onSelect: () => void }) {
  return (
    <CatalogCard
      title={setup.name}
      description={setup.blurb}
      selected={selected}
      onSelect={onSelect}
      badge={selected ? <span className={styles.selectedMark}>Selecionada</span> : undefined}
    />
  );
}

/** Cartões de honestidade derivados de `ide.diagnostics` (surface/title/note). Cursor mantém aviso de caminhos MCP. */
function IdeHonestyPanel({
  api,
  projectId,
  ideId,
  ideName
}: {
  api: AgentApi;
  projectId: string;
  ideId: string;
  ideName: string;
}) {
  const diagnostics = useAsyncResource(useCallback(() => api.ideDiagnostics(projectId), [api, projectId]));
  const ide = diagnostics.status === 'ready' ? diagnostics.value.ides.find((row) => row.id === ideId) : undefined;
  const limits = honestyLimits(ideId, ide?.capabilities);
  if (limits.length === 0) return null;

  const label = IDE_NAMES[ideId] ?? ideName;
  return (
    <div className={styles.honesty}>
      {ideId === 'cursor' ? (
        <InlineNotice tone="info" title="Cursor e Spock: o que cada caminho faz">
          <p>
            {CURSOR_MCP_PATHS.thisScreen} {CURSOR_MCP_PATHS.harness}
          </p>
          <Button type="button" variant="outlined" size="small" href={pathTo('configure')}>
            Abrir Configurar
          </Button>
        </InlineNotice>
      ) : null}
      <Disclosure summary={`Como o ${label} e o Spock se falam (limites reais)`}>
        <ul className={styles.limitList}>
          {limits.map((item) => (
            <li key={item.id} className={styles.limitItem}>
              <span className={styles.limitTitle}>{item.title}</span>
              <span className={styles.limitBody}>{item.body}</span>
            </li>
          ))}
        </ul>
      </Disclosure>
    </div>
  );
}
