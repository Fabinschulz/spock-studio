import { AppIcon, CheckTiles, InlineNotice, PageSection } from '@/shared/components';
import {
  USAGE_PROFILES,
  resetUsageProfiles,
  saveUsageProfiles,
  useUsageProfiles,
  type UsageProfileId
} from '@/shared/usage-profile';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import styles from './usage-profile-section.module.scss';

const OPTIONS = USAGE_PROFILES.map((profile) => ({
  value: profile.id,
  label: profile.label,
  icon: <AppIcon name={profile.icon} />,
  description: profile.audience
}));

/**
 * A mesma escolha da primeira abertura. Trocar vale na hora: o menu se refaz sem reiniciar. É preferência de visualização
 * deste computador, não permissão: nada que o Spock pode fazer muda por aqui.
 */
export function UsageProfileSection({ onGuidedSetup }: { onGuidedSetup?: () => void }) {
  const { profiles } = useUsageProfiles();
  const [unsaved, setUnsaved] = useState(false);
  const [emptied, setEmptied] = useState(false);

  const change = (next: UsageProfileId[]) => {
    // Desmarcar o último não apaga a escolha: sem perfil o ambiente fecharia, e para isso existe o "Redefinir".
    if (next.length === 0) {
      setEmptied(true);
      return;
    }
    setEmptied(false);
    setUnsaved(!saveUsageProfiles(next));
  };

  return (
    <PageSection
      title="Perfil de utilização"
      description="Decide o que o menu mostra e a ordem das sugestões da conversa. Combine os perfis que quiser."
    >
      <CheckTiles legend="Perfis de utilização" hideLegend options={OPTIONS} value={profiles} onChange={change} />
      {emptied ? <InlineNotice tone="warning">Deixe ao menos um perfil marcado.</InlineNotice> : null}
      {unsaved ? (
        <InlineNotice tone="warning">
          Não foi possível guardar a escolha neste computador: ela vale até fechar o aplicativo.
        </InlineNotice>
      ) : null}
      <div className={styles.actions}>
        {onGuidedSetup ? (
          <Button type="button" variant="outlined" onClick={onGuidedSetup}>
            Abrir a configuração guiada
          </Button>
        ) : null}
        <Button type="button" variant="text" color="inherit" onClick={() => resetUsageProfiles()}>
          Redefinir e escolher de novo
        </Button>
      </div>
    </PageSection>
  );
}
