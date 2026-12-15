import type { Tone } from '@/shared/components';
import type { ModelConnection, ProviderConnection } from '@/shared/schema';

const STATE: Record<string, { label: string; tone: Tone }> = {
  none: { label: 'Sem chave', tone: 'neutral' },
  untested: { label: 'Ainda não conferida', tone: 'neutral' },
  connected: { label: 'Conectado', tone: 'success' },
  error: { label: 'Com erro', tone: 'danger' }
};

export function describeProviderState(status: string): { label: string; tone: Tone } {
  return STATE[status] ?? { label: status, tone: 'neutral' };
}

/** Onde a chave está, sem rodeio: no cofre do sistema ou em arquivo, que é o que ainda acontece onde não há cofre. */
export function protectionText(protection: string | null): string | null {
  if (protection === 'vault') return 'Guardada com a proteção do sistema operacional.';
  if (protection === 'file')
    return 'Guardada em arquivo neste computador, sem a proteção do sistema: não há cofre disponível aqui. A tela Conexões › Serviços diz o que falta.';
  return null;
}

export interface PurposeOption {
  value: string;
  label: string;
  free?: boolean;
}

/** Há algum modelo OpenRouter marcado como grátis na conexão. */
export function hasFreeModels(connection: ModelConnection): boolean {
  return connection.providers.some(
    (provider) => provider.configured && provider.models.some((model) => model.free === true)
  );
}

/**
 * Os modelos de todo provedor com chave. O do provedor padrão que vale sem escolha leva ", padrão" e é o que "volta ao padrão".
 * `freeOnly` restringe aos grátis do OpenRouter; `keep` garante que a seleção atual continue na lista.
 */
export function purposeModelOptions(
  connection: ModelConnection,
  freeOnly = false,
  keep?: string | null
): PurposeOption[] {
  const options = connection.providers
    .filter((provider) => provider.configured)
    .flatMap((provider) =>
      provider.models
        .filter((model) => !freeOnly || model.free === true || model.id === keep)
        .map((model) => ({
          value: model.id,
          label: `${model.name} (${provider.name}${isDefaultModel(provider, model.id) ? ', padrão' : ''})`,
          free: model.free
        }))
    );
  return options;
}

export function defaultModelOf(connection: ModelConnection): string | null {
  return connection.providers.find((provider) => provider.isDefault)?.model ?? null;
}

function isDefaultModel(provider: ProviderConnection, model: string): boolean {
  return provider.isDefault && provider.model === model;
}

const KEY_PATTERN = /^[A-Za-z0-9_-]{20,200}$/;
const KEY_RULE = 'Entre 20 e 200 caracteres: letras, números, hífen e sublinhado.';

export interface KeyInput {
  /** O que vai para o motor: sem os espaços que vêm junto ao colar. */
  key: string;
  ready: boolean;
  malformed: boolean;
  helper: string;
}

/** Uma chave mal copiada aparece como erro no campo, com o motivo, antes de ir ao provedor. */
export function readKey(text: string): KeyInput {
  const key = text.trim();
  const ready = KEY_PATTERN.test(key);
  const malformed = key.length > 0 && !ready;
  return { key, ready, malformed, helper: malformed ? `Confira se copiou a chave inteira. ${KEY_RULE}` : KEY_RULE };
}

// DCF5: onde conseguir a chave vai em texto; abrir o navegador exigiria outro plugin e outra permissão no host.
const KEY_SOURCE: Record<string, string> = {
  openai: 'Crie a chave em platform.openai.com, na área API keys da sua conta.',
  anthropic: 'Crie a chave em console.anthropic.com, na área API Keys da sua conta.',
  google: 'Crie a chave no Google AI Studio (aistudio.google.com), em Get API key.',
  compatible:
    'Use a chave do destino escolhido (OpenRouter, Groq ou DeepSeek). No OpenRouter o Spock descobre os modelos da conta, inclusive os grátis. Só fala com esses hosts da lista, sem URL livre.'
};

export function keySource(provider: string): string {
  return KEY_SOURCE[provider] ?? 'Crie a chave na área de chaves de API do site do provedor.';
}

/** Uma linha no cartão de escolha (Minha IA). */
const PROVIDER_BLURB: Record<string, string> = {
  openai: 'GPT e modelos da OpenAI',
  anthropic: 'Claude, API Anthropic',
  google: 'Gemini, Google AI Studio',
  compatible: 'OpenRouter, Groq ou DeepSeek (API OpenAI)'
};

export function providerBlurb(provider: string): string {
  return PROVIDER_BLURB[provider] ?? 'Modelos via chave de API';
}

/** Meta do cabeçalho: quantos provedores já têm chave. */
export function formatProvidersMeta(connected: number, total: number): string {
  if (total === 0) return 'Nenhum provedor';
  return `${connected}/${total} conectados`;
}
