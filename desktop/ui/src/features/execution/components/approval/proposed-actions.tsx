import { PageSection } from '@/shared/components/ui';
import { Checkbox } from '@mariliz/ui-kit';

import type { PendingApproval } from '../../domain/run-timeline';
import styles from './proposed-actions.module.scss';

/** O que a oferta de "sempre permitir" precisa da tela: quando aparece, se já pode ser ligada e se está ligada. */
export type AlwaysAllowOffer = { enabled: boolean; checked: boolean; onToggle: () => void };

/**
 * As ações que o motor pediu para aprovar, todas desmarcadas: executar uma ação é uma escolha explícita de quem aprova.
 * O conteúdo de cada ação é do motor e não é mostrado aqui; a tela mostra o que a política mostra (resumo e alvo).
 */
export function ProposedActions({
  pending,
  chosen,
  busy,
  onToggle,
  alwaysAllow
}: {
  pending: PendingApproval;
  chosen: readonly string[];
  busy: boolean;
  onToggle: (id: string) => void;
  /** Ausente quando alguma ação da pausa não pode virar regra. */
  alwaysAllow?: AlwaysAllowOffer;
}) {
  return (
    <PageSection title="Ações propostas">
      <p>
        Nada é gravado no projeto sem a sua aprovação. O conteúdo é gerado pelo motor a partir do impacto já validado,
        não pelo agente. Marque o que quer executar.
      </p>
      <ul className={styles.list}>
        {pending.actions.map((action) => (
          <li key={action.id} className={styles.row}>
            <Checkbox
              label={action.summary}
              checked={chosen.includes(action.id)}
              onChange={() => onToggle(action.id)}
              disabled={busy}
            />
            {action.target ? <p className={styles.path}>{action.target}</p> : null}
          </li>
        ))}
      </ul>
      {alwaysAllow ? (
        <Checkbox
          label="Sempre permitir este tipo de ação neste projeto"
          description={
            alwaysAllow.enabled
              ? 'As próximas ações deste tipo, neste projeto, passam a ser aprovadas sem esperar você. Cada uso fica na trilha de auditoria e você revoga a regra no Resumo do projeto.'
              : 'Marque uma ação para executar para poder ligar esta opção. Ela vale só junto de uma ação aprovada por você.'
          }
          checked={alwaysAllow.checked}
          onChange={alwaysAllow.onToggle}
          disabled={busy || !alwaysAllow.enabled}
        />
      ) : null}
    </PageSection>
  );
}
