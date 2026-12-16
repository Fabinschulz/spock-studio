import { AutoCleanupCard, EnvironmentCleanupCard } from '@/features/task-environments';
import type { EngineClient } from '@/shared/api';
import { InlineNotice, Page, PageSection, useAppearance } from '@/shared/components';
import { readRestoreLastProject, writeRestoreLastProject } from '@/shared/utils';
import { useState } from 'react';

import { PreferenceList, PreferenceRow } from './components/preference-row';
import { UsageProfileSection } from './components/usage-profile-section';

/** O comportamento do aplicativo neste computador. O que mexe no sistema (segundo plano, iniciar com o Windows) fica para o host. */
export function GeneralPage({ client, onGuidedSetup }: { client: EngineClient; onGuidedSetup?: () => void }) {
  const [restoreLast, setRestoreLast] = useState(readRestoreLastProject);
  const { appearance, setAppearance } = useAppearance();
  const light = appearance === 'light';

  const change = (on: boolean) => {
    writeRestoreLastProject(on);
    setRestoreLast(on);
  };

  return (
    <Page
      title="Geral"
      meta="Configurações"
      description="Como o Spock Studio se comporta neste computador."
      details="Estas preferências ficam neste computador. O que mexe no sistema (segundo plano, iniciar com o Windows) fica para o host."
    >
      <PageSection title="Ao abrir o Spock" description="Vale a partir da próxima vez que o aplicativo abrir.">
        <PreferenceList>
          <PreferenceRow
            label="Reabrir o último projeto"
            description="Volta direto ao projeto em que você estava, se a pasta ainda existir."
            checked={restoreLast}
            stateLabel={restoreLast ? 'Ativado' : 'Desativado'}
            onChange={change}
          />
        </PreferenceList>
        {restoreLast ? null : (
          <InlineNotice tone="info">
            Desativado, o Spock abre na Home e você escolhe o projeto na lista de recentes.
          </InlineNotice>
        )}
      </PageSection>
      <PageSection title="Aparência" description="Muda na hora e fica neste computador.">
        <PreferenceList>
          <PreferenceRow
            label="Tema claro"
            description="O padrão é o tema escuro."
            checked={light}
            stateLabel={light ? 'Claro' : 'Escuro'}
            onChange={(on) => setAppearance(on ? 'light' : 'dark')}
          />
        </PreferenceList>
      </PageSection>
      <UsageProfileSection onGuidedSetup={onGuidedSetup} />
      <EnvironmentCleanupCard client={client} />
      <AutoCleanupCard client={client} />
    </Page>
  );
}
