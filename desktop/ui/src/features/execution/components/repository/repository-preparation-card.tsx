import { SelectInput } from '@/shared/components';
import { AttentionList, StatusChip, SurfaceCard } from '@/shared/components/ui';
import { RefreshButton } from '@/shared/components/ui/molecules';
import type { BaseBranchOptions, ExecutionIntelligence, PreparationDecision, ProjectHarness } from '@/shared/schema';
import { Button, Checkbox } from '@mariliz/ui-kit';
import { useId, useState, type ReactNode } from 'react';

import { environmentAttention } from '../../domain/environment-attention';
import { harnessNotVersioned } from '../../domain/harness-versioning';
import { viewOfOutcome, viewOfResolution, type PreparationView } from '../../domain/repository-preparation';
import type { PrepareOptions } from '../../service/repository-api';
import type { CatalogState, RepositoryPreparationState } from '../../hooks/use-repository-preparation';
import type { TaskEnvironmentState } from '../../hooks/use-task-environment';
import { IntelligenceSummary } from './intelligence-summary';
import styles from './repository-preparation-card.module.scss';
import { RepositoryPicker } from './repository-picker';

interface RepositoryPreparationCardProps {
  state: RepositoryPreparationState;
  catalog: CatalogState;
  /** A branch em que o agente vai trabalhar; aparece mesmo antes de o ambiente existir. */
  workBranch: string;
  /**
   * O ambiente da tarefa, o mesmo estado que o cartão do agente lê. Existindo, o cartão o mostra como pronto e retomar não
   * baixa nada novo, então as caixas de download não aparecem.
   */
  environment?: TaskEnvironmentState;
  /**
   * O harness do projeto, lido da pasta dele com a conferência de que está na base. Quando o que o Configurar aplicou ainda não foi
   * commitado, o cartão diz antes de criar o ambiente: ele nasce sem esses arquivos e o agente para.
   */
  harness?: ProjectHarness | null;
  /** O que nasceu de inteligência na tarefa (conhecimento, decisões, regras, skills, agentes); só vale com o ambiente pronto. */
  execution?: ExecutionIntelligence | null;
  /**
   * `options` só tem as chaves que a pessoa marcou. `baseBranch` é a base que ela escolheu: vazio, a regra padrão; ausente,
   * ela não mexeu na escolha (vale o que já tinha decidido).
   */
  onPrepare: (options: PrepareOptions, baseBranch?: string) => void;
  /** Relê o harness do projeto; o aviso de "ainda não está na base" some quando a pessoa o commita e confere de novo. */
  onRecheckHarness?: () => void;
  onDecide: (decision: PreparationDecision, value: string, options: PrepareOptions) => void;
  onChooseRepository: (url: string) => void;
  onSearchGitHub: (query: string) => void;
  /** A conferência "Antes de começar", dentro deste cartão: o que falta e o ambiente são um bloco só. */
  preflight?: ReactNode;
}

const STEP_MARK: Record<'done' | 'skipped' | 'warning' | 'failed', string> = {
  done: 'Feito',
  skipped: 'Pulado',
  warning: 'Atenção',
  failed: 'Falhou'
};

function viewOf(
  state: RepositoryPreparationState,
  workBranch: string,
  environment: TaskEnvironmentState,
  chosenBase: string | undefined
): PreparationView | null {
  if (state.status === 'resolved') return viewOfResolution(state.resolution, workBranch, environment, chosenBase);
  if (state.status === 'done') return viewOfOutcome(state.outcome, workBranch);
  return null;
}

/**
 * "Ambiente da tarefa": qual projeto e repositório a tarefa usa, onde o agente vai trabalhar e a partir de qual base. Mostra
 * o que o Spock sabe antes de criar qualquer coisa, e o que ele fez depois. Quando falta uma decisão, pergunta; quando algo
 * impede, diz o motivo e o que fazer. A pasta original do projeto nunca é alterada por esta preparação.
 */
