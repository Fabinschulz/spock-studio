import type { IdeSetupOutcome } from '@/shared/schema';

export const SERVER_NAME = 'spock';

/** Como cada ferramenta aparece para a pessoa; a chave é o id que o motor usa. */
export const IDE_NAMES: Readonly<Record<string, string>> = {
  'claude-code': 'Claude Code',
  codex: 'Codex CLI',
  cursor: 'Cursor',
  gemini: 'Gemini CLI'
};

export interface IdeSetup {
  id: string;
  name: string;
  /** Uma linha no cartão de escolha. */
  blurb: string;
  how: string;
  /** O que o Spock faz sozinho ao configurar, dito antes do clique para a pessoa saber o que vai mudar na máquina dela. */
  auto: string;
  snippet: string;
  /** Pedido curto para a pessoa confirmar que a IDE enxerga o Spock. */
  verifyPrompt: string;
}

export const IDE_GUIDE_STEPS = [
  { id: 'choose', label: 'Escolha a IDE' },
  { id: 'copy', label: 'Configure o Spock' },
  { id: 'restart', label: 'Reinicie e teste' }
] as const;

export type IdeGuideStepId = (typeof IDE_GUIDE_STEPS)[number]['id'];

/**
 * Nome do servidor de uma conexão restrita a um projeto. Outro nome que o global, para os dois conviverem na mesma
 * ferramenta sem um sobrescrever o outro.
 */
export function scopedServerName(project: { projectId: string; displayName: string }): string {
  const slug = project.displayName
    .normalize('NFD')
    .replace(/\p{M}/gu, '')
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, 30)
    .replace(/-+$/g, '');
  return `${SERVER_NAME}-${slug || project.projectId}`;
}

/** O passo de cada ferramenta para registrar o servidor MCP do Spock, a partir do executável do motor. */
export function ideSetups(command: string, args: readonly string[], serverName: string = SERVER_NAME): IdeSetup[] {
  const launch = [`"${command}"`, ...args].join(' ');
  return [
    {
      id: 'claude-code',
      name: IDE_NAMES['claude-code']!,
      blurb: 'CLI, registro no usuário',
      how: 'Rode no terminal. Fica registrado no seu usuário, então vale em qualquer pasta: o servidor lê só este projeto, mas fora de outro projeto do Spock uma chamada sem projeto recebe este.',
      auto: 'O Spock roda claude mcp add no seu usuário e troca o registro deste projeto, se já existir. Nenhum outro servidor seu é alterado.',
      snippet: `claude mcp add --scope user ${serverName} -- ${launch}`,
      verifyPrompt: 'Liste as ferramentas MCP do Spock disponíveis neste projeto.'
    },
    {
      id: 'codex',
      name: IDE_NAMES['codex']!,
      blurb: 'CLI, registro no usuário',
      how: 'Rode no terminal. Fica registrado no seu usuário, então vale em qualquer pasta: o servidor lê só este projeto, mas fora de outro projeto do Spock uma chamada sem projeto recebe este.',
      auto: 'O Spock roda codex mcp add no seu usuário e troca o registro deste projeto, se já existir. Nenhum outro servidor seu é alterado.',
      snippet: `codex mcp add ${serverName} -- ${launch}`,
      verifyPrompt: 'Liste as ferramentas MCP do Spock disponíveis neste projeto.'
    },
    {
      id: 'cursor',
      name: IDE_NAMES['cursor']!,
      blurb: 'MCP do usuário + Harness no projeto',
      how: 'Junte ao ~/.cursor/mcp.json do seu usuário (crie o arquivo se não existir). A regra .mdc, o AGENTS.md e os hooks do projeto vêm da tela Configurar.',
      auto: 'O Spock junta este servidor ao ~/.cursor/mcp.json (cópia de segurança do original), sem apagar outros servidores. Para a ligação completa do projeto, use também Configurar.',
      snippet: JSON.stringify({ mcpServers: { [serverName]: { command, args } } }, null, 2),
      verifyPrompt: 'Liste as ferramentas MCP do Spock disponíveis neste projeto.'
    },
    {
      id: 'gemini',
      name: IDE_NAMES['gemini']!,
      blurb: 'CLI, registro no usuário',
      how: 'Rode no terminal. Fica registrado no seu usuário, então vale em qualquer pasta: o servidor lê só este projeto, mas fora de outro projeto do Spock uma chamada sem projeto recebe este.',
      auto: 'O Spock junta este servidor ao arquivo ~/.gemini/settings.json, guardando uma cópia do original, e não mexe no resto dele.',
      snippet: `gemini mcp add --scope user ${serverName} ${launch}`,
      verifyPrompt: 'Liste as ferramentas MCP do Spock disponíveis neste projeto.'
    }
  ];
}

/** O que o motor respondeu e deixou o Spock registrado na ferramenta (de novo ou como já estava). */
export function isRegistered(outcome: IdeSetupOutcome): boolean {
  return outcome === 'configured' || outcome === 'updated' || outcome === 'unchanged';
}

const OUTCOME_TITLES: Record<IdeSetupOutcome, (ide: string) => string> = {
  configured: (ide) => `Configurado no ${ide}`,
  updated: (ide) => `Atualizado no ${ide}`,
  unchanged: () => 'Já estava configurado',
  'tool-missing': (ide) => `${ide} não encontrado`,
  failed: () => 'Não foi possível configurar'
};

export function outcomeTitle(outcome: IdeSetupOutcome, ide: string): string {
  return OUTCOME_TITLES[outcome](ide);
}

export const RESTART_CHECKS = [
  'Salve a configuração no lugar indicado pela ferramenta.',
  'Reinicie a IDE ou o CLI para carregar o servidor MCP.',
  'Envie o pedido de teste e confira se as ferramentas do Spock aparecem.'
] as const;
