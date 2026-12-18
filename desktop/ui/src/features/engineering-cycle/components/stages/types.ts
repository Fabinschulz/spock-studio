import type { EngineClient } from '@/shared/api';

import type { CycleStage } from '../../domain/cycle-stages';
import type { CycleSnapshot } from '../../service/cycle-api';

/** O que cada conteúdo de etapa recebe: o cliente, a tarefa como o motor a devolveu e a leitura derivada da etapa. */
export interface StageContentProps {
  client: EngineClient;
  projectId: string;
  snapshot: CycleSnapshot;
  stage: CycleStage;
  /** Pede à tela que releia a tarefa (um painel por dentro mudou algo que o resumo da etapa mostra). */
  onChanged: () => void;
  /** O cartão "Fim da entrega" já traz as decisões da pessoa: o conteúdo da etapa de Entrega não as repete. */
  decisionsInCard?: boolean;
}
