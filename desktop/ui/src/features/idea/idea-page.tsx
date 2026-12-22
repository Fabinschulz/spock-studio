import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { NoProjectState } from '@/features/project-selection';
import { Disclosure, ErrorState, InputField, LoadingState, Page, WizardSteps } from '@/shared/components';
import { pathTo, readHandoff } from '@/shared/routing';
import { IDEA_STAGES, type IdeaStage } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useMemo, useState } from 'react';
import { useLocation } from 'react-router';

import { SavePanel } from './components/save-panel';
import { ScopeSection, ScopeSummary } from './components/scope-section';
import { ScaffoldSection } from './components/scaffold-section';
import { SessionPanel } from './components/session-panel';
import { STAGE_LABELS, StageCard } from './components/stage-card';
import { nextStage, useIdeaFlow } from './hooks/use-idea-flow';
import styles from './idea-page.module.scss';
import { IDEA_STEPS, type IdeaStepId, type IntroStepId } from './domain/idea-steps';
import { EMPTY_SCOPE_FORM, validateScope, type ScopeForm } from './domain/scope-form';
import { createIdeaApi, type IdeaApi } from './service/idea-api';

export const MIN_IDEA = 20;
export const MAX_IDEA = 4000;

const BUSY_LABEL = {
  drafting: 'O modelo está escrevendo e o motor confere a etapa…',
  reading: 'Lendo e conferindo o que o agente gravou…',
  planning: 'Montando os documentos…',
  saving: 'Gravando os documentos…',
  reverting: 'Desfazendo a gravação…'
} as const;

interface IdeaPageProps {
  client: EngineClient;
  project: SelectedProject | null;
  /** Nomes de outros projetos já autorizados, para a referência visual. */
  references?: string[];
}

export function IdeaPage({ client, project, references = [] }: IdeaPageProps) {
  const api = useMemo(() => createIdeaApi(client), [client]);
  if (!project) {
    return (
      <Page title="Da ideia ao projeto" meta="Projetos">
        <NoProjectState />
      </Page>
    );
  }
  return <ProjectIdea key={project.projectId} api={api} project={project} references={references} />;
}

