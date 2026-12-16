import { ChoiceTiles, InlineNotice } from '@/shared/components';
import { USAGE_PROFILES, type UsageProfileId } from '@/shared/usage-profile';

interface ProfileStepProps {
  profile: UsageProfileId | null;
  onChange: (profile: UsageProfileId) => void;
}

const OPTIONS = USAGE_PROFILES.map((profile) => ({
  value: profile.id,
  label: profile.label,
  description: profile.description
}));

export function ProfileStep({ profile, onChange }: ProfileStepProps) {
  return (
    <>
      <ChoiceTiles
        legend="Como você vai usar o Spock?"
        name="perfil-de-uso"
        options={OPTIONS}
        // Sem escolha ainda, nenhum cartão fica marcado.
        value={(profile ?? '') as UsageProfileId}
        onChange={onChange}
      />
      <InlineNotice tone="info">
        O perfil muda a ordem das sugestões e das conexões. Não muda o que o Spock pode fazer: isso vem das conexões e
        da política de cada projeto. Dá para trocar depois em Configurações › Geral.
      </InlineNotice>
    </>
  );
}
