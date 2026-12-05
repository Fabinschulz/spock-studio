import { Checkbox } from '@mariliz/ui-kit';

import styles from './preference-row.module.scss';

interface PreferenceRowProps {
  label: string;
  description: string;
  checked: boolean;
  disabled?: boolean;
  /** O texto ao lado da caixa, que diz o estado atual ("Ativado"/"Desativado"). */
  stateLabel: string;
  onChange: (checked: boolean) => void;
}

/** Uma preferência de liga/desliga: o nome, o que muda e a caixa. */
export function PreferenceRow({ label, description, checked, disabled, stateLabel, onChange }: PreferenceRowProps) {
  return (
    <div className={styles.row}>
      <p className={styles.title}>{label}</p>
      <p className={styles.description}>{description}</p>
      <Checkbox label={stateLabel} checked={checked} disabled={disabled} onChange={(_, next) => onChange(next)} />
    </div>
  );
}

export function PreferenceList({ children }: { children: React.ReactNode }) {
  return <div className={styles.list}>{children}</div>;
}
