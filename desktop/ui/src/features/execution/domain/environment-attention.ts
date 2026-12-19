import type { PreparedWorkspace } from '@/shared/schema';

import type { HarnessNotVersioned } from './harness-versioning';

export type EnvironmentAttention = {
  id: string;
  tone: 'info' | 'warning' | 'danger';
  text: string;
  /** O botão que resolve, quando há um: o cartão o desenha. */
  action?: 'recheck-harness';
};

type IndexState = NonNullable<PreparedWorkspace['index']>['state'];

/** Em dia é só uma linha de fatos; qualquer outro estado é um motivo para a pessoa saber antes de confiar no contexto. */
const INDEX_ATTENTION: Record<Exclude<IndexState, 'current'>, EnvironmentAttention['tone']> = {
  behind: 'warning',
  ahead: 'info',
  diverged: 'warning',
  unrelated: 'danger',
  unknown: 'info'
};

/** A frase curta do estado do índice, para a linha de fatos do ambiente. */
export function indexStateText(index: NonNullable<PreparedWorkspace['index']>): string {
  switch (index.state) {
    case 'current':
      return 'em dia com a base';
    case 'behind':
      return index.commitsBehind && index.commitsBehind > 0
        ? `${index.commitsBehind} commit${index.commitsBehind === 1 ? '' : 's'} atrás da base`
        : 'atrás da base';
    case 'ahead':
      return 'leu um commit que a base ainda não tem';
    case 'diverged':
      return 'diverge da base';
    case 'unrelated':
      return 'de outro histórico: não usar o contexto dele';
    case 'unknown':
      return 'sem commit registrado';
  }
}

/**
 * Tudo o que pede atenção no ambiente, de seis lugares do cartão num só: os avisos do preparo, o harness fora da base e o frescor do
 * índice (que o motor mede e nenhuma tela lia). O mais grave vem primeiro; o texto de cada item é o que o motor ou o cartão já diziam.
 */
export function environmentAttention({
  warnings,
  harnessNotVersioned,
  index
}: {
  warnings: readonly string[];
  harnessNotVersioned: HarnessNotVersioned | null;
  index: PreparedWorkspace['index'] | undefined;
}): EnvironmentAttention[] {
  const items: EnvironmentAttention[] = [];
  if (index && index.state !== 'current')
    items.push({
      id: 'index',
      tone: INDEX_ATTENTION[index.state],
      text: `Índice do projeto: ${indexStateText(index)}. ${index.message}`.trim()
    });
  if (harnessNotVersioned)
    items.push({
      id: 'harness-not-versioned',
      tone: 'warning',
      text: `O harness do Spock ainda não está na base. ${harnessNotVersioned.message}`,
      action: 'recheck-harness'
    });
  warnings.forEach((warning, position) => items.push({ id: `warning-${position}`, tone: 'warning', text: warning }));
  const rank = { danger: 0, warning: 1, info: 2 } as const;
  return items.sort((a, b) => rank[a.tone] - rank[b.tone]);
}
