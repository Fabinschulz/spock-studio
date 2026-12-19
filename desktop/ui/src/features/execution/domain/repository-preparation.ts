import type { PreparationDecision, PreparationOutcome, PreparedWorkspace, RepositoryResolution } from '@/shared/schema';

import type { TaskEnvironmentState } from '../hooks/use-task-environment';
import { indexStateText } from './environment-attention';
import type { RepositoryChoices } from '../service/repository-api';

export type PreparationTone = 'neutral' | 'info' | 'success' | 'warning' | 'danger';

export interface PreparationRow {
  label: string;
  value: string;
}

export interface PreparationView {
  tone: PreparationTone;
  /** O estado em poucas palavras, para o selo do cartão. */
  status: string;
  rows: PreparationRow[];
  /** O que o motor disse e a pessoa precisa ler (motivo do bloqueio, o que fazer). */
  message: string | null;
  /** Avisos que não impedem o preparo (árvore suja, submódulos, base desatualizada). */
  warnings: string[];
  steps: { id: string; label: string; status: 'done' | 'skipped' | 'warning' | 'failed'; detail: string | null }[];
  decision: PreparationDecision | null;
  /** Falta saber qual repositório: o cartão oferece o endereço e a lista do GitHub. */
  needsRepository: boolean;
  /** Só há o que fazer quando o motor consegue criar o ambiente (ou retomá-lo). */
  canPrepare: boolean;
}

/** Diz de onde veio a base, já em frase completa: "main, " + isto. */
const BASE_FRESHNESS: Record<PreparedWorkspace['baseFreshness'], string> = {
  fetched: 'a partir da versão do servidor, buscada agora',
  offline: 'a partir da última versão conhecida (o servidor não respondeu)',
  skipped: 'a partir da versão que já estava neste computador',
  resumed: 'a mesma de quando o ambiente foi criado'
};

function treeText(local: RepositoryResolution['local']): string {
  if (!local) return 'Não consultada';
  if (local.state === 'directory_missing') return 'A pasta não existe mais';
  if (local.state === 'not_repository') return 'A pasta não é um repositório git';
  if (local.state === 'git_unavailable') return 'O git não está disponível';
  const where = local.detached ? 'HEAD solto' : (local.branch ?? 'sem branch');
  if (!local.tree) return where;
  if (local.tree.clean) return `${where}, sem alterações`;
  const count = local.tree.staged + local.tree.modified + local.tree.untracked + local.tree.conflicted;
  return `${where}, ${count} arquivo(s) com alterações (ficam intactos)`;
}

function repositoryText(resolution: RepositoryResolution): string {
  if (resolution.remote) return resolution.remote;
  if (resolution.remoteUrl) return resolution.remoteUrl;
  return resolution.state === 'ready' ? 'Local, sem remoto' : 'Ainda não definido';
}

function baseRows(workBranch: string, base: string): PreparationRow[] {
  return [
    { label: 'Branch-base', value: base },
    { label: 'Branch de trabalho', value: workBranch }
  ];
}

/**
 * O que dá para dizer antes de criar qualquer coisa, com a leitura do motor (`repo.resolve`) e o ambiente que a tarefa já
 * tem (`taskenv.status`, o mesmo estado que o cartão do agente mostra). Um ambiente que existe nunca aparece como "ainda
 * não preparado": `repo.resolve` só diz qual projeto e repositório a tarefa usa, não se a pasta de trabalho já foi criada.
 */
export function viewOfResolution(
  resolution: RepositoryResolution,
  workBranch: string,
  environment: TaskEnvironmentState = { status: 'unknown' },
  chosenBase?: string
): PreparationView {
  const existing = environment.status === 'ready' ? environment.environment : null;
  const rows: PreparationRow[] = [];
  if (resolution.displayName) rows.push({ label: 'Projeto', value: resolution.displayName });
  rows.push({ label: 'Repositório', value: repositoryText(resolution) });
  if (resolution.state === 'ready') rows.push({ label: 'Pasta original', value: treeText(resolution.local) });
  if (existing) {
    rows.push({ label: 'Ambiente', value: `Pronto em ${existing.worktreePath ?? 'pasta não informada'}` });
    rows.push(...baseRows(workBranch, existing.base ?? 'Não registrada'));
  } else {
    rows.push({ label: 'Ambiente', value: 'Ainda não preparado' });
    rows.push(
      ...baseRows(
        workBranch,
        chosenBase ? `${chosenBase} (escolhida por você)` : 'Definida ao preparar: develop, depois master, depois main'
      )
    );
  }

  const common = { rows, warnings: [], steps: [], decision: null };
  switch (resolution.state) {
    case 'ready':
      return {
        ...common,
        tone: existing ? 'success' : 'info',
        status: existing ? 'Ambiente pronto' : 'Pronto para preparar',
        message: null,
        needsRepository: false,
        canPrepare: true
      };
    case 'to_clone':
      return {
        ...common,
        tone: 'info',
        status: 'Será baixado',
        message:
          'Este repositório não está neste computador. O Spock baixa uma cópia própria, separada das suas pastas.',
        needsRepository: false,
        canPrepare: true
      };
    case 'needs_choice':
      return {
        ...common,
        tone: 'warning',
        status: 'Escolha o projeto',
        message: resolution.reason,
        needsRepository: false,
        canPrepare: false
      };
    case 'needs_repository':
      return {
        ...common,
        tone: 'warning',
        status: 'Falta o repositório',
        message: resolution.reason,
        needsRepository: true,
        canPrepare: false
      };
    case 'unavailable':
      return {
        ...common,
        tone: 'danger',
        status: 'Indisponível',
        message: resolution.reason ?? 'Não consegui usar a pasta deste projeto.',
        needsRepository: true,
        canPrepare: false
      };
  }
}

