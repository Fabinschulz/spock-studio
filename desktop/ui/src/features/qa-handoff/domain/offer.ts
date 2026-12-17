import type { UsageProfileId } from '@/shared/usage-profile';

/**
 * Depois que a entrega vira Pull Request: vale oferecer testes de interface? A decisão é pura e só olha para três fatos que já existem:
 * a entrega (há PR?), a leitura do motor sobre a mudança (`quality.handoff.prepare`, `involvesFrontend`) e o perfil de uso escolhido.
 * O perfil só muda o que a tela mostra; ele nunca dá nem tira permissão, então aqui ele decide apenas COMO a oferta aparece.
 */
export type QaOffer = 'oferecer' | 'sugerir-perfil' | 'nao-aplica';

/** Por que a decisão saiu assim: serve para o teste, para o rastro e para a tela dizer, quando precisar, por que não aparece nada. */
export type QaOfferReason =
  'sem-entrega' | 'lendo-mudanca' | 'mudanca-ilegivel' | 'sem-interface' | 'perfil-habilitado' | 'perfil-ausente';

export interface QaOfferDecision {
  offer: QaOffer;
  reason: QaOfferReason;
}

/** A leitura da mudança, no formato mínimo que a decisão precisa: `unreadable` cobre erro e "ainda não há worktree". */
export type QaChangeReading =
  { status: 'loading' } | { status: 'unreadable' } | { status: 'ready'; involvesFrontend: boolean };

/** O Pull Request da entrega: o número chega como texto do motor de gestão ("11") ou como número; a tela só o mostra. */
export interface QaPullRequestRef {
  number: number | string;
}

export interface QaOfferInput {
  /** A entrega que virou Pull Request; `null` enquanto ela não existe. */
  pullRequest: QaPullRequestRef | null;
  change: QaChangeReading;
  /** Os perfis de uso escolhidos nesta máquina. */
  profiles: readonly UsageProfileId[];
}

export const QUALITY_PROFILE: UsageProfileId = 'quality';

const NONE = (reason: QaOfferReason): QaOfferDecision => ({ offer: 'nao-aplica', reason });

export function decideQaOffer({ pullRequest, change, profiles }: QaOfferInput): QaOfferDecision {
  // Sem PR, ainda não é hora: a tela não sugere nada antes de a entrega existir.
  if (!pullRequest) return NONE('sem-entrega');
  if (change.status === 'loading') return NONE('lendo-mudanca');
  // Sem leitura (sem worktree, erro do motor), o Spock não sabe: não chuta que a mudança pede teste.
  if (change.status === 'unreadable') return NONE('mudanca-ilegivel');
  if (!change.involvesFrontend) return NONE('sem-interface');
  return profiles.includes(QUALITY_PROFILE)
    ? { offer: 'oferecer', reason: 'perfil-habilitado' }
    : { offer: 'sugerir-perfil', reason: 'perfil-ausente' };
}
