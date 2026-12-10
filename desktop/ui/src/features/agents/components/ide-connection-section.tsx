import type { SelectedProject } from '@/features/project-selection';
import { errorMessage } from '@/shared/api';
import {
  CatalogCard,
  DetailsDrawer,
  InlineNotice,
  PageSection,
  ResourceView,
  SurfaceCard,
  WizardSteps
} from '@/shared/components';
import { useAsyncResource, useCopyToClipboard } from '@/shared/hooks';
import type { IdeConnection, IdeSetupResult } from '@/shared/schema';
import { Button, DoneIcon } from '@mariliz/ui-kit';
import { useCallback, useState } from 'react';

import {
  IDE_GUIDE_STEPS,
  ideSetups,
  isRegistered,
  outcomeTitle,
  RESTART_CHECKS,
  scopedServerName,
  type IdeGuideStepId,
  type IdeSetup
} from '../domain/ide-setup';
import type { AgentApi } from '../service/agent-api';
import styles from './ide-connection-section.module.scss';

export function IdeConnectionSection({ api, project = null }: { api: AgentApi; project?: SelectedProject | null }) {
  const connection = useAsyncResource(useCallback(() => api.ideConnection(), [api]));
  return (
    <PageSection
      title="O Spock dentro da sua ferramenta"
      description="Use o Spock na IDE ou no CLI: a ferramenta consulta o projeto aberto, sem você colar contexto."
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
  launcher
}: {
  api: AgentApi;
  connection: IdeConnection;
  command: string;
  projectArgument: string;
  project: SelectedProject;
  launcher: boolean;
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

  const selectIde = (id: string) => {
    setChosen(id);
    setStep('copy');
  };

  const copySnippet = async () => {
    await copy(setup.snippet);
    setStep('restart');
  };

  const configureAutomatically = async () => {
    const ide = setup.id;
    setAuto({ ide, running: true, result: null, error: null });
    try {
      const result = await api.ideConfigure(ide, project.projectId, serverName);
      setAuto({ ide, running: false, result, error: null });
      if (isRegistered(result.outcome)) setStep('restart');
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
          onSelect={(id) => setStep(id as IdeGuideStepId)}
        />
        <p className={styles.trust}>
          <DoneIcon sx={{ fontSize: 14 }} />
          Local e sob seu controle: a IDE só lê o projeto aberto no Spock.
        </p>
      </aside>

      <div className={styles.main}>
        <section className={styles.block} aria-labelledby="ide-choose-title">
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

        <section className={styles.block} aria-labelledby="ide-copy-title">
          <h3 id="ide-copy-title" className={styles.blockTitle}>
            2. Configure no {setup.name}
          </h3>
          <SurfaceCard className={styles.autoCard}>
            <div className={styles.snippetHead}>
              <span className={styles.snippetLabel}>Configuração automática</span>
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
            <p className={styles.how}>{setup.auto}</p>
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
          </SurfaceCard>
          <p className={styles.manualLabel}>Ou faça você mesmo</p>
          <p className={styles.how}>{setup.how}</p>
          {launcher && setup.id === 'claude-code' && (
            <p className={styles.how}>
              Com o Harness do Spock aplicado neste projeto, o .mcp.json dele já liga o servidor “spock” no Claude Code
              e este passo não é necessário.
            </p>
          )}
          <SurfaceCard className={styles.snippetCard}>
            <div className={styles.snippetHead}>
              <span className={styles.snippetLabel}>Configuração MCP</span>
              <Button type="button" variant="outlined" color="inherit" size="small" onClick={() => void copySnippet()}>
                {state === 'copied' ? 'Copiado' : 'Copiar'}
              </Button>
            </div>
            <pre className={styles.snippet} aria-label={`Configuração para ${setup.name}`}>
              {setup.snippet}
            </pre>
            <span role="status" className={styles.status}>
              {state === 'failed' ? 'Não foi possível copiar. Selecione o texto acima e copie com Ctrl+C.' : ''}
            </span>
          </SurfaceCard>
        </section>

        <section className={styles.block} aria-labelledby="ide-restart-title">
          <h3 id="ide-restart-title" className={styles.blockTitle}>
            3. Reinicie e confirme
          </h3>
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
          <SurfaceCard className={styles.verifyCard}>
            <p className={styles.verifyLabel}>Pedido de teste</p>
            <p className={styles.verifyPrompt}>{setup.verifyPrompt}</p>
            <div className={styles.snippetHead}>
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
          </SurfaceCard>
          <div>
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
