import type { TestDataView } from '@/shared/schema';

/** A aprovação que a execução leva ao motor junto da do plano de testes. */
export interface DataApprovalState {
  /** A pessoa aprovou o plano de dados com esta impressão. */
  approvedHash: string | null;
  /** Só vale com a separação "compartilhado": a pessoa leu que nada separa os dados de teste dos demais. */
  acceptShared: boolean;
}

export const NO_DATA_APPROVAL: DataApprovalState = { approvedHash: null, acceptShared: false };

/**
 * Se a execução já pode sair do ponto de vista dos dados: sem plano de dados, sim; com plano, só aprovado (e aceito, quando
 * a separação é "compartilhado"). Trocar o plano de dados troca a impressão, e a aprovação antiga deixa de valer sozinha.
 */
export function dataReady(data: TestDataView | null, approval: DataApprovalState): boolean {
  if (!data?.plan) return true;
  if (approval.approvedHash !== data.plan.hash) return false;
  return data.target?.isolation !== 'shared' || approval.acceptShared;
}

/** O que vai junto do pedido de execução; nulo quando a avaliação não tem plano de dados. */
export function dataRunApproval(
  data: TestDataView | null,
  approval: DataApprovalState
): { planHash: string; acceptShared: boolean } | null {
  return data?.plan ? { planHash: data.plan.hash, acceptShared: approval.acceptShared } : null;
}
