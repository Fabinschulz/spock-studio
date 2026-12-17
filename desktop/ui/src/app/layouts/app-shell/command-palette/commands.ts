import type { RecentProject } from '@/features/project-selection';
import { displayState, type ActivityFeed } from '@/features/runs';
import { executionPath, paths } from '@/shared/routing';
import type { AiTool } from '@/shared/schema';
import { formatEngineDate, runKindLabel } from '@/shared/utils';

import { AREAS, type NavArea } from '../navigation';
import { shortcutLabel, type ShortcutId } from '../shortcuts/shortcuts';

/** O que o próprio shell sabe fazer, sem trocar de tela. */
export type ShellAction = Extract<ShortcutId, 'rail' | 'activity' | 'terminal' | 'shortcuts'>;

export type CommandAction =
  | { kind: 'go'; to: string }
  | { kind: 'open-project'; recentId: string }
  | { kind: 'pick-project' }
  | { kind: 'shell'; action: ShellAction };

export type CommandGroup = 'O que você pode fazer' | 'Ações' | 'Atividade' | 'Telas' | 'Agentes' | 'Projetos';

export interface Command {
  id: string;
  group: CommandGroup;
  label: string;
  hint: string;
  /** O que acontece ao escolher, para quem ainda não conhece o nome. */
  description?: string;
  /** Texto que só a busca enxerga, como o nome técnico de uma tela ou o caminho de um projeto. */
  keywords: string;
  action: CommandAction;
}

const ACTIONS: readonly Command[] = [
  {
    id: 'action:pick-project',
    group: 'Ações',
    label: 'Abrir pasta de projeto',
    hint: 'Projeto',
    description: 'Escolha a pasta de um projeto para trabalhar nele.',
    keywords: 'conectar novo projeto selecionar pasta trocar',
    action: { kind: 'pick-project' }
  },
  {
    id: 'action:activity',
    group: 'Ações',
    label: 'Mostrar ou ocultar a atividade',
    hint: shortcutLabel('activity'),
    description: 'O que espera você e as últimas execuções, ao lado da tela.',
    keywords: 'tarefas feed painel aprovação',
    action: { kind: 'shell', action: 'activity' }
  },
  {
    id: 'action:terminal',
    group: 'Ações',
    label: 'Abrir o terminal do projeto',
    hint: shortcutLabel('terminal'),
    keywords: 'shell console linha de comando',
    action: { kind: 'shell', action: 'terminal' }
  },
  {
    id: 'action:rail',
    group: 'Ações',
    label: 'Recolher ou expandir a navegação',
    hint: shortcutLabel('rail'),
    keywords: 'recolher expandir painel lateral barra',
    action: { kind: 'shell', action: 'rail' }
  },
  {
    id: 'action:shortcuts',
    group: 'Ações',
    label: 'Ver os atalhos de teclado',
    hint: shortcutLabel('shortcuts'),
    keywords: 'ajuda teclas',
    action: { kind: 'shell', action: 'shortcuts' }
  }
];

// Telas que não estão no menu, mas que a busca precisa achar. `beside` é a tela do menu que a acompanha: a busca só
// oferece a de fora a quem vê essa, para o perfil achar pela busca o mesmo que acharia pelo menu.
const OFF_MENU: readonly { command: Command; beside?: string }[] = [
  {
    command: {
      id: 'screen:idea',
      group: 'Telas',
      label: 'Da ideia ao projeto',
      hint: 'Projetos',
      description: 'Descreva uma ideia e receba especificação, arquitetura e backlog.',
      keywords: 'especificação documentos arquitetura backlog novo projeto engenharia',
      action: { kind: 'go', to: paths.idea }
    }
  },
  // A Home prepara e inicia o mesmo pedido na conversa; a tela própria dele continua aberta à busca.
  {
    beside: 'cycle',
    command: {
      id: 'screen:requests',
      group: 'Telas',
      label: 'Pedidos',
      hint: 'Projetos',
      description: 'Descreva o que quer mudar e veja o impacto antes de mexer em qualquer arquivo.',
      keywords: 'pedido de engenharia workflow trabalho',
      action: { kind: 'go', to: paths.engineeringRequest }
    }
  }
];

function offMenuCommands(areas: readonly NavArea[]): Command[] {
  const shown = new Set(areas.flatMap((area) => area.items.map((item) => item.id)));
  return OFF_MENU.filter(({ beside }) => !beside || shown.has(beside)).map(({ command }) => command);
}

// As tarefas do dia a dia, em linguagem de quem as quer fazer. Cada uma leva a uma tela e herda a descrição dela.
const COMMON_TASKS: readonly { label: string; itemId: string }[] = [
  { label: 'Pedir uma mudança no projeto', itemId: 'requests' },
  { label: 'Revisar o que mudou no código', itemId: 'quality' },
  { label: 'Procurar segredos e riscos de segurança', itemId: 'security' },
  { label: 'Ver prazos e riscos dos projetos', itemId: 'portfolio' },
  { label: 'Perguntar sobre andamento e previsão', itemId: 'assistant' },
  { label: 'Conectar uma ferramenta, como GitHub ou Jira', itemId: 'integrations' }
];