export function RepositoryPreparationCard({
  state,
  catalog,
  workBranch,
  environment = { status: 'unknown' },
  harness = null,
  execution = null,
  onPrepare,
  onRecheckHarness,
  onDecide,
  onChooseRepository,
  onSearchGitHub,
  preflight
}: RepositoryPreparationCardProps) {
  const titleId = useId();
  const [confirming, setConfirming] = useState(false);
  // Só vale para esta preparação: nada é guardado fora do cartão, e começa sempre desmarcado.
  const [submodules, setSubmodules] = useState(false);
  const [lfs, setLfs] = useState(false);
  // Só vale para esta preparação, como as caixas de download. Vazio é a regra padrão; indefinido, a pessoa não mexeu.
  const [base, setBase] = useState<string | undefined>(undefined);
  const options: PrepareOptions = { ...(submodules ? { submodules: true } : {}), ...(lfs ? { lfs: true } : {}) };
  const environmentExists = environment.status === 'ready';
  const view = viewOf(state, workBranch, environment, base);
  const bases = state.status === 'resolved' ? state.bases : null;
  const busy = state.status === 'resolving' || state.status === 'preparing';
  const ready = state.status === 'done' && state.outcome.state === 'ready';
  // Depois do preparo o aviso vem do próprio resultado (a lista de avisos, já com a base escolhida); antes, da leitura do projeto.
  const notVersioned = state.status === 'done' && state.outcome.workspace ? null : harnessNotVersioned(harness);
  // Os avisos do preparo, o harness fora da base e o frescor do índice, em uma lista só.
  const attention = view
    ? environmentAttention({
        warnings: view.warnings,
        harnessNotVersioned: view.canPrepare ? notVersioned : null,
        index: state.status === 'done' ? state.outcome.workspace?.index : null
      })
    : [];

  return (
    <SurfaceCard as="section" className={styles.root} aria-labelledby={titleId} data-testid="repository-preparation">
      <div className={styles.header}>
        <h2 id={titleId} className={styles.title}>
          Ambiente da tarefa
        </h2>
        {view ? <StatusChip tone={view.tone}>{view.status}</StatusChip> : null}
      </div>

      {preflight}

      {state.status === 'idle' ? (
        <p className={styles.hint}>
          O Spock lê o projeto e prepara o ambiente depois que a conferência acima liberar a tarefa.
        </p>
      ) : null}
      {state.status === 'resolving' ? <p className={styles.hint}>Lendo o projeto…</p> : null}
      {state.status === 'preparing' ? (
        <p role="status" className={styles.hint}>
          Preparando o ambiente. Em um repositório novo, baixar pode levar alguns minutos.
        </p>
      ) : null}
      {state.status === 'failed' ? (
        <>
          <p role="alert" className={styles.warning}>
            {state.message}
          </p>
          <div className={styles.row}>
            <Button type="button" size="small" variant="outlined" onClick={() => onPrepare(options)}>
              Tentar de novo
            </Button>
          </div>
        </>
      ) : null}

      {view ? (
        <>
          <dl className={styles.facts}>
            {view.rows.map((row) => (
              <div key={row.label}>
                <dt>{row.label}</dt>
                <dd>{row.value}</dd>
              </div>
            ))}
          </dl>

          {view.message ? (
            <p
              role={view.tone === 'danger' ? 'alert' : 'status'}
              className={view.tone === 'danger' ? styles.warning : styles.hint}
            >
              {view.message}
            </p>
          ) : null}
          <AttentionList
            items={attention.map((item) => ({
              id: item.id,
              tone: item.tone,
              text: item.text,
              action:
                item.action === 'recheck-harness' && onRecheckHarness ? (
                  <RefreshButton label="Conferir de novo" onClick={onRecheckHarness} />
                ) : undefined
            }))}
            emptyText={ready ? 'Nada pede atenção.' : undefined}
          />

          {view.decision ? (
            <div role="group" aria-label={view.decision.question} className={styles.decision}>
              <p className={styles.question}>{view.decision.question}</p>
              <div className={styles.row}>
                {view.decision.options.map((option) => (
                  <Button
                    key={option.value}
                    type="button"
                    size="small"
                    variant="outlined"
                    onClick={() => onDecide(view.decision!, option.value, options)}
                  >
                    {option.label}
                  </Button>
                ))}
              </div>
            </div>
          ) : null}

          {view.needsRepository ? (
            <RepositoryPicker catalog={catalog} onChoose={onChooseRepository} onSearch={onSearchGitHub} />
          ) : null}

          {view.steps.length > 0 ? (
            <details className={styles.steps}>
              <summary>Ver o que o Spock fez</summary>
              <ol>
                {view.steps.map((step) => (
                  <li key={step.id}>
                    <strong>{STEP_MARK[step.status]}:</strong> {step.label}
                    {step.detail ? `: ${step.detail}` : ''}
                  </li>
                ))}
              </ol>
            </details>
          ) : null}

          {view.canPrepare && !view.decision ? (
            state.status === 'resolved' && confirming ? (
              <>
                <p className={styles.hint}>{createsText(state.resolution.state, workBranch, base)}</p>
                {environmentExists || !bases ? null : (
                  <BasePicker bases={bases} value={base ?? ''} onChange={setBase} />
                )}
                {environmentExists ? null : (
                  <div className={styles.downloads}>
                    <Checkbox
                      label="Baixar os submódulos"
                      description="Só github.com. Outros servidores ficam de fora; os arquivos vão para a pasta da tarefa."
                      checked={submodules}
                      onChange={(_, checked) => setSubmodules(checked)}
                    />
                    <Checkbox
                      label="Baixar os arquivos grandes (Git LFS)"
                      description="Exige git-lfs neste computador. O Spock recusa acima de 500 MB."
                      checked={lfs}
                      onChange={(_, checked) => setLfs(checked)}
                    />
                  </div>
                )}
                <div className={styles.row}>
                  <Button
                    type="button"
                    size="small"
                    variant="contained"
                    onClick={() => {
                      setConfirming(false);
                      onPrepare(options, base);
                    }}
                  >
                    Criar ambiente
                  </Button>
                  <Button type="button" size="small" variant="text" onClick={() => setConfirming(false)}>
                    Cancelar
                  </Button>
                </div>
              </>
            ) : (
              <div className={styles.row}>
                <Button
                  type="button"
                  size="small"
                  variant="contained"
                  disabled={busy}
                  onClick={state.status === 'done' ? () => onPrepare(options, base) : () => setConfirming(true)}
                >
                  {state.status === 'done' ? 'Tentar de novo' : 'Preparar o ambiente'}
                </Button>
                <p className={styles.hint}>
                  {environmentExists
                    ? 'O ambiente já existe. Preparar de novo o retoma, sem baixar nada novo.'
                    : 'Sem isso, o agente cria a branch na pasta do projeto. Com isso, ele trabalha numa pasta separada.'}
                </p>
              </div>
            )
          ) : null}
          <IntelligenceSummary
            carry={state.status === 'done' ? state.outcome.workspace?.intelligence : null}
            inspection={harness?.intelligence}
            execution={execution}
            fromRepository={harness?.versioning?.state === 'versioned'}
          />
          {ready ? (
            <p className={styles.hint}>
              O agente trabalha só na pasta do ambiente. Abra o agente nela, não na pasta principal do projeto.
            </p>
          ) : null}
        </>
      ) : null}
    </SurfaceCard>
  );
}

