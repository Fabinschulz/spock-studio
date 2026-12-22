import { InputField, Radio, SelectInput } from '@/shared/components';
import type { ThemeProposalView } from '@/shared/schema';
import { useId } from 'react';

import { brandError, DENSITY_LABELS, THEME_MODE_LABELS, type ThemeForm } from '../domain/theme-choice';
import styles from './stage.module.scss';

interface ThemeChoiceProps {
  proposals: ThemeProposalView[];
  value: ThemeForm | null;
  disabled: boolean;
  onChange: (theme: ThemeForm) => void;
}

/** A decisão do tema é da pessoa: nada vem marcado, salvo o que ela já tinha gravado no projeto. */
export function ThemeChoice({ proposals, value, disabled, onChange }: ThemeChoiceProps) {
  const id = useId();
  const error = value ? brandError(value.brand) : null;

  return (
    <fieldset className={styles.theme} aria-describedby={`${id}-hint`}>
      <legend className={styles.themeLegend}>Tema do produto</legend>
      <p id={`${id}-hint`} className={styles.meta}>
        Escolha cores, modo e densidade. O Spock não decide isso sozinho: a escolha vai para interface.json e o código a
        aplica num único arquivo de tema.
      </p>
      {proposals.map((proposal) => (
        <Radio
          key={proposal.id}
          name={`${id}-proposal`}
          value={proposal.id}
          checked={value?.proposal === proposal.id}
          disabled={disabled}
          onChange={() =>
            onChange({
              mode: value?.mode ?? 'system',
              brand: value?.brand ?? '',
              proposal: proposal.id,
              density: proposal.density === 'compact' ? 'compact' : 'comfortable'
            })
          }
          label={
            <span className={styles.themeOption}>
              <span>
                <strong>{proposal.name}</strong>: {proposal.summary} (cantos de {proposal.radius}px)
              </span>
              <span className={styles.swatches} aria-hidden="true">
                {[proposal.light, proposal.dark].map((colors, index) => (
                  <span
                    key={index}
                    className={styles.swatch}
                    style={{ backgroundColor: colors.background, borderColor: colors.primary }}
                  >
                    <span style={{ backgroundColor: colors.primary }} />
                  </span>
                ))}
              </span>
            </span>
          }
        />
      ))}
      {value ? (
        <div className={styles.themeFields}>
          <SelectInput
            label="Modo claro ou escuro"
            value={value.mode}
            disabled={disabled}
            onChange={(event) => onChange({ ...value, mode: String(event.target.value) as ThemeForm['mode'] })}
            options={Object.entries(THEME_MODE_LABELS).map(([key, label]) => ({ value: key, label }))}
          />
          <SelectInput
            label="Densidade"
            value={value.density}
            disabled={disabled}
            onChange={(event) => onChange({ ...value, density: String(event.target.value) as ThemeForm['density'] })}
            options={Object.entries(DENSITY_LABELS).map(([key, label]) => ({ value: key, label }))}
          />
          <InputField
            label="Cor da marca (opcional)"
            value={value.brand}
            disabled={disabled}
            error={Boolean(error)}
            helperText={error ?? 'Em branco, vale a cor da proposta. O contraste do texto é ajustado pelo motor.'}
            onChange={(event) => onChange({ ...value, brand: event.target.value.trim() })}
          />
        </div>
      ) : null}
    </fieldset>
  );
}
