import { ProfilePicker, USAGE_PROFILES, type UsageProfileId } from '@/shared/usage-profile';
import { Button } from '@mariliz/ui-kit';

import styles from '../first-run.module.scss';
import { StageHeading } from './stage-heading';

interface ProfilesStageProps {
  value: readonly UsageProfileId[];
  onChange: (next: UsageProfileId[]) => void;
  onBack: () => void;
  onContinue: () => void;
  busy: boolean;
}

function continueLabel(count: number): string {
  if (count === 0) return 'Continuar';
  return `Continuar com ${count} ${count === 1 ? 'perfil' : 'perfis'}`;
}

function selectionStatus(count: number): string {
  if (count === 0) return 'Nenhum perfil selecionado';
  return `${count} de ${USAGE_PROFILES.length} ${count === 1 ? 'selecionado' : 'selecionados'}`;
}

export function ProfilesStage({ value, onChange, onBack, onContinue, busy }: ProfilesStageProps) {
  const count = value.length;
  return (
    <div className={styles.stage}>
      <StageHeading
        eyebrow="Passo 1 de 2"
        title="Como você pretende utilizar o SPOCK?"
        lead="Escolha um ou mais perfis. Eles organizam o menu e as sugestões, e dá para mudar quando quiser em Configurações."
        leadId="perfis-dica"
      />
      <ProfilePicker value={value} onChange={onChange} describedBy="perfis-dica" />
      <footer className={styles.footer} data-reveal>
        <Button type="button" variant="text" color="inherit" size="small" disabled={busy} onClick={onBack}>
          Voltar
        </Button>
        <div className={styles.footerEnd}>
          <span className={styles.count} role="status">
            {selectionStatus(count)}
          </span>
          <Button type="button" variant="contained" size="small" disabled={count === 0 || busy} onClick={onContinue}>
            {continueLabel(count)}
          </Button>
        </div>
      </footer>
    </div>
  );
}
