import { useAiToolList, usableAgents } from '@/features/agents';
import { createHubApi, useConnectionsHub } from '@/features/connections-hub';
import { useProjectSelectionContext } from '@/features/project-selection';
import { useModelConfigured } from '@/features/settings';
import { isTauriRuntime, type EngineClient } from '@/shared/api';
import { InlineNotice, Page, PrimaryActionFooter, WizardSteps } from '@/shared/components';
import { useEngineStatus } from '@/shared/hooks';
import { paths } from '@/shared/routing';
import { useUsageProfiles } from '@/shared/usage-profile';
import { Button } from '@mariliz/ui-kit';
import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router';

import { summaryRows } from './domain/summary';
import styles from './onboarding.module.scss';
import { ConnectionsStep } from './steps/connections-step';
import { ModelStep } from './steps/model-step';
import { ProjectStep } from './steps/project-step';
import { SummaryStep } from './steps/summary-step';

const STEPS = [
  { id: 'project', label: 'Projeto', title: 'Em que projeto você trabalha' },
  { id: 'connections', label: 'Conexões', title: 'O que o Spock pode consultar' },
  { id: 'model', label: 'Modelo de IA', title: 'Com que IA o Spock trabalha' },
  { id: 'summary', label: 'Resumo', title: 'Pronto para começar' }
] as const;

type StepId = (typeof STEPS)[number]['id'];

/**
 * A configuração guiada, sob demanda (Ajuda ou Configurações): projeto, conexões e modelo, um de cada vez. Nenhum passo é
 * obrigatório e nada aqui bloqueia o ambiente: a escolha de perfil é a única pergunta da primeira abertura, e o resto a
 * conversa pede quando um pedido precisar.
 */
export function OnboardingPage({ client }: { client: EngineClient }) {
  const navigate = useNavigate();
  const engine = useEngineStatus();
  const engineReady = isTauriRuntime() && engine.status === 'ready';
  const { selected } = useProjectSelectionContext();
  const { profiles } = useUsageProfiles();
  const [step, setStep] = useState<StepId>('project');

  const hubApi = useMemo(() => createHubApi(client), [client]);
  const hub = useConnectionsHub(hubApi);
  const modelConfigured = useModelConfigured(client, engineReady);
  const tools = useAiToolList(client, engineReady);

  const index = STEPS.findIndex((item) => item.id === step);
  const current = STEPS[index] ?? STEPS[0];
  const last = index === STEPS.length - 1;

  const finish = () => void navigate(paths.home, { replace: true });

  const rows = summaryRows({
    profiles,
    projectName: selected?.displayName ?? null,
    connections: hub.hub.value ? hub.entries : null,
    modelConfigured,
    agents: usableAgents(tools)
  });

  return (
    <Page
      title="Configuração guiada"
      description="Quatro passos rápidos. Nenhum é obrigatório: o que ficar para depois, a conversa pede quando precisar."
    >
      <div className={styles.body}>
        <WizardSteps
          steps={STEPS}
          currentId={step}
          label="Etapas da configuração guiada"
          onSelect={(id) => setStep(id as StepId)}
        />
        <section className={styles.body} aria-labelledby="onboarding-etapa">
          <h2 id="onboarding-etapa" className={styles.lead}>
            {current.title}
          </h2>
          {!engineReady && step !== 'summary' ? (
            <InlineNotice tone="warning">
              O motor do Spock ainda não está pronto: o que depende dele aparece quando ele responder.
            </InlineNotice>
          ) : null}
          {step === 'project' ? <ProjectStep client={client} engineReady={engineReady} /> : null}
          {step === 'connections' ? <ConnectionsStep hub={hub} profiles={profiles} /> : null}
          {step === 'model' ? <ModelStep modelConfigured={modelConfigured} tools={tools} /> : null}
          {step === 'summary' ? <SummaryStep rows={rows} /> : null}
        </section>
        <PrimaryActionFooter>
          <div className={styles.footer}>
            {last ? (
              <span />
            ) : (
              <Button type="button" variant="text" onClick={finish}>
                Terminar depois
              </Button>
            )}
            <div className={styles.actions}>
              {index > 0 ? (
                <Button type="button" variant="outlined" onClick={() => setStep(STEPS[index - 1]?.id ?? 'project')}>
                  Voltar
                </Button>
              ) : null}
              {last ? (
                <Button type="button" variant="contained" onClick={finish}>
                  Começar a usar
                </Button>
              ) : (
                <Button type="button" variant="contained" onClick={() => setStep(STEPS[index + 1]?.id ?? 'summary')}>
                  Continuar
                </Button>
              )}
            </div>
          </div>
        </PrimaryActionFooter>
      </div>
    </Page>
  );
}
