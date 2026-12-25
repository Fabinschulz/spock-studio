import { type EngineClient, errorMessage } from '@/shared/api';
import {
  AgentPrompt,
  ConfirmGate,
  Disclosure,
  InlineNotice,
  InputField,
  LinkButton,
  StatusBadge,
  StatusChip,
  StepList
} from '@/shared/components';
import { useAction } from '@/shared/hooks';
import type { ModernizationStep, ModernizationStepGates, ProjectModernization } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Drawer, Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import { stepCapabilityName, stepCapabilityState } from '../../domain/modernization-gates';
import { useModernizationGates } from '../../hooks/use-architecture';
import { StepGates } from './modernization-gates';
import { PLAN_CHECKS, STATUS, SUPPORT_ICON, type StepState, modernizationAgentPrompt } from './modernization-labels';
import styles from './modernization.module.scss';
import { completeModernizationStep, decideModernizationStep } from '../../service/project-api';

export function PlanView({
  client,
  projectId,
  modernization,
  onChange
}: {
  client: EngineClient;
  projectId: string;
  modernization: ProjectModernization;
  onChange: () => void;
}) {
  const action = useAction(onChange);
  const plan = modernization.plan!;
  const failed = plan.checks.filter((check) => !check.passed);
  const divergences = new Map((modernization.assessment?.divergences ?? []).map((item) => [item.id, item.title]));
  const states = new Map(modernization.steps.map((state) => [state.stepId, state]));
  const decide = (step: ModernizationStep, decision: 'approved' | 'rejected', rationale: string) =>
    action.run(
      () => decideModernizationStep(client, projectId, step.id, decision, rationale),
      'Não foi possível registrar a decisão.',
      {
        target: step.id,
        success: () =>
          `${step.id} ${decision === 'approved' ? 'aprovado' : 'recusado'} e registrado nas decisões do projeto.`
      }
    );
  const gates = useModernizationGates(client, projectId, modernization);
  const report = gates.status === 'ready' ? gates.value : null;
  const gatesByStep = new Map((report?.steps ?? []).map((step) => [step.stepId, step]));
  const complete = (step: ModernizationStep) =>
    action.run(() => completeModernizationStep(client, projectId, step.id), 'Não foi possível concluir o passo.', {
      target: step.id,
      name: 'complete',
      success: () => `${step.id} concluído e registrado nas decisões do projeto.`
    });
  const firstWaiting = plan.steps.find((step) => {
    const status = states.get(step.id)?.status ?? 'pending';
    return status === 'pending' || status === 'changed';
  })?.id;

  return (
    <div className={styles.stack} aria-label="Plano gravado">
      <div className={styles.headMain}>
        {plan.valid ? (
          <StatusChip tone="success">Conferido pelo Spock</StatusChip>
        ) : (
          <StatusChip tone="warning">{failed.length} verificação(ões) falhando</StatusChip>
        )}
        {plan.goal ? <p className={styles.goal}>{plan.goal}</p> : null}
      </div>

      {failed.length > 0 ? (
        <InlineNotice tone="warning" title="O que o Spock não conseguiu conferir">
          <ul className={styles.checks} aria-label="Verificações do plano">
            {failed.map((check) => (
              <li key={check.id}>
                {check.description}
                {check.detail ? ` (${check.detail})` : ''}
              </li>
            ))}
          </ul>
        </InlineNotice>
      ) : null}

      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}

      {gates.status === 'error' ? (
        <InlineNotice tone="warning" title="Os portões do plano não foram lidos">
          {errorMessage(gates.error, 'Use Ler de novo para tentar outra vez.')}
        </InlineNotice>
      ) : null}
      {report && report.limitations.length > 0 ? (
        <InlineNotice tone="info" title="O que a leitura dos portões não pôde avaliar">
          <ul className={styles.checks} aria-label="Limites da leitura dos portões">
            {report.limitations.map((limitation) => (
              <li key={limitation}>{limitation}</li>
            ))}
          </ul>
        </InlineNotice>
      ) : null}

      {plan.characterization.length > 0 ? (
        <div className={styles.group}>
          <div className={styles.groupHead}>
            <h3 className={styles.groupTitle}>Antes de mudar</h3>
            <span className={styles.groupHint}>O que continua igual</span>
          </div>
          <ul className={styles.characterization} aria-label="Caracterização">
            {plan.characterization.map((item) => (
              <li key={item.behavior} className={styles.characterizationItem}>
                <p className={styles.characterizationTitle}>{item.behavior}</p>
                <p className={styles.lead}>Preso por: {item.test}</p>
                <ul className={styles.files}>
                  {item.files.map((file) => (
                    <li key={file} className={styles.file}>
                      {file}
                    </li>
                  ))}
                </ul>
              </li>
            ))}
          </ul>
        </div>
      ) : null}

      <div className={styles.group}>
        <div className={styles.groupHead}>
          <h3 className={styles.groupTitle}>Passos</h3>
          <span className={styles.groupHint}>Abra um passo para decidir; um primário por vez</span>
        </div>
        <ol className={styles.steps} aria-label="Passos do plano">
          {plan.steps.map((step) => (
            <StepRow
              key={step.id || step.title}
              step={step}
              state={states.get(step.id)}
              divergences={divergences}
              gates={gatesByStep.get(step.id)}
              gatesLoading={gates.status === 'loading'}
              decidable={plan.valid}
              busy={action.busy}
              completing={action.running?.name === 'complete' && action.running.target === step.id}
              onComplete={() => void complete(step)}
              defaultOpen={step.id === firstWaiting}
              notice={action.notice?.target === step.id ? action.notice.text : null}
              onDecide={(decision, rationale) => decide(step, decision, rationale)}
            />
          ))}
        </ol>
      </div>
    </div>
  );
}

