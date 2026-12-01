/** Na ordem em que a tela os mostra: o que vale para todos os projetos primeiro, depois o que é do projeto aberto. */
export const REVIEW_SOURCES = ['runs', 'modernization', 'infrastructure'] as const;

export type ReviewSource = (typeof REVIEW_SOURCES)[number];

/** Uma coisa que espera uma decisão da pessoa, qualquer que seja a tela que a decide. */
export interface ReviewItem {
  /** Estável entre leituras: é a chave da linha. */
  id: string;
  source: ReviewSource;
  projectId: string;
  projectName: string;
  title: string;
  /** O que falta decidir, em poucas palavras. */
  note: string;
  /** Desde quando espera; nulo quando o motor não registra (um passo do plano que ninguém decidiu ainda). */
  since: string | null;
  /** A tela que tem a decisão: esta tela só reúne, nunca decide. */
  href: string;
  /** Travou e pede a pessoa, em vez de só esperar uma aprovação: vem antes na lista. */
  urgent: boolean;
}

/** O projeto aberto, de onde vêm os itens que só existem por projeto. */
export interface ReviewProject {
  projectId: string;
  displayName: string;
}

/** Cada origem lê e falha por conta própria: uma que cai não esconde as outras. */
export type SourceState =
  { status: 'loading' } | { status: 'error'; message: string } | { status: 'ready'; items: ReviewItem[] };
