import type { EngineClient } from '@/shared/api';
import { InlineNotice, PageSection, RefreshButton, ResourceView } from '@/shared/components';
import { useState } from 'react';

import shared from '../modernization/modernization.module.scss';
import { pairsOf, unauthorizedSide } from '../../domain/parity';
import { usePairs, useParity } from '../../hooks/use-parity';
import { ParityObservationPanel } from './parity-observation';
import { PairPanel } from './parity-pair';
import { ParityPanel } from './parity-panel';

/**
 * A revisão da paridade de um par de modernização: o que do legado tem correspondente no moderno, com a evidência a favor e
 * contra. Calcular e declarar são pedidos só da pessoa; a tela nunca diz mais do que a leitura do motor trouxe.
 */
export function ParitySection({ client, projectId }: { client: EngineClient; projectId: string }) {
  const pairs = usePairs(client);
  const [chosen, setChosen] = useState<string | null>(null);
  const mine = pairs.status === 'ready' ? pairsOf(pairs.value.pairs, projectId) : [];
  const pair = mine.find((item) => item.id === chosen) ?? mine[0] ?? null;
  const gone = pair ? unauthorizedSide(pair) : null;
  const parity = useParity(client, pair && !gone ? pair.id : null);

  const reload = () => {
    pairs.reload();
    parity.reload();
  };

  return (
    <PageSection
      title="Paridade"
      description="O que do projeto legado tem correspondente no moderno, com a evidência a favor e contra. Você decide: o Spock não confirma sozinho."
      action={<RefreshButton label="Ler de novo" onClick={reload} />}
    >
      <ResourceView
        resource={pairs}
        loading="Lendo os pares de modernização…"
        fallbackError="Não foi possível ler os pares de modernização."
      >
        {(value) => (
          <div className={shared.stack}>
            <PairPanel
              client={client}
              projectId={projectId}
              pairs={mine}
              projects={value.projects}
              selected={pair}
              onSelect={setChosen}
              onChange={pairs.reload}
            />

            {gone ? (
              <InlineNotice tone="warning">
                {gone} saiu das pastas autorizadas: nada deste par é lido. Abra a pasta do projeto no Spock para voltar
                a ler a paridade.
              </InlineNotice>
            ) : null}

            {pair && !gone ? (
              <>
                <ResourceView
                  resource={parity}
                  loading="Lendo a paridade do par…"
                  fallbackError="Não foi possível ler a paridade do par."
                >
                  {(read) =>
                    read ? (
                      <ParityPanel
                        key={pair.id}
                        client={client}
                        pairId={pair.id}
                        value={read}
                        onChange={parity.reload}
                      />
                    ) : null
                  }
                </ResourceView>
                <ParityObservationPanel key={pair.id} client={client} pair={pair} onObserved={parity.reload} />
              </>
            ) : null}
          </div>
        )}
      </ResourceView>
    </PageSection>
  );
}