/** O que a busca oferece antes de a pessoa escrever qualquer coisa. */
export function taskCommands(areas: readonly NavArea[] = AREAS): Command[] {
  const screens = [...areas.flatMap(areaCommands), ...offMenuCommands(areas)];
  return COMMON_TASKS.flatMap(({ label, itemId }): Command[] => {
    const screen = screens.find((command) => command.id === `screen:${itemId}`);
    if (!screen) return [];
    return [
      {
        id: `task:${itemId}`,
        group: 'O que você pode fazer',
        label,
        hint: screen.hint,
        description: screen.description,
        keywords: '',
        action: screen.action
      }
    ];
  });
}

function areaCommands(area: NavArea): Command[] {
  if (area.items.length === 0)
    return [
      {
        id: `screen:${area.id}`,
        group: 'Telas',
        label: area.label,
        hint: 'Aplicativo',
        description: area.description,
        keywords: area.keywords ?? '',
        action: { kind: 'go', to: area.to }
      }
    ];

  return area.items.flatMap((item): Command[] => {
    if (!item.to) return [];
    const own: Command = {
      id: `screen:${item.id}`,
      group: 'Telas',
      label: item.label,
      hint: area.label,
      description: item.description,
      keywords: [item.technical, item.keywords].filter(Boolean).join(' '),
      action: { kind: 'go', to: item.to }
    };
    // Cada aba vira um comando com o nome dela; a que é o próprio destino do item já está no comando dele.
    const tabs = (item.tabs ?? [])
      .filter((tab) => tab.to !== item.to)
      .map((tab): Command => ({
        id: `screen:${tab.id}`,
        group: 'Telas',
        label: tab.label,
        hint: `${area.label}, ${item.label}`,
        keywords: [tab.keywords, item.technical].filter(Boolean).join(' '),
        action: { kind: 'go', to: tab.to }
      }));
    return [own, ...tabs];
  });
}

function projectCommands(recents: readonly RecentProject[]): Command[] {
  return recents
    .filter((project) => project.available)
    .map((project) => ({
      id: `project:${project.id}`,
      group: 'Projetos' as const,
      label: project.displayName,
      hint: 'Abrir projeto',
      keywords: project.displayPath,
      action: { kind: 'open-project' as const, recentId: project.id }
    }));
}

// Sem texto, a lista já tem mais de trinta linhas: só as execuções mais urgentes e as mais recentes entram.
const TASK_LIMIT = 5;
const RECENT_LIMIT = 5;

function runCommands(feed: ActivityFeed | undefined): Command[] {
  if (!feed) return [];
  const toCommand = (run: ActivityFeed['tasks'][number], pending: boolean): Command => ({
    id: `run:${run.runId}`,
    group: 'Atividade',
    label: `${runKindLabel(run.kind)} · ${run.projectName}`,
    hint: displayState(run),
    description: `Iniciada ${formatEngineDate(run.startedAt)}. Abre o detalhe da execução.`,
    keywords: pending ? 'tarefa pendente' : 'execução recente',
    action: { kind: 'go', to: executionPath(run.runId) }
  });
  return [
    ...feed.tasks.slice(0, TASK_LIMIT).map((run) => toCommand(run, true)),
    ...feed.recent.slice(0, RECENT_LIMIT).map((run) => toCommand(run, false))
  ];
}

/** Cada ferramenta de IA instalada leva à tela onde a pessoa a escolhe; quem procura pelo nome dela a acha. */
function agentCommands(tools: readonly AiTool[]): Command[] {
  return tools.map((tool) => ({
    id: `agent:${tool.id}`,
    group: 'Agentes',
    label: tool.name,
    hint: tool.version ? `Instalado, ${tool.version}` : 'Instalado',
    description: 'Ferramenta de IA deste computador. Abre Agentes de IA, onde você a escolhe.',
    keywords: `${tool.binary} agente assistente ferramenta de IA`,
    action: { kind: 'go', to: paths.agents }
  }));
}

/** O que o motor sabe e a paleta mostra além do que o aplicativo já conhece; sem resposta dele, fica de fora. */
export interface CommandSources {
  feed?: ActivityFeed;
  tools?: readonly AiTool[];
  /** As áreas do menu dos perfis escolhidos; sem elas, todas. */
  areas?: readonly NavArea[];
}

export function buildCommands(
  recents: readonly RecentProject[],
  { feed, tools = [], areas = AREAS }: CommandSources = {}
): Command[] {
  return [
    ...ACTIONS,
    ...runCommands(feed),
    ...areas.flatMap(areaCommands),
    ...offMenuCommands(areas),
    ...agentCommands(tools),
    ...projectCommands(recents)
  ];
}
