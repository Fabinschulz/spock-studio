import { Switch, useFormContext } from '@mariliz/ui-kit';
import { useId } from 'react';

import { cn } from '@/shared/utils';

import type { OptionCopy } from '../../domain/request-options';
import styles from './toggle-card.module.scss';

interface ToggleCardProps {
  /** O campo booleano do formulário que o cartão alterna. */
  name: 'impact' | 'requiresApproval';
  copy: OptionCopy;
}

/** Uma escolha do pedido que muda o comportamento: sempre à vista, com a consequência escrita do estado atual. */
export function ToggleCard({ name, copy }: ToggleCardProps) {
  const { watch, setValue } = useFormContext();
  const on = Boolean(watch(name));
  const id = useId();
  const effectId = `${id}-effect`;

  return (
    <div className={cn(styles.card, on && styles.on)}>
      <div className={styles.head}>
        <label htmlFor={id} className={styles.title}>
          {copy.title}
        </label>
        <span className={styles.state}>{on ? 'Ligado' : 'Desligado'}</span>
        <Switch
          id={id}
          checked={on}
          onChange={(_, checked) => setValue(name, checked, { shouldDirty: true, shouldValidate: true })}
          slotProps={{ input: { 'aria-describedby': effectId } }}
        />
      </div>
      <p id={effectId} className={styles.effect}>
        {on ? copy.on : copy.off}
      </p>
    </div>
  );
}
