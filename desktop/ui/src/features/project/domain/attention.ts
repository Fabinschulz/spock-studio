import { pathTo } from '@/shared/routing';
import type { Compatibility, Discovery } from '@/shared/schema';

import type { ProjectTab } from './project-tabs';
import { INVENTORY_ROWS } from './overview-summary';

export const MAX_ATTENTION = 5;

export type AttentionTone = 'info' | 'warning' | 'danger';

/** Para onde o ponto leva quem quer resolvê-lo: uma aba desta tela ou outra tela do app. */
export type AttentionTarget =
  { kind: 'tab'; tab: ProjectTab; label: string } | { kind: 'route'; to: string; label: string };

/** Um fato lido do projeto. `origin` diz de onde veio, para a pessoa conferir sem acreditar no Spock. */
export interface AttentionFact {
  id: string;
  tone: AttentionTone;
  text: string;
  origin: string;
  target?: AttentionTarget;
}

export interface AttentionInput {
  discovery: Discovery;
  /** Nulo enquanto o perfil não chegou ou sem catálogo: o ponto de versão só existe com a leitura em mãos. */
  compatibility: Compatibility | null;
  /** Nulo enquanto a pergunta não foi respondida: sem resposta, nada é afirmado. */
  modelConfigured: boolean | null;
}

const RANK: Record<AttentionTone, number> = { danger: 0, warning: 1, info: 2 };
const NAMES_SHOWN = 3;

function plural(count: number, one: string, many: string): string {
  return count === 1 ? one : many;
}

function unmanagedCount(discovery: Discovery): number {
  return INVENTORY_ROWS.reduce(
    (sum, [, key]) => sum + discovery.inventory[key].filter((item) => !item.managed).length,
    0
  );
}

function specificationFact(discovery: Discovery): AttentionFact | null {
  const { state, problems } = discovery.specification;
  if (state === 'invalid')
    return {
      id: 'specification-invalid',
      tone: 'danger',
      text: problems[0]
        ? `A especificação do Spock está inválida: ${problems[0]}`
        : 'A especificação do Spock está inválida.',
      origin: 'Leitura do projeto: especificação',
      target: { kind: 'tab', tab: 'governance', label: 'Ver governança' }
    };
  if (state === 'drifted')
    return {
      id: 'specification-drifted',
      tone: 'warning',
      text: 'A especificação do Spock está diferente da que foi aplicada.',
      origin: 'Leitura do projeto: especificação',
      target: { kind: 'tab', tab: 'governance', label: 'Ver governança' }
    };
  return null;
}

function endOfLifeFact(compatibility: Compatibility | null): AttentionFact | null {
  const names = [
    ...new Set(
      (compatibility?.modules ?? [])
        .filter((module) => module.status === 'end-of-life')
        .map((module) => (module.version ? `${module.name} ${module.version}` : module.name))
    )
  ];
  if (names.length === 0) return null;
  const shown = names.slice(0, NAMES_SHOWN).join(', ');
  const rest = names.length - NAMES_SHOWN;
  return {
    id: 'end-of-life',
    tone: 'warning',
    text: `${plural(names.length, 'Uma versão está', `${names.length} versões estão`)} em fim de suporte: ${shown}${rest > 0 ? ` e mais ${rest}` : ''}.`,
    origin: 'Catálogo de versões do perfil tecnológico'
  };
}

function gitFact(git: Discovery['git']): AttentionFact | null {
  if (!git.isRepository || !git.hasUncommittedChanges) return null;
  const changed = git.changedPaths.length;
  return {
    id: 'git-changes',
    tone: 'info',
    text:
      changed === 0
        ? 'O Git tem mudanças locais ainda não commitadas.'
        : `O Git tem ${changed} ${plural(changed, 'alteração', 'alterações')} ainda não commitadas.`,
    origin: 'Leitura do Git do projeto'
  };
}

/**
 * Todos os pontos de atenção que a leitura do projeto sustenta, do mais grave ao menos grave. Cada um traz a origem; a tela
 * mostra os primeiros `MAX_ATTENTION`. Nada aqui vira nota: é uma lista de fatos.
 */
export function attentionFacts({ discovery, compatibility, modelConfigured }: AttentionInput): AttentionFact[] {
  const unmanaged = unmanagedCount(discovery);
  const facts: (AttentionFact | null)[] = [
    specificationFact(discovery),
    endOfLifeFact(compatibility),
    modelConfigured === false
      ? {
          id: 'model-missing',
          tone: 'warning',
          text: 'Nenhum modelo de IA está configurado.',
          origin: 'Configuração de modelos de IA deste computador',
          target: { kind: 'route', to: pathTo('connectionsModels'), label: 'Configurar o modelo' }
        }
      : null,
    unmanaged > 0
      ? {
          id: 'unmanaged',
          tone: 'warning',
          text: `${unmanaged} ${plural(unmanaged, 'capacidade não é gerenciada', 'capacidades não são gerenciadas')} pelo Spock.`,
          origin: 'Inventário do projeto',
          target: { kind: 'tab', tab: 'capabilities', label: 'Ver capacidades' }
        }
      : null,
    gitFact(discovery.git),
    ...discovery.warnings.map((warning, index): AttentionFact => ({
      id: `warning-${warning.code}-${index}`,
      tone: 'info',
      text: warning.message,
      origin: `Aviso da leitura do projeto (${warning.code})`
    }))
  ];
  return facts
    .filter((fact): fact is AttentionFact => fact !== null)
    .map((fact, index) => ({ fact, index }))
    .sort((a, b) => RANK[a.fact.tone] - RANK[b.fact.tone] || a.index - b.index)
    .map(({ fact }) => fact);
}
