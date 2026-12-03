export const SERVER_NAME = 'spock';

export interface IdeSetup {
  id: string;
  name: string;
  /** Uma linha no cartão de escolha. */
  blurb: string;
  how: string;
  snippet: string;
  /** Pedido curto para a pessoa confirmar que a IDE enxerga o Spock. */
  verifyPrompt: string;
}

export const IDE_GUIDE_STEPS = [
  { id: 'choose', label: 'Escolha a IDE' },
  { id: 'copy', label: 'Copie a configuração' },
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
      name: 'Claude Code',
      blurb: 'CLI, registro no usuário',
      how: 'Rode no terminal. Fica registrado no seu usuário e o servidor lê só este projeto.',
      snippet: `claude mcp add --scope user ${serverName} -- ${launch}`,
      verifyPrompt: 'Liste as ferramentas MCP do Spock disponíveis neste projeto.'
    },
    {
      id: 'codex',
      name: 'Codex CLI',
      blurb: 'CLI, registro no usuário',
      how: 'Rode no terminal. Fica registrado no seu usuário e o servidor lê só este projeto.',
      snippet: `codex mcp add ${serverName} -- ${launch}`,
      verifyPrompt: 'Liste as ferramentas MCP do Spock disponíveis neste projeto.'
    },
    {
      id: 'cursor',
      name: 'Cursor',
      blurb: 'Arquivo mcp.json do usuário',
      how: 'Junte ao arquivo mcp.json da pasta.cursor do seu usuário (crie o arquivo se ele não existir).',
      snippet: JSON.stringify({ mcpServers: { [serverName]: { command, args } } }, null, 2),
      verifyPrompt: 'Liste as ferramentas MCP do Spock disponíveis neste projeto.'
    },
    {
      id: 'gemini',
      name: 'Gemini CLI',
      blurb: 'CLI, registro no usuário',
      how: 'Rode no terminal. Fica registrado no seu usuário e o servidor lê só este projeto.',
      snippet: `gemini mcp add --scope user ${serverName} ${launch}`,
      verifyPrompt: 'Liste as ferramentas MCP do Spock disponíveis neste projeto.'
    }
  ];
}

export const RESTART_CHECKS = [
  'Salve a configuração no lugar indicado pela ferramenta.',
  'Reinicie a IDE ou o CLI para carregar o servidor MCP.',
  'Envie o pedido de teste e confira se as ferramentas do Spock aparecem.'
] as const;
