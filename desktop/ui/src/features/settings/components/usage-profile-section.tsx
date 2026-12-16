import { ChoiceTiles, InlineNotice, PageSection } from '@/shared/components';
import { setUsageProfile, useOnboarding, USAGE_PROFILES, type UsageProfileId } from '@/shared/usage-profile';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

const OPTIONS = USAGE_PROFILES.map((profile) => ({
  value: profile.id,
  label: profile.label,
  description: profile.description
}));

/** O mesmo perfil da primeira abertura. Só orienta a ordem das sugestões: não dá nem tira permissão nenhuma. */
export function UsageProfileSection({ onRestartOnboarding }: { onRestartOnboarding?: () => void }) {
  const { profile } = useOnboarding();
  const [unsaved, setUnsaved] = useState(false);

  return (
    <PageSection
      title="Perfil de uso"
      description="Muda a ordem das sugestões do Início e das conexões nos primeiros passos. Não muda o que o Spock pode fazer."
    >
      <ChoiceTiles
        legend="Perfil de uso"
        hideLegend
        name="perfil-de-uso-configuracoes"
        options={OPTIONS}
        value={(profile ?? '') as UsageProfileId}
        onChange={(next) => setUnsaved(!setUsageProfile(next))}
      />
      {unsaved ? (
        <InlineNotice tone="warning">
          Não foi possível guardar o perfil neste computador: ele vale até fechar o aplicativo.
        </InlineNotice>
      ) : null}
      {onRestartOnboarding ? (
        <div>
          <Button type="button" variant="outlined" onClick={onRestartOnboarding}>
            Refazer os primeiros passos
          </Button>
        </div>
      ) : null}
    </PageSection>
  );
}