const DEFAULT_BASE_VALUE = '';

function optionLabel(branch: BaseBranchOptions['branches'][number]): string {
  const local = branch.remote ? '' : 'só neste computador';
  if (branch.task) return `${branch.name} (outra tarefa do Spock${local ? `, ${local}` : ''})`;
  return local ? `${branch.name} (${local})` : branch.name;
}

/**
 * A base da tarefa: a regra padrão ou uma branch existente. Uma tarefa que depende de outra ainda num PR aberto parte da
 * branch dessa outra, senão o ambiente nasce sem o trabalho anterior.
 */
function BasePicker({
  bases,
  value,
  onChange
}: {
  bases: BaseBranchOptions;
  value: string;
  onChange: (value: string) => void;
}) {
  const chosen = bases.branches.find((branch) => branch.name === value);
  const standard = bases.default ?? 'develop, depois master, depois main';
  return (
    <div className={styles.downloads}>
      <SelectInput
        label="Base da tarefa"
        fullWidth
        value={value}
        onChange={(event) => onChange(String(event.target.value))}
        options={[
          { value: DEFAULT_BASE_VALUE, label: `Padrão: ${standard}` },
          ...bases.branches.map((branch) => ({ value: branch.name, label: optionLabel(branch) }))
        ]}
      />
      <p className={styles.hint}>
        {chosen?.task
          ? 'A tarefa parte do trabalho dessa branch, que ainda pode mudar, e o PR dela é aberto contra ela. Depois que a outra for mesclada, aponte o PR para a branch principal.'
          : 'Escolha outra branch só quando esta tarefa depende de um PR que ainda não foi mesclado.'}
      </p>
    </div>
  );
}

/** O que será gravado, dito antes de a pessoa confirmar. A pasta dela e a branch aberta nunca entram. */
function createsText(
  resolution: 'ready' | 'to_clone' | 'needs_choice' | 'needs_repository' | 'unavailable',
  workBranch: string,
  chosenBase: string | undefined
): string {
  const from = chosenBase
    ? `a partir da branch ${chosenBase}, que você escolheu`
    : 'a partir da base (develop, depois master, depois main, atualizada do servidor quando ele responder)';
  const folder =
    'uma pasta de trabalho separada na pasta de dados do Spock. Sua pasta, a branch aberta e as alterações em andamento não mudam, e os hooks do projeto não rodam.';
  if (resolution === 'to_clone') {
    return `O Spock vai baixar uma cópia do repositório para a pasta de dados dele (sem rodar hooks; submódulos e arquivos LFS só se você marcar abaixo) e criar nela a branch ${workBranch}, ${chosenBase ? `a partir da branch ${chosenBase}, que você escolheu,` : 'a partir da base,'} numa pasta de trabalho separada. Nada é gravado nas suas pastas.`;
  }
  return `O Spock vai criar a branch ${workBranch}, ${from}, e ${folder}`;
}
