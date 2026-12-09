import type { EngineClient } from '@/shared/api';
import {
  AgentPrompt,
  CollapsibleSection,
  ConfirmGate,
  Disclosure,
  InlineNotice,
  LinkButton,
  MetricGrid,
  MetricItem,
  PageSection,
  ResourceView,
  StatusBadge,
  StatusLabel,
  StepList
} from '@/shared/components';
import { useAction } from '@/shared/hooks';
import type { ModernizationStep, ProjectModernization } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import {
  Drawer,
  Button,
  SeverityErrorIcon,
  SeverityInfoIcon,
  SeverityWarningIcon,
  TextField
} from '@mariliz/ui-kit';
import { useState, type ReactNode } from 'react';

import type { ModernizationResource } from './hooks/use-architecture';
import {
  PLAN_LIFECYCLE,
  planLifecycle,
  scopeLabel,
  supportTone,
  upgradePath,
  versionSummary,
  type VersionFinding
} from './domain/modernization-plan';
import styles from './components/modernization.module.scss';
import { decideModernizationStep } from './service/project-api';

type StepState = ProjectModernization['steps'][number];

const STATUS: Record<StepState['status'], { label: string; tone: 'success' | 'danger' | 'warning' | 'neutral' }> = {
  pending: { label: 'Aguardando você', tone: 'neutral' },
  approved: { label: 'Aprovado', tone: 'success' },
  rejected: { label: 'Recusado', tone: 'danger' },
  changed: { label: 'Mudou depois da decisão', tone: 'warning' }
};

const PLAN_CHECKS = [
  'O plano caracteriza o comportamento de hoje antes de mudar qualquer coisa.',
  'Nenhuma reescrita aparece sem custo, risco e plano de convivência.',
  'Cada salto de versão segue o caminho de LTS em LTS, com a página oficial de mudanças incompatíveis.'
];

const SUPPORT_ICON: Record<string, ReactNode> = {
  danger: <SeverityErrorIcon fontSize="inherit" />,
  warning: <SeverityWarningIcon fontSize="inherit" />,
  info: <SeverityInfoIcon fontSize="inherit" />,
  success: <SeverityInfoIcon fontSize="inherit" />,
  neutral: <SeverityInfoIcon fontSize="inherit" />
};

/** Pedido pronto para colar no agente que tem o MCP do Spock; o roteiro completo vem da ferramenta. */
export const modernizationAgentPrompt = [
  'Use a ferramenta spock_modernization_plan_prepare do Spock para propor o plano de modernização deste projeto.',
  'Grave o plano onde a ferramenta indicar e confira com spock_modernization_plan_check até passar.',
  'Não mude o código: eu aprovo cada passo no Spock, e você só executa os aprovados quando eu pedir.'
].join('\n');

/**
 * No modo Sessão: o agente propõe passos pequenos a partir da avaliação, o Spock confere sem modelo e a pessoa aprova
 * ou recusa cada um. A decisão vai para a memória de decisões do projeto e vale só para o texto do passo como foi lido.
 */
export function ModernizationSection({
  client,
  projectId,
  modernization
}: {
  client: EngineClient;
  projectId: string;
  modernization: ModernizationResource;
}) {
  return (
    <PageSection
      title="Plano de modernização"
      description="Versões atrás da recomendada e passos pequenos para modernizar. Você aprova cada passo; o agente só executa o que estiver aprovado."
      action={
        <Button type="button" variant="outlined" color="inherit" size="small" onClick={modernization.reload}>
          Ler de novo
        </Button>
      }
    >
      <ResourceView
        resource={modernization}
        loading="Lendo o plano de modernização…"
        fallbackError="Não foi possível ler o plano de modernização."
      >
        {(value) => <ModernizationView client={client} projectId={projectId} value={value} onChange={modernization.reload} />}
      </ResourceView>
    </PageSection>
  );
}

function ModernizationView({
  client,
  projectId,
  value,
  onChange
}: {
  client: EngineClient;
  projectId: string;
  value: ProjectModernization;
  onChange: () => void;
}) {
  const lifecycle = planLifecycle(value);
  const meta = PLAN_LIFECYCLE[lifecycle];

  return (
    <div className={styles.stack}>
      <div className={styles.head}>
        <div className={styles.headMain}>
          <StatusBadge tone={meta.tone} icon={SUPPORT_ICON[meta.tone]}>
            {meta.label}
          </StatusBadge>
          <p className={styles.lead}>{meta.hint}</p>
          <p className={styles.path}>{value.planPath}</p>
        </div>
      </div>

      <VersionsPanel versions={value.versions} />

      {value.plan ? (
        <PlanView client={client} projectId={projectId} modernization={value} onChange={onChange} />
      ) : (
        <RequestPlanGuide path={value.planPath} />
      )}

      {value.plan ? (
        <CollapsibleSection title="Pedir um novo plano">
          <RequestPlanGuide path={value.planPath} />
        </CollapsibleSection>
      ) : null}
    </div>
  );
}