const OUTCOME_STATUS: Record<PreparationOutcome['state'], { tone: PreparationTone; status: string }> = {
  ready: { tone: 'success', status: 'Ambiente pronto' },
  needs_decision: { tone: 'warning', status: 'Falta uma decisão' },
  needs_repository: { tone: 'warning', status: 'Falta o repositório' },
  blocked: { tone: 'danger', status: 'Não foi possível preparar' }
};

/** O resultado de `repo.prepare`: o ambiente criado ou retomado, ou o motivo de não ter seguido. */
export function viewOfOutcome(outcome: PreparationOutcome, workBranch: string): PreparationView {
  const { tone, status } = OUTCOME_STATUS[outcome.state];
  const workspace = outcome.workspace;
  const resolution = outcome.resolution;
  const rows: PreparationRow[] = [];
  if (resolution?.displayName) rows.push({ label: 'Projeto', value: resolution.displayName });
  if (resolution) rows.push({ label: 'Repositório', value: repositoryText(resolution) });
  if (workspace) {
    rows.push({
      label: 'Pasta original',
      value: workspace.originalTree
        ? workspace.originalTree.clean
          ? `${workspace.originalTree.branch ?? 'sem branch'}, sem alterações (não foi tocada)`
          : `${workspace.originalTree.branch ?? 'sem branch'}, com alterações suas (não foram tocadas)`
        : 'Não foi tocada'
    });
    rows.push({
      label: 'Ambiente',
      value: `${workspace.created ? 'Criado' : 'Retomado'} em ${workspace.workingDirectory}`
    });
    rows.push({
      label: 'Branch-base',
      value: `${workspace.baseBranch}, ${BASE_FRESHNESS[workspace.baseFreshness]}`
    });
    rows.push({ label: 'Branch de trabalho', value: workspace.workBranch });
    if (workspace.index) rows.push({ label: 'Índice do projeto', value: indexStateText(workspace.index) });
  } else {
    rows.push({ label: 'Ambiente', value: 'Não criado' });
    rows.push({ label: 'Branch de trabalho', value: workBranch });
  }
  return {
    tone,
    status,
    rows,
    message: outcome.message,
    warnings: workspace?.warnings ?? [],
    steps: outcome.steps,
    decision: outcome.decision,
    needsRepository: outcome.state === 'needs_repository',
    // Bloqueado: pode tentar de novo. Pronto, decisão e repositório faltando têm o próprio caminho.
    canPrepare: outcome.state === 'blocked'
  };
}

/**
 * O que cada resposta do motor decide. As opções chegam como texto livre ("A do servidor…"); o valor é que diz qual
 * escolha o motor espera de volta: um projeto, uma branch ou a origem da base.
 */
export function applyDecision(
  decision: PreparationDecision,
  value: string,
  current: RepositoryChoices
): RepositoryChoices {
  if (decision.code === 'REPO_CHOOSE_PROJECT') return { ...current, projectId: value };
  if (decision.code === 'REPO_BASE_LOCAL_AHEAD')
    return { ...current, baseSource: value === 'local' ? 'local' : 'remote' };
  return { ...current, baseBranch: value };
}

/**
 * Depois de criar, o cartão repete o preparo só para gravar o caminho do ambiente no pedido ao agente. Para o motor isso é uma
 * retomada, mas para a pessoa o que aconteceu foi a criação: vale o resultado da primeira chamada (criado agora, base buscada,
 * passos e o que foi levado ao PR), com o pedido atualizado. Se o ambiente já existia, as duas dizem "retomado" e só os passos
 * de download pedidos são mantidos.
 */
export function keepFirstResult(first: PreparationOutcome, second: PreparationOutcome): PreparationOutcome {
  if (first.workspace?.created && second.workspace) {
    return { ...first, workspace: { ...first.workspace, briefPath: second.workspace.briefPath } };
  }
  return keepOptionalSteps(first, second);
}

/** Os passos que só existem quando a pessoa pediu o download (`submodules` e `lfs`). */
const OPTIONAL_STEP_IDS = new Set(['submodules', 'lfs']);

/**
 * Repetir o preparo para retomar o ambiente (agora com o caminho no pedido) não baixa nada de novo, então a segunda resposta
 * não traz o resultado dos submódulos e do LFS. Eles continuam na lista, vindos da primeira.
 */
export function keepOptionalSteps(first: PreparationOutcome, second: PreparationOutcome): PreparationOutcome {
  const earlier = first.steps.filter((step) => OPTIONAL_STEP_IDS.has(step.id));
  if (earlier.length === 0) return second;
  const byId = new Map(earlier.map((step) => [step.id, step]));
  const steps = second.steps.map((step) => byId.get(step.id) ?? step);
  const present = new Set(steps.map((step) => step.id));
  return { ...second, steps: [...steps, ...earlier.filter((step) => !present.has(step.id))] };
}
