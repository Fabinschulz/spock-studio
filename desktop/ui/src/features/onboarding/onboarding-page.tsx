import { useAiToolList, usableAgents } from '@/features/agents';
import { createHubApi, useConnectionsHub } from '@/features/connections-hub';
import { useProjectSelectionContext } from '@/features/project-selection';
import { useModelConfigured } from '@/features/settings';
import { isTauriRuntime, type EngineClient } from '@/shared/api';
import { InlineNotice, Page, PrimaryActionFooter, WizardSteps } from '@/shared/components';
import { useEngineStatus } from '@/shared/hooks';
import { paths } from '@/shared/routing';
import { finishOnboarding, setUsageProfile, useOnboarding, usageProfile } from '@/shared/usage-profile';
import { Button } from '@mariliz/ui-kit';
import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router';

import { summaryRows } from './domain/summary';
import styles from './onboarding.module.scss';
import { ConnectionsStep } from './steps/connections-step';
import { ModelStep } from './steps/model-step';
import { ProfileStep } from './steps/profile-step';
import { ProjectStep } from './steps/project-step';
import { SummaryStep } from './steps/summary-step';

const STEPS = [
  { id: 'profile', label: 'Perfil', title: 'Como você vai usar o Spock' },
  { id: 'project', label: 'Projeto', title: 'Em que projeto você trabalha' },
  { id: 'connections', label: 'Conexões', title: 'O que o Spock pode consultar' },
  { id: 'model', label: 'Modelo de IA', title: 'Com que IA o Spock trabalha' },
  { id: 'summary', label: 'Resumo', title: 'Pronto para começar' }
] as const;

type StepId = (typeof STEPS)[number]['id'];

/**
 * Os cinco passos da primeira abertura. Nenhum é obrigatório: cada um mostra o estado que o motor já sabe e leva à tela
 * que resolve; o resumo deixa concluir com pendências. Concluído, o Spock vai direto para o Início.
 */
export function OnboardingPage({ client }: { client: EngineClient }) {
  const navigate = useNavigate();
  const engine = useEngineStatus();
  const engineReady = isTauriRuntime() && engine.status === 'ready';
  const { selected } = useProjectSelectionContext();
  const onboarding = useOnboarding();
  const profile = usageProfile(onboarding.profile);
  const [step, setStep] = useState<StepId>('profile');
  const [unsaved, setUnsaved] = useState(false);

  const hubApi = useMemo(() => createHubApi(client), [client]);
  const hub = useConnectionsHub(hubApi);
  const modelConfigured = useModelConfigured(client, engineReady);
  const tools = useAiToolList(client, engineReady);

  const index = STEPS.findIndex((item) => item.id === step);
  const current = STEPS[index] ?? STEPS[0];
  const last = index === STEPS.length - 1;

  const finish = () => {
    finishOnboarding();
    void navigate(paths.home, { replace: true });
  };

  const rows = summaryRows({
    profile,
    projectName: selected?.displayName ?? null,
    connections: hub.hub.value ? hub.entries : null,
    modelConfigured,
    agents: usableAgents(tools)
  });

  return (
    <Page
      title="Boas-vindas ao Spock"
      description="Cinco passos rápidos. Nenhum é obrigatório: o que ficar para depois continua nos primeiros passos do Início."
    >
      <div className={styles.body}>
        <WizardSteps
          steps={STEPS}
          currentId={step}
          label="Etapas da primeira configuração"
          onSelect={(id) => setStep(id as StepId)}
        />
        <section className={styles.body} aria-labelledby="onboarding-etapa">
          <h2 id="onboarding-etapa" className={styles.lead}>
            {current.title}
          </h2>
          {!engineReady && step !== 'profile' && step !== 'summary' ? (
            <InlineNotice tone="warning">
              O motor do Spock ainda não está pronto: o que depende dele aparece quando ele responder.
            </InlineNotice>
          ) : null}
          {step === 'profile' ? (
            <ProfileStep profile={onboarding.profile} onChange={(next) => setUnsaved(!setUsageProfile(next))} />
          ) : null}
          {step === 'project' ? <ProjectStep client={client} engineReady={engineReady} /> : null}
          {step === 'connections' ? <ConnectionsStep hub={hub} profile={profile} /> : null}
          {step === 'model' ? <ModelStep modelConfigured={modelConfigured} tools={tools} /> : null}
          {step === 'summary' ? <SummaryStep rows={rows} /> : null}
          {unsaved ? (
            <InlineNotice tone="warning">
              Não foi possível guardar o perfil neste computador: ele vale até fechar o aplicativo.
            </InlineNotice>
          ) : null}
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
                <Button type="button" variant="outlined" onClick={() => setStep(STEPS[index - 1]?.id ?? 'profile')}>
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