function VersionsPanel({ versions }: { versions: ProjectModernization['versions'] }) {
  if (versions.length === 0) return null;
  const summary = versionSummary(versions);

  return (
    <div className={styles.group}>
      <div className={styles.groupHead}>
        <h3 className={styles.groupTitle}>Versões atrás da recomendada</h3>
        <span className={styles.groupHint}>Comparação por escopo, situação e caminho de salto</span>
      </div>

      <MetricGrid aria-label="Resumo das versões" density="compact">
        <MetricItem label="Total" value={summary.total} hint="Escopos abaixo da recomendada" />
        <MetricItem
          label="Sem suporte"
          value={summary.unsupported}
          tone={summary.unsupported > 0 ? 'danger' : 'neutral'}
          hint="Legado sem suporte"
        />
        <MetricItem
          label="Legado suportado"
          value={summary.legacySupported}
          tone={summary.legacySupported > 0 ? 'warning' : 'neutral'}
          hint="Ainda recebe correções"
        />
        <MetricItem
          label="Parcialmente validado"
          value={summary.partial}
          tone={summary.partial > 0 ? 'warning' : 'neutral'}
          hint="Versão ou faixa incompleta"
        />
      </MetricGrid>

      <div className={styles.tableWrap}>
        <table className={styles.table}>
          <caption className="visually-hidden">Versões atrás da recomendada</caption>
          <thead>
            <tr>
              <th scope="col">Escopo</th>
              <th scope="col">Tecnologia</th>
              <th scope="col">Versão atual</th>
              <th scope="col">Status</th>
              <th scope="col">Caminho</th>
              <th scope="col">Recomendada</th>
            </tr>
          </thead>
          <tbody>
            {versions.map((finding) => (
              <VersionRows key={finding.id} finding={finding} />
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}

function VersionRows({ finding }: { finding: VersionFinding }) {
  const [open, setOpen] = useState(false);
  const tone = supportTone(finding.status);
  const path = upgradePath(finding);
  const scope = scopeLabel(finding.root);

  return (
    <>
      <tr>
        <th scope="row">
          <button
            type="button"
            className={styles.versionSummary}
            aria-expanded={open}
            aria-controls={`version-detail-${finding.id}`}
            onClick={() => setOpen((value) => !value)}
          >
            <span className={styles.versionId}>{finding.id}</span>
            <span>{scope}</span>
          </button>
        </th>
        <td data-label="Tecnologia">{finding.name}</td>
        <td data-label="Versão atual" className={styles.mono}>
          {finding.version ?? finding.cycle}
        </td>
        <td data-label="Status">
          <StatusBadge tone={tone} icon={SUPPORT_ICON[tone]} variant="label">
            {finding.statusLabel}
          </StatusBadge>
        </td>
        <td data-label="Caminho">
          <ul className={styles.hops} aria-label={`Caminho de ${finding.id}`}>
            {path.split(' → ').map((hop) => (
              <li key={hop} className={styles.hop}>
                {hop}
              </li>
            ))}
          </ul>
        </td>
        <td data-label="Recomendada" className={styles.mono}>
          {finding.target}
        </td>
      </tr>
      {open ? (
        <tr className={styles.detailRow}>
          <td colSpan={6}>
            <div id={`version-detail-${finding.id}`} className={styles.detailPanel}>
              <dl className={styles.facts}>
                <div>
                  <dt>Fim do suporte</dt>
                  <dd>{finding.eol ?? 'Não informado'}</dd>
                </div>
                <div>
                  <dt>Caminho completo</dt>
                  <dd className={styles.mono}>{path}</dd>
                </div>
              </dl>
              {finding.hops.length > 0 ? (
                <ul className={styles.guideList} aria-label={`Guias de salto de ${finding.id}`}>
                  {finding.hops.map((hop) => (
                    <li key={`${hop.from}-${hop.to}`}>
                      <span className={styles.mono}>
                        {hop.from} → {hop.to}
                      </span>
                      {hop.guide ? (
                        <>
                          {' · '}
                          <a className={styles.guideLink} href={hop.guide} target="_blank" rel="noreferrer">
                            {hop.guide}
                          </a>
                        </>
                      ) : null}
                    </li>
                  ))}
                </ul>
              ) : null}
            </div>
          </td>
        </tr>
      ) : null}
    </>
  );
}

function PlanView({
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
  const firstWaiting = plan.steps.find((step) => {
    const status = states.get(step.id)?.status ?? 'pending';
    return status === 'pending' || status === 'changed';
  })?.id;

  return (
    <div className={styles.stack} aria-label="Plano gravado">
      <div className={styles.headMain}>
        {plan.valid ? (
          <StatusLabel tone="success">Conferido pelo Spock</StatusLabel>
        ) : (
          <StatusLabel tone="warning">{failed.length} verificação(ões) falhando</StatusLabel>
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
              decidable={plan.valid}
              busy={action.busy}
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
  decidable,
  busy,
  defaultOpen,
  notice,
  onDecide
}: {
  step: ModernizationStep;
  state: StepState | undefined;
  divergences: Map<string, string>;
  decidable: boolean;
  busy: boolean;
  defaultOpen: boolean;
  notice: string | null;
  onDecide: (decision: 'approved' | 'rejected', rationale: string) => Promise<boolean>;
}) {
  const [rationale, setRationale] = useState('');
  const status = STATUS[state?.status ?? 'pending'];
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

          {decidable ? (
            <div className={styles.decide}>
              <TextField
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
                    <Button
                      type="button"
                      variant="outlined"
                      color="inherit"
                      size="small"
                      disabled={busy}
                      onClick={ask}
                    >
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

function RequestPlanGuide({ path }: { path: string }) {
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
