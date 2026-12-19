import { NO_DATA_APPROVAL, type DataApprovalState } from './data-approval';

/**
 * O que a pessoa já decidiu sobre o plano nesta avaliação. Vive acima das abas: trocar de aba e voltar não a faz aprovar de novo.
 * Nada daqui vai para o disco, e nada daqui executa: quem recusa um plano que não é o aprovado é o motor.
 */
export interface PlanApprovalState {
  /** A impressão que a pessoa aprovou. Trocar o plano troca a impressão e a aprovação deixa de valer sozinha. */
  approvedHash: string | null;
  /** Os cenários com escrita que ela confirmou. */
  confirmed: string[];
  data: DataApprovalState;
}

export const NO_APPROVAL: PlanApprovalState = { approvedHash: null, confirmed: [], data: NO_DATA_APPROVAL };

/** Marca ou desmarca a confirmação de um cenário que escreve na aplicação. */
export function toggleConfirmed(confirmed: string[], scenarioId: string, value: boolean): string[] {
  return value ? [...confirmed, scenarioId] : confirmed.filter((id) => id !== scenarioId);
}