function StepRow({
  step,
  state,
  divergences,
  gates,
  gatesLoading,
  decidable,
  busy,
  completing,
  defaultOpen,
  notice,
  onComplete,
  onDecide
}: {
  step: ModernizationStep;
  state: StepState | undefined;
  divergences: Map<string, string>;
  gates: ModernizationStepGates | undefined;
  gatesLoading: boolean;
  decidable: boolean;
  busy: boolean;
  completing: boolean;
  onComplete: () => void;
  defaultOpen: boolean;
  notice: string | null;
  onDecide: (decision: 'approved' | 'rejected', rationale: string) => Promise<boolean>;
}) {
  const [rationale, setRationale] = useState('');
  const status = STATUS[state?.status ?? 'pending'];
  const completion = state?.completion ?? null;
  const capabilityState = stepCapabilityState(gates);
  const [deciding, setDeciding] = useState<'approved' | 'rejected' | null>(null);
  const submit = async (decision: 'approved' | 'rejected') => {
    setDeciding(decision);
    try {
      if (await onDecide(decision, rationale)) setRationale('');
    } finally {
      setDeciding(null);
    }
  };

  return (
    <li className={styles.step} aria-label={`Passo ${step.id}`}>
      <Disclosure
        defaultOpen={defaultOpen}
        summary={
          <span className={styles.stepSummary}>
            <span className={styles.versionId}>{step.id}</span>
            <span className={styles.stepTitle}>{step.title}</span>
            <StatusBadge tone={status.tone} icon={SUPPORT_ICON[status.tone]} variant="label">
              {status.label}
            </StatusBadge>
            {completion ? (
              <StatusBadge tone="success" icon={SUPPORT_ICON.success} variant="label">
                Concluído
              </StatusBadge>
            ) : null}
            {step.kind === 'rewrite' ? (
              <StatusBadge tone="warning" icon={SUPPORT_ICON.warning} variant="label">
                Reescrita
              </StatusBadge>
            ) : null}
            {step.kind === 'upgrade' ? (
              <StatusBadge tone="info" icon={SUPPORT_ICON.info} variant="label">
                Salto de versão
              </StatusBadge>
            ) : null}
            <span className={styles.stepMeta}>
              Risco: {step.risk}
              {step.dependsOn.length > 0 ? ` · depende de ${step.dependsOn.join(', ')}` : ''}
            </span>
          </span>
        }
      >
        <div className={styles.stepBody}>
          <p className={styles.change}>{step.change}</p>
          <dl className={styles.facts}>
            <div>
              <dt>{step.upgrade ? 'Salto' : 'Trata'}</dt>
              <dd>
                {step.upgrade
                  ? `${step.upgrade.finding} ${step.upgrade.from} → ${step.upgrade.to}`
                  : step.divergences.map((id) => `${id} ${divergences.get(id) ?? ''}`.trim()).join('; ')}
              </dd>
            </div>
            <div>
              <dt>Funcionalidade</dt>
              <dd>
                {stepCapabilityName(step, gates)}
                {capabilityState ? ` · ${capabilityState}` : ''}
              </dd>
            </div>
            <div>
              <dt>Desfazer</dt>
              <dd>{step.undo}</dd>
            </div>
            <div>
              <dt>Verificar</dt>
              <dd>{step.verification}</dd>
            </div>
            <div>
              <dt>Risco</dt>
              <dd>{step.risk}</dd>
            </div>
            {step.cost ? (
              <div>
                <dt>Custo</dt>
                <dd>{step.cost}</dd>
              </div>
            ) : null}
            {step.coexistence ? (
              <div>
                <dt>Convivência</dt>
                <dd>{step.coexistence}</dd>
              </div>
            ) : null}
            {step.upgrade ? (
              <div>
                <dt>Mudanças incompatíveis</dt>
                <dd className={styles.mono}>{step.upgrade.breakingChanges}</dd>
              </div>
            ) : null}
            {state?.recordedAt ? (
              <div>
                <dt>Decidido em</dt>
                <dd>{formatEngineDate(state.recordedAt)}</dd>
              </div>
            ) : null}
          </dl>
          <ul className={styles.files} aria-label={`Arquivos de ${step.id}`}>
            {step.files.map((file) => (
              <li key={file} className={styles.file}>
                {file}
              </li>
            ))}
          </ul>

          {step.capability && gates ? (
            <StepGates
              stepId={step.id}
              gates={gates}
              state={state}
              busy={busy}
              completing={completing}
              onComplete={onComplete}
            />
          ) : null}
          {step.capability && gatesLoading ? <p className={styles.lead}>Lendo os portões de {step.id}…</p> : null}

          {decidable && !completion ? (
            <div className={styles.decide}>
              <InputField
                label={`Motivo da decisão de ${step.id} (opcional)`}
                size="small"
                fullWidth
                value={rationale}
                onChange={(event) => setRationale(event.target.value)}
              />
              <div className={styles.decideActions}>
                <Button
                  type="button"
                  variant="contained"
                  size="small"
                  disabled={busy}
                  loading={deciding === 'approved'}
                  onClick={() => void submit('approved')}
                >
                  {deciding === 'approved' ? `Aprovando ${step.id}…` : `Aprovar ${step.id}`}
                </Button>
                <ConfirmGate
                  label={`Recusar ${step.id}`}
                  confirmLabel="Recusar"
                  cancelLabel="Manter"
                  busy={busy || deciding === 'rejected'}
                  message={`O passo ${step.id} fica recusado e registrado nas decisões do projeto.`}
                  onConfirm={() => void submit('rejected')}
                >
                  {(ask) => (
                    <Button type="button" variant="outlined" color="inherit" size="small" disabled={busy} onClick={ask}>
                      {deciding === 'rejected' ? `Recusando ${step.id}…` : `Recusar ${step.id}`}
                    </Button>
                  )}
                </ConfirmGate>
              </div>
            </div>
          ) : null}
          {notice ? <InlineNotice tone="success">{notice}</InlineNotice> : null}
        </div>
      </Disclosure>
    </li>
  );
}

