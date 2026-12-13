import { StatusChip, type Tone } from '@/shared/components';
import type { BootResult } from '@/shared/schema';

import styles from './context-selection-summary.module.scss';

type ModelSignal = NonNullable<BootResult['model']>;

const STAGE_LABEL: Record<NonNullable<ModelSignal['stage']>, string> = {
  skipped: 'não chamado (léxico bastou)',
  unavailable: 'indisponível',
  failed: 'falhou no reconhecimento',
  used: 'usou no reconhecimento'
};

const STAGE_TONE: Record<NonNullable<ModelSignal['stage']>, Tone> = {
  skipped: 'neutral',
  unavailable: 'warning',
  failed: 'danger',
  used: 'success'
};

/**
 * Tools e modelo do Boot na mesma trilha da amplificação: só o que o registro já sabe; sem dado fica explícito.
 */
export function BootObservabilitySummary({
  toolsConsulted,
  model,
  label = 'Tools e modelo neste Boot'
}: {
  toolsConsulted?: readonly string[];
  model?: ModelSignal;
  label?: string;
}) {
  if (toolsConsulted === undefined && model === undefined) return null;

  return (
    <section className={styles.wrap} aria-label={label}>
      <p className={styles.title}>{label}</p>
      <ul className={styles.list}>
        <li className={styles.item}>
          <StatusChip tone={toolsConsulted && toolsConsulted.length > 0 ? 'info' : 'neutral'}>
            Consultas do Boot
          </StatusChip>
          <span className={styles.detail}>
            {toolsConsulted === undefined
              ? 'sem dado (Boot anterior à observabilidade)'
              : toolsConsulted.length === 0
                ? 'nenhuma consulta registrada'
                : toolsConsulted.join(', ')}
          </span>
        </li>
        <li className={styles.item}>
          <StatusChip tone={model?.stage ? STAGE_TONE[model.stage] : 'neutral'}>Modelo</StatusChip>
          <span className={styles.detail}>{modelLabel(model)}</span>
        </li>
      </ul>
    </section>
  );
}

function modelLabel(model: ModelSignal | undefined): string {
  if (model === undefined) return 'sem dado (Boot anterior à observabilidade)';

  const parts: string[] = [];
  if (model.stage) parts.push(STAGE_LABEL[model.stage]);
  else parts.push('sem estágio (Project Boot)');

  parts.push(model.provider ? `provedor configurado: ${model.provider}` : 'provedor: sem dado nesta sessão');
  parts.push(model.modelId ? `id: ${model.modelId}` : 'id do modelo: sem dado');
  return parts.join(' · ');
}
