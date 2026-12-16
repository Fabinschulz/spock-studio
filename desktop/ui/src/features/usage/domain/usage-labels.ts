import type { ModelUsage } from '@/shared/schema';

export const UNRECORDED_MODEL = 'Modelo não registrado';

const PROVIDER_NAME: Record<string, string> = {
  openai: 'OpenAI',
  anthropic: 'Anthropic',
  google: 'Google'
};

// Os mesmos nomes de Conexões › Modelos de IA. Uma finalidade nova no motor aparece pelo identificador até ganhar nome aqui.
const PURPOSE_NAME: Record<string, string> = {
  assistant: 'Assistente gerencial',
  judge: 'Juiz',
  workflow: 'Fluxos de engenharia',
  boot: 'Entendimento do pedido',
  conversation: 'Conversa do Início'
};

export const providerName = (provider: string): string => PROVIDER_NAME[provider] ?? provider;

/** Provedor e modelo nulos são o uso de um diário de antes de o modelo ser gravado: o motor não o inventa, a tela também não. */
export const modelName = (usage: Pick<ModelUsage, 'model'>): string => usage.model ?? UNRECORDED_MODEL;

export const modelProvider = (usage: Pick<ModelUsage, 'provider'>): string | null =>
  usage.provider === null ? null : providerName(usage.provider);

export function purposesLabel(purposes: readonly string[]): string {
  if (purposes.length === 0) return 'Não registrada';
  return purposes.map((purpose) => PURPOSE_NAME[purpose] ?? purpose).join(', ');
}
