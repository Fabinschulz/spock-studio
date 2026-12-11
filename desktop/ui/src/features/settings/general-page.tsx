import { EnvironmentCleanupCard } from '@/features/task-environments';
import type { EngineClient } from '@/shared/api';
import { InlineNotice, Page, PageSection } from '@/shared/components';
import { readRestoreLastProject, writeRestoreLastProject } from '@/shared/utils';
import { useState } from 'react';

import { PreferenceList, PreferenceRow } from './components/preference-row';

/** O comportamento do aplicativo neste computador. O que mexe no sistema (segundo plano, iniciar com o Windows) fica para o host. */
export function GeneralPage({ client }: { client: EngineClient }) {
  const [restoreLast, setRestoreLast] = useState(readRestoreLastProject);

  const change = (on: boolean) => {
    writeRestoreLastProject(on);
    setRestoreLast(on);
  };

  return (
    <Page title="Geral" description="Como o Spock Studio se comporta neste computador.">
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
        <InlineNotice tone="info">
          Desativado, o Spock abre no Início e você escolhe o projeto na lista de recentes.
        </InlineNotice>
      </PageSection>
      <EnvironmentCleanupCard client={client} />
    </Page>
  );
}
