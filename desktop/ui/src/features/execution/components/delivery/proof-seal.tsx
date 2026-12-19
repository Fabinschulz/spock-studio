import { ActorMark } from '@/shared/components/ui';
import type { TaskPullRequest } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';

import { proofSealOf } from '../../domain/proof-seal';
import styles from './proof-seal.module.scss';

/** O selo "Comprovado" da entrega, ou nada: sem as três provas na mesma ponta do PR, a tela segue com o texto de sempre. */
export function ProofSeal({ pullRequest }: { pullRequest: TaskPullRequest | null }) {
  const seal = proofSealOf(pullRequest);
  if (!seal) return null;

  return (
    <section className={styles.seal} aria-label="Comprovação da entrega">
      <ActorMark actor="proven" label={seal.label} />
      <p className={styles.note}>
        {seal.reviewLine} Conforme a última sincronização: o PR foi atualizado {formatEngineDate(seal.asOf)}.
      </p>
    </section>
  );
}
