import { createCloudApi } from '@/features/cloud';
import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { CollapsibleSection, InlineNotice, PrimaryActionFooter, ResourceView, StepList } from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import type { CloudConnection, IacProviderOptions } from '@/shared/schema';
import { ArrowRightIcon, Button, PenIcon } from '@mariliz/ui-kit';
import { useCallback, useMemo } from 'react';

import { isProvider } from '../domain/provider-fields';
import { useGenerateFlow, type GenerateFlow } from '../hooks/use-generate-flow';
import type { IacApi } from '../service/iac-api';
import { AccountSection } from './account-section';
import { ArchitectDraftSection } from './architect-draft-section';
import { ComponentsSection } from './components-section';
import { GenerateProgress } from './generate-progress';
import { GenerateReview } from './generate-review';
import styles from './generate.module.scss';
import { ProviderPicker } from './provider-picker';
import { SavedFiles } from './reviewed-files';
import { SessionProposal } from './session-proposal';

interface GeneratePanelProps {
  client: EngineClient;
  api: IacApi;
  project: SelectedProject;
  /** Lidas uma vez pela página; `null` quando a leitura falhou. */
  linked: CloudConnection[] | null;
}

/**
 * Arquitetura e configuração: a IA propõe componentes (opcional), a pessoa completa os fatos da conta, o motor confere e
 * gera os arquivos no formato do modelo, e só o diff aprovado vai para o projeto. Nada é criado na nuvem aqui. O que cada
 * nuvem oferece vem do motor antes do formulário.
 */
export function GeneratePanel(props: GeneratePanelProps) {
  const { api } = props;
  const load = useCallback(
    async () => (await api.generateOptions()).filter((provider) => isProvider(provider.id)),
    [api]
  );
  const options = useAsyncResource(load);
  return (
    <ResourceView
      resource={options}
      loading="Lendo o que cada nuvem oferece…"
      fallbackError="Não foi possível ler as opções do desenho."
    >
      {(providers) => <GenerateFlowView {...props} providers={providers} />}
    </ResourceView>
  );
}

function GenerateFlowView({
  client,
  api,
  project,
  linked,
  providers
}: GeneratePanelProps & { providers: IacProviderOptions[] }) {
  const cloud = useMemo(() => createCloudApi(client), [client]);
  const flow = useGenerateFlow({ api, cloud, projectId: project.projectId, providers });
  const { state } = flow;
  // A conexão vinculada da mesma nuvem do desenho.
  const connection = (linked ?? []).find((candidate) => candidate.provider === state.form.provider) ?? null;
  const phase = state.savedRun ? 'saved' : state.plan ? 'review' : 'design';
  const failed = state.plan ? state.plan.checks.some((check) => !check.passed) : false;

  return (
    <div className={styles.flow}>
      <GenerateProgress phase={phase} failed={failed} onBack={() => flow.dispatch({ type: 'back' })} />
      {state.savedRun ? (
        <SavedFiles
          runId={state.savedRun}
          what="Arquivos gravados"
          next="validar, gerar o plano de um ambiente e aprovar, na área Operar."
          action={
            <Button
              type="button"
              variant="outlined"
              startIcon={<PenIcon aria-hidden="true" />}
              onClick={() => flow.dispatch({ type: 'restart' })}
            >
              Voltar ao desenho
            </Button>
          }
        />
      ) : state.plan ? (
        <GenerateReview flow={flow} plan={state.plan} connection={connection} linked={linked} />
      ) : (
        <DesignForm
          flow={flow}
          api={api}
          projectId={project.projectId}
          providers={providers}
          connection={connection}
          linked={linked}
        />
      )}
    </div>
  );
}

interface DesignFormProps {
  flow: GenerateFlow;
  api: IacApi;
  projectId: string;
  providers: IacProviderOptions[];
  connection: CloudConnection | null;
  linked: CloudConnection[] | null;
}

function Optional() {
  return <span className={styles.optional}>Opcional</span>;
}

function DesignForm({ flow, api, projectId, providers, connection, linked }: DesignFormProps) {
  const { options, busy } = flow;
  const drafting = providers.filter((provider) => provider.architectDraft).map((provider) => provider.label);
  return (
    <div className={styles.form} role="group" aria-label="Desenho da infraestrutura">
      <CollapsibleSection title="O que o Spock gera">
        <p className={styles.hint}>
          A pasta de infraestrutura no formato do modelo do projeto: raiz com o workspace como ambiente e um módulo por
          serviço (contêiner com HTTPS, banco sem senha, filas com fila de mensagens mortas, alarmes). A IA só escolhe
          componentes e tamanhos; os arquivos saem de modelos fixos e você revisa o diff antes de gravar.
        </p>
      </CollapsibleSection>
      {flow.error ? (
        <InlineNotice tone="danger" title="Não foi possível concluir">
          {flow.error}
        </InlineNotice>
      ) : null}

      <StepList
        aria-label="Passos do desenho"
        steps={[
          {
            id: 'provider',
            title: 'Escolha a nuvem',
            description: <p>Os campos e padrões dos próximos passos mudam com a nuvem; trocar limpa conta e rede.</p>,
            content: <ProviderPicker flow={flow} providers={providers} />
          },
          {
            id: 'proposal',
            title: (
              <>
                Parta de uma proposta
                <Optional />
              </>
            ),
            description: (
              <p>
                Um agente sugere componentes e tamanhos e preenche o formulário; você confere tudo antes de revisar.
                Pule este passo se já sabe o que quer.
              </p>
            ),
            content: (
              <div className={styles.ways}>
                <SessionProposal
                  api={api}
                  projectId={projectId}
                  busy={busy}
                  onUse={(blueprint) => flow.dispatch({ type: 'proposal', blueprint, providers })}
                />
                {!options.architectDraft ? (
                  <InlineNotice tone="info" title="IA do Spock indisponível nesta nuvem">
                    A proposta com a IA do Spock é só para {drafting.join(', ')} por enquanto; no {options.label}, use o
                    seu agente acima ou monte o desenho nos passos abaixo.
                  </InlineNotice>
                ) : null}
                <ArchitectDraftSection flow={flow} hidden={!options.architectDraft} />
              </div>
            )
          },
          {
            id: 'account',
            title: 'Informe conta e rede',
            description: (
              <p>A rede já existe na conta: o Spock não cria VPC. Nada deste passo vai para modelos de IA.</p>
            ),
            content: <AccountSection flow={flow} connection={connection} linked={linked} />
          },
          {
            id: 'components',
            title: 'Escolha os componentes',
            description: <p>Marque o que o sistema usa. É preciso ao menos um serviço, banco ou fila.</p>,
            content: <ComponentsSection flow={flow} />
          }
        ]}
      />

      <PrimaryActionFooter hint="O Spock confere o desenho e monta o diff dos arquivos. Nada é gravado nem criado na nuvem ainda.">
        <Button
          type="button"
          variant="contained"
          endIcon={<ArrowRightIcon aria-hidden="true" />}
          disabled={busy}
          onClick={() => void flow.review()}
        >
          {busy ? 'Revisando os arquivos…' : 'Revisar os arquivos'}
        </Button>
      </PrimaryActionFooter>
    </div>
  );
}