export function RequestPlanGuide({ path }: { path: string }) {
  const [checksOpen, setChecksOpen] = useState(false);

  return (
    <div className={styles.guide}>
      <p className={styles.lead}>
        Peça ao seu agente um plano de passos pequenos que se desfazem. Você aprova cada passo aqui; o agente só executa
        o que estiver aprovado.
      </p>
      <StepList
        aria-label="Como pedir o plano"
        steps={[
          {
            id: 'copy',
            title: 'Copie o pedido',
            description: <p>O roteiro completo vem da ferramenta do Spock; o agente não muda o código sozinho.</p>,
            content: <AgentPrompt prompt={modernizationAgentPrompt} />
          },
          {
            id: 'agent',
            title: 'Cole no seu agente',
            description: (
              <p>
                No Claude Code ou em outro agente com o MCP do Spock. Ele grava em{' '}
                <code className={styles.mono}>{path}</code> e confere com{' '}
                <code className={styles.mono}>spock_modernization_plan_check</code> até passar.
              </p>
            )
          },
          {
            id: 'reload',
            title: 'Volte e leia de novo',
            description: (
              <p>
                Use <strong>Ler de novo</strong> nesta tela. O estado do plano muda para em preparação ou aguardando
                aprovação.
              </p>
            )
          }
        ]}
      />
      <div className={styles.guideActions}>
        <LinkButton onClick={() => setChecksOpen(true)}>O que o Spock confere no plano</LinkButton>
      </div>
      <Drawer
        anchor="right"
        open={checksOpen}
        onClose={() => setChecksOpen(false)}
        title="O que o Spock confere no plano"
        closeLabel="Fechar o detalhe"
      >
        <ul className={styles.plainList}>
          {PLAN_CHECKS.map((check) => (
            <li key={check}>{check}</li>
          ))}
        </ul>
      </Drawer>
    </div>
  );
}
