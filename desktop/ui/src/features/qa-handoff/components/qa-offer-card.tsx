import type { EngineClient } from '@/shared/api';
import { SurfaceCard } from '@/shared/components/ui';
import type { QaHandoff } from '@/shared/schema';
import { describeProfiles, useUsageProfiles } from '@/shared/usage-profile';
import { Button } from '@mariliz/ui-kit';
import { useEffect, useId, useState } from 'react';

import { decideQaOffer, type QaChangeReading, type QaPullRequestRef } from '../domain/offer';
import { dismissProfileSuggestion, isProfileSuggestionDismissed } from '../domain/offer-dismissal';
import { prefillFrom, type QaPrefill } from '../domain/prefill';
import { useQaHandoff } from '../hooks/use-qa-handoff';
import { QaFlowDrawer } from './qa-flow-drawer';
import styles from './qa-offer.module.scss';
import { QaProfileDrawer } from './qa-profile-drawer';

interface QaOfferCardProps {
  client: EngineClient;
  projectId: string;
  /** A branch da tarefa: é por ela que o motor acha a worktree. */
  branch: string;
  /** A entrega que virou Pull Request. Sem ela o cartão não lê nada e não aparece. */
  pullRequest: QaPullRequestRef | null;
  /** Leva a pessoa à tela de Avaliações com o ambiente e o rascunho do plano já preenchidos (a mesma saída do cartão da passagem). */
  onOpenQa: (prefill: QaPrefill) => void;
  /** Chamado a cada leitura concluída: ler a passagem a registra na tarefa, e quem mostra o estado da tarefa precisa reler. */
  onRead?: () => void;
}

/**
 * Depois que a entrega vira Pull Request: se a mudança toca a interface, oferece os testes de interface (Playwright) a quem tem o perfil de
 * Qualidade ou sugere esse perfil a quem não tem; se não toca, não mostra nada. A decisão é de `decideQaOffer`; aqui só se desenha. O perfil
 * nunca bloqueia nada: ele só muda como a oferta aparece. Os painéis abrem ao lado, sem tirar a pessoa da execução.
 */
export function QaOfferCard({ pullRequest, ...rest }: QaOfferCardProps) {
  // Sem PR não há leitura: o motor só é consultado quando a entrega existe.
  return pullRequest ? <OfferWithReading pullRequest={pullRequest} {...rest} /> : null;
}

type Panel = 'perfil' | 'etapas' | null;

function OfferWithReading({
  client,
  projectId,
  branch,
  pullRequest,
  onOpenQa,
  onRead
}: QaOfferCardProps & { pullRequest: QaPullRequestRef }) {
  const resource = useQaHandoff(client, projectId, branch);
  const { profiles } = useUsageProfiles();
  const [panel, setPanel] = useState<Panel>(null);
  const [dismissed, setDismissed] = useState(() => isProfileSuggestionDismissed(projectId, branch));

  const read = resource.status === 'ready' ? resource.value : null;
  useEffect(() => {
    if (read) onRead?.();
    // `onRead` muda a cada render de quem chama; a leitura é o que dispara.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [read]);

  const change: QaChangeReading =
    resource.status === 'loading'
      ? { status: 'loading' }
      : resource.status === 'error'
        ? { status: 'unreadable' }
        : { status: 'ready', involvesFrontend: resource.value.handoff.involvesFrontend };
  const decision = decideQaOffer({ pullRequest, change, profiles });
  const handoff = read?.handoff ?? null;

  if (decision.offer === 'nao-aplica' || !handoff) return null;
  // Depois de adicionar o perfil o cartão vira oferta; o painel precisa continuar de pé para confirmar. Por isso o painel do perfil
  // fica aqui, e não dentro do cartão de sugestão.
  const profileOpen = panel === 'perfil';

  return (
    <>
      {decision.offer === 'oferecer' ? (
        <OfferCard
          handoff={handoff}
          branch={branch}
          pullRequest={pullRequest}
          onStart={() => onOpenQa(prefillFrom(handoff, branch))}
          onSteps={() => setPanel('etapas')}
        />
      ) : dismissed ? null : (
        <ProfileSuggestionCard
          pullRequest={pullRequest}
          profiles={profiles}
          onOpen={() => setPanel('perfil')}
          onDismiss={() => {
            dismissProfileSuggestion(projectId, branch);
            setDismissed(true);
          }}
        />
      )}
      <QaProfileDrawer open={profileOpen} onClose={() => setPanel(null)} profiles={profiles} />
      <QaFlowDrawer
        open={panel === 'etapas'}
        onClose={() => setPanel(null)}
        client={client}
        projectId={projectId}
        branch={branch}
        handoff={handoff}
      />
    </>
  );
}

function OfferCard({
  handoff,
  branch,
  pullRequest,
  onStart,
  onSteps
}: {
  handoff: QaHandoff;
  branch: string;
  pullRequest: QaPullRequestRef;
  onStart: () => void;
  onSteps: () => void;
}) {
  const titleId = useId();
  const screens = handoff.screens.length;
  const scenarios = handoff.scenarios.length;

  return (
    <SurfaceCard as="section" aria-labelledby={titleId} className={styles.card}>
      <h2 id={titleId} className={styles.title}>
        O Pull Request #{pullRequest.number} muda a interface. Dá para validar com testes de interface (Playwright)
      </h2>
      <p className={styles.text}>
        {screens > 0
          ? `${screens} tela${screens === 1 ? '' : 's'} do mapa de rotas ${screens === 1 ? 'foi tocada' : 'foram tocadas'} na branch `
          : 'A mudança toca arquivos de interface, mas o Spock não apontou tela do mapa de rotas, na branch '}
        <code>{branch}</code>
        {scenarios > 0
          ? `, e há ${scenarios} cenário${scenarios === 1 ? '' : 's'} sugerido${scenarios === 1 ? '' : 's'}.`
          : '.'}
      </p>
      <p className={styles.note}>
        Os testes abrem a aplicação num navegador real e guardam evidências. Antes de rodar, você confere o ambiente e
        aprova o plano. Nada é publicado sozinho.
      </p>
      <div className={styles.actions}>
        <Button variant="contained" size="small" onClick={onStart}>
          Iniciar testes de interface
        </Button>
        <Button variant="outlined" size="small" onClick={onSteps}>
          Ver as etapas
        </Button>
      </div>
    </SurfaceCard>
  );
}

function ProfileSuggestionCard({
  pullRequest,
  profiles,
  onOpen,
  onDismiss
}: {
  pullRequest: QaPullRequestRef;
  profiles: Parameters<typeof describeProfiles>[0];
  onOpen: () => void;
  onDismiss: () => void;
}) {
  const titleId = useId();
  const current = describeProfiles(profiles);

  return (
    <SurfaceCard as="section" aria-labelledby={titleId} className={styles.card}>
      <h2 id={titleId} className={styles.title}>
        O Pull Request #{pullRequest.number} muda a interface. O perfil Qualidade ajuda a testá-la
      </h2>
      <p className={styles.text}>
        Com o perfil Qualidade, os testes de interface (Playwright), as evidências e o relatório ficam à mão para esta
        entrega.
        {current ? ` Seu perfil agora: ${current}.` : ''}
      </p>
      <p className={styles.note}>O perfil só muda o menu e os atalhos deste computador. Você não sai desta execução.</p>
      <div className={styles.actions}>
        <Button variant="contained" size="small" onClick={onOpen}>
          Ver o perfil Qualidade
        </Button>
        <Button variant="text" size="small" onClick={onDismiss}>
          Agora não
        </Button>
      </div>
    </SurfaceCard>
  );
}
