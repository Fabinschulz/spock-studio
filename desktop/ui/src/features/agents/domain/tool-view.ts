import type { Tone } from '@/shared/components';
import type { AiTool } from '@/shared/schema';

// O que cada ferramenta é, numa linha: ajuda a escolher sem abrir o site dela.
const BLURB: Record<string, string> = {
  'claude-code': 'Agente de código da Anthropic, no terminal.',
  cursor: 'Agente de linha de comando do Cursor.',
  codex: 'Agente de código da OpenAI, no terminal.',
  gemini: 'Agente de linha de comando do Google.'
};

// A marca do fornecedor da ferramenta, quando o conjunto de logos tem uma; sem ela entra o ícone de fallback.
const LOGO: Record<string, string> = { 'claude-code': 'anthropic', codex: 'openai', gemini: 'google' };

export const toolBlurb = (tool: AiTool): string => BLURB[tool.id] ?? `Ferramenta de linha de comando (${tool.binary}).`;

export const toolLogoProvider = (tool: AiTool): string => LOGO[tool.id] ?? tool.id;

export interface ToolAvailability {
  label: string;
  tone: Tone;
  detail: string;
}

/** O motor só procura o comando nas pastas de programas do sistema: "não encontrada" diz o que se sabe, sem afirmar demais. */
export function describeToolAvailability(tool: AiTool): ToolAvailability {
  if (!tool.installed)
    return {
      label: 'Não encontrada',
      tone: 'neutral',
      detail: `comando ${tool.binary} não encontrado neste computador`
    };
  return {
    label: 'Instalada',
    tone: 'success',
    detail: tool.version ? `versão ${tool.version}` : 'versão não informada'
  };
}

/** A pergunta que falta responder para o pedido poder sair, em uma frase. */
export function describeReadiness(toolName: string | null, prompt: string): string {
  const hasPrompt = prompt.trim().length > 0;
  if (!toolName && !hasPrompt) return 'Escolha uma ferramenta instalada e escreva o pedido para enviar.';
  if (!toolName) return 'Escolha uma ferramenta instalada para enviar.';
  if (!hasPrompt) return 'Escreva o pedido para enviar.';
  return `Pronto: o pedido vai para ${toolName}. Ctrl+Enter também envia.`;
}