function ProjectIdea({ api, project, references }: { api: IdeaApi; project: SelectedProject; references: string[] }) {
  const flow = useIdeaFlow(api, project.projectId);
  const { approved, drafts, busy, error, source, design } = flow.state;
  const bySession = source === 'session';
  const { state } = useLocation();
  const [idea, setIdea] = useState(() => readHandoff(state)?.slice(0, MAX_IDEA) ?? '');
  const next = nextStage(approved);
  const started = Boolean(drafts.specification);
  const [scopeForm, setScopeForm] = useState<ScopeForm>(EMPTY_SCOPE_FORM);
  const scopeValidation = useMemo(() => validateScope(scopeForm), [scopeForm]);
  const ideaReady = idea.trim().length >= MIN_IDEA;
  const ready = ideaReady && scopeValidation.scope !== null;
  // Quem chegou pela entrada de pedidos já escreveu a ideia: a tela abre direto no escopo.
  const [intro, setIntro] = useState<IntroStepId>(() => (ideaReady ? 'scope' : 'idea'));
  const currentStep: IdeaStepId = started ? (next ?? 'save') : intro;
  const generate = (stage: IdeaStage) =>
    void flow.draft(
      stage,
      stage === 'specification'
        ? { idea: idea.trim(), ...(scopeValidation.scope ? { scope: scopeValidation.scope } : {}) }
        : approved
    );

  const busyNotice = busy ? <LoadingState>{BUSY_LABEL[busy]}</LoadingState> : null;

  const ideaField = (
    <InputField
      label="Sua ideia"
      multiline
      minRows={4}
      fullWidth
      value={idea}
      disabled={approved.specification !== undefined || bySession || busy !== null}
      onChange={(event) => setIdea(event.target.value)}
      helperText={`De ${MIN_IDEA} a ${MAX_IDEA.toLocaleString('pt-BR')} caracteres: o problema, quem usa e o que precisa acontecer.`}
      slotProps={{ htmlInput: { maxLength: MAX_IDEA } }}
    />
  );

  return (
    <Page
      title="Da ideia ao projeto"
      meta={`Projetos (${project.displayName})`}
      description={`Descreva uma ideia; o Spock monta especificação, arquitetura e backlog de ${project.displayName}.`}
      details="Uma etapa por vez. O modelo ou o agente da sessão escreve, o motor confere e você aprova antes de seguir. A stack segue o catálogo da Organização."
    >
      <WizardSteps
        steps={IDEA_STEPS}
        currentId={currentStep}
        label="Etapas de Da ideia ao projeto"
        onSelect={started ? undefined : (id) => setIntro(id as IntroStepId)}
      />

      {started ? (
        <Disclosure summary="Ideia e escopo">
          <div className={styles.form}>
            {ideaField}
            {approved.scope ? <ScopeSummary scope={approved.scope} /> : null}
            <div className={styles.actions}>
              <Button
                type="button"
                variant="outlined"
                color="inherit"
                disabled={busy !== null}
                onClick={() => {
                  flow.restart();
                  setIdea('');
                  setIntro('idea');
                }}
              >
                Começar de novo
              </Button>
            </div>
          </div>
        </Disclosure>
      ) : intro === 'idea' ? (
        <div className={styles.form}>
          {ideaField}
          <div className={styles.actions}>
            <Button type="button" variant="contained" disabled={!ideaReady} onClick={() => setIntro('scope')}>
              Continuar
            </Button>
          </div>
        </div>
      ) : (
        <div className={styles.form}>
          <ScopeSection
            form={scopeForm}
            validation={scopeValidation}
            references={references}
            disabled={bySession || busy !== null}
            onChange={(changes) => setScopeForm((current) => ({ ...current, ...changes }))}
          />
          <div className={styles.actions}>
            <Button type="button" variant="outlined" color="inherit" onClick={() => setIntro('idea')}>
              Voltar
            </Button>
            <Button
              type="button"
              variant="contained"
              disabled={!ready || busy !== null}
              onClick={() => generate('specification')}
            >
              {busy === 'drafting' ? 'Gerando a especificação…' : 'Gerar especificação'}
            </Button>
          </div>
          {busyNotice}
          <Disclosure summary="Modelo, tokens e execuções">
            <p className={styles.note}>
              Com chave, cada etapa usa o modelo em{' '}
              <Button type="button" variant="text" size="small" href={pathTo('connectionsModels')}>
                Conexões › Modelos de IA
              </Button>{' '}
              e aparece em Execuções com os tokens gastos.
            </p>
          </Disclosure>
          {/* Uma releitura que falha traz a tela de volta para cá: o aviso do que falhou não pode nascer recolhido. */}
          <Disclosure summary="Prefiro usar o meu agente, sem chave" defaultOpen={design !== null}>
            <SessionPanel
              idea={idea}
              scope={scopeValidation.scope}
              design={design}
              busy={busy !== null}
              onRead={() => void flow.readDesign()}
            />
          </Disclosure>
        </div>
      )}

      {IDEA_STAGES.map((stage, index) => {
        const draft = drafts[stage];
        if (!draft) return null;
        const isApproved = approved[stage] !== undefined;
        const card = (
          <StageCard
            key={stage}
            index={index + 1}
            draft={draft}
            approved={isApproved}
            canApprove={index === 0 || approved[IDEA_STAGES[index - 1]!] !== undefined}
            bySession={bySession}
            busy={busy !== null}
            theme={flow.state.theme ?? null}
            onThemeChange={flow.chooseTheme}
            onApprove={() => flow.approve(stage)}
            onRetry={() => (bySession ? void flow.readDesign() : generate(stage))}
          />
        );
        // As aprovadas ficam guardadas: a tela segue na etapa da vez.
        return isApproved ? (
          <Disclosure key={stage} summary={`${index + 1}. ${STAGE_LABELS[stage]}, aprovada`}>
            {card}
          </Disclosure>
        ) : (
          card
        );
      })}

      {next && next !== 'specification' && !drafts[next] && !bySession ? (
        <div className={styles.actions}>
          <Button type="button" variant="contained" disabled={busy !== null} onClick={() => generate(next)}>
            {busy === 'drafting'
              ? `Gerando ${STAGE_LABELS[next].toLowerCase()}…`
              : `Gerar ${STAGE_LABELS[next].toLowerCase()}`}
          </Button>
        </div>
      ) : null}

      {started ? busyNotice : null}
      {error ? <ErrorState>{error}</ErrorState> : null}

      {next === null ? (
        <SavePanel
          plan={flow.state.plan}
          saved={flow.state.saved}
          reverted={flow.state.reverted}
          busy={busy !== null}
          onReview={() => void flow.review()}
          onSave={(plan) => void flow.save(plan)}
          onCancel={flow.cancelReview}
          onRevert={(saved) => void flow.revert(saved)}
        />
      ) : null}

      {/* O esqueleto parte dos documentos gravados, que podem ser de outra visita: fica à mão, mas só abre sozinho depois de gravar. */}
      <Disclosure
        key={flow.state.saved ? 'gravado' : 'pendente'}
        summary="Criar o projeto a partir dos documentos gravados"
        defaultOpen={Boolean(flow.state.saved)}
      >
        <ScaffoldSection api={api} projectId={project.projectId} />
      </Disclosure>
    </Page>
  );
}
