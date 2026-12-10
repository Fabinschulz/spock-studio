import type { ProjectHarness, WorkflowSnapshot } from '@/shared/schema';

import { harnessBrief } from './harness-brief';

/**
 * A entrega da tarefa a um agente (Claude Code, Cursor, Codex): o texto que a pessoa leva ao agente e o nome da branch
 * em que ele trabalha. O Spock não escreve código nesta execução; ele entrega ao agente a análise que fez e as regras de
 * entrega (branch própria, revisão antes do PR, nada de merge). O agente cria a branch e o PR; o motor só confere.
 */

type Impact = NonNullable<NonNullable<WorkflowSnapshot['result']>['impact']>;

export type HandoffTask = {
  /** A chave da tarefa no Jira/GitHub (APP-123), quando o pedido veio dela. */
  key: string | null;
  /** O texto que a pessoa pediu, ou o título da tarefa. */
  title: string;
};

const TASK_REQUEST = /^\s*Atuar na tarefa\s+([A-Za-z][A-Za-z0-9]*-\d+|#?\d+)\s*[:：-]\s*(.*)$/s;
const MAX_BRANCH = 60;
const MAX_LIST = 8;
const MAX_ITEM = 240;

/** O pedido aberto pela lista de tarefas do Início ("Atuar na tarefa APP-123: título") leva a chave da tarefa. */
export function taskOf(goal: string): HandoffTask {
  const match = TASK_REQUEST.exec(goal);
  const [, key, title] = match ?? [];
  if (!key) return { key: null, title: goal.trim() };
  return { key: key.replace(/^#/, ''), title: (title ?? '').trim() || goal.trim() };
}

const JIRA_KEY = /^[A-Za-z][A-Za-z0-9]*-\d+$/;

/** A chave que serve para procurar o PR: só a do Jira. O número solto de uma issue do GitHub aparece em qualquer título. */
export function searchKey(task: HandoffTask): string | null {
  return task.key && JIRA_KEY.test(task.key) ? task.key : null;
}

function slug(text: string): string {
  return text
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '');
}

/** `spock/app-123-corrigir-timeout`: curta, só ASCII, sem espaço, e reconhecível como obra do Spock. */
export function branchFor(task: HandoffTask, runId: string): string {
  const key = task.key ? slug(task.key) : '';
  const title = slug(task.title).split('-').slice(0, 6).join('-');
  const fallback = slug(runId).slice(-8) || 'tarefa';
  const name = [key, title].filter(Boolean).join('-') || fallback;
  return `spock/${name}`.slice(0, MAX_BRANCH).replace(/-+$/g, '');
}

function clip(text: string): string {
  const flat = text.replace(/\s+/g, ' ').trim();
  return flat.length > MAX_ITEM ? `${flat.slice(0, MAX_ITEM - 1).trimEnd()}…` : flat;
}

function list(label: string, items: readonly string[]): string[] {
  if (items.length === 0) return [];
  const shown = items.slice(0, MAX_LIST).map((item) => `- ${clip(item)}`);
  const more = items.length > MAX_LIST ? [`- (mais ${items.length - MAX_LIST})`] : [];
  return [`${label}:`, ...shown, ...more];
}

export type HandoffInput = {
  runId: string;
  goal: string;
  task: HandoffTask;
  branch: string;
  summary: string | null;
  impact: Impact | null;
  /** A pasta de trabalho que o Spock já preparou para a tarefa; sem ela, o agente cria a branch na pasta do projeto. */
  workspacePath?: string | null;
  /** O harness que o projeto já tem; nulo quando a leitura falhou (o pedido então só manda seguir as instruções, se houver). */
  harness?: ProjectHarness | null;
};

/**
 * O texto que a pessoa cola no agente. As ferramentas citadas são as do MCP que o Spock grava no projeto; sem ele, o
 * agente ainda recebe a análise e as regras, só não consegue conferir a entrega pelo Spock.
 */
export function buildAgentPrompt({
  runId,
  goal,
  task,
  branch,
  summary,
  impact,
  workspacePath = null,
  harness = null
}: HandoffInput): string {
  const headline = task.key ? `${task.key} - ${task.title}` : task.title;
  const analysis = [
    ...(summary ? [clip(summary)] : []),
    ...(impact ? [...list('Áreas afetadas', impact.areas), ...list('Riscos', impact.risks)] : [])
  ];

  const lines = [
    'Implemente a tarefa abaixo neste projeto, a partir da análise que o Spock já fez.',
    '',
    `TAREFA: ${headline}`,
    ...(goal.trim() !== task.title ? ['', 'PEDIDO ORIGINAL:', goal.trim()] : []),
    ...(analysis.length > 0 ? ['', `ANÁLISE DO SPOCK (execução ${runId}):`, ...analysis] : []),
    '',
    ...harnessBrief(harness),
    '',
    'COMO TRABALHAR:',
    task.key
      ? `1. Leia a tarefa completa com a ferramenta spock_work_item_context (key: ${task.key}) e o contexto com spock_context_bootstrap (intent: development).`
      : '1. Leia o contexto do projeto com a ferramenta spock_context_bootstrap (intent: development).',
    workspacePath
      ? `2. O Spock já preparou uma pasta de trabalho isolada para esta tarefa, na branch ${branch}: ${workspacePath}. Trabalhe só nela, sem criar outra branch nem mexer na pasta principal do projeto. Se as ferramentas do Spock não aparecerem aí, o arquivo de MCP do projeto não está versionado: use a análise abaixo e siga.`
      : `2. Crie a branch ${branch} a partir da branch principal atualizada e trabalhe só nela.`,
    '3. Faça só o que a tarefa pede, em passos pequenos, e rode os testes do projeto.',
    '4. Antes de abrir o PR, chame spock_review_changes e depois spock_delivery_check; corrija o que apontarem.',
    `5. Abra o PR para a branch principal, com ${task.key ?? 'o título da tarefa'} no título. Não faça merge.`,
    '6. Termine dizendo o link do PR e o que ficou de fora.'
  ];
  return lines.join('\n');
}
