import type { EngineClient } from '@/shared/api';
import { InlineNotice, StatusBadge } from '@/shared/components';
import { useAction } from '@/shared/hooks';
import type { ModernizationParity } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';

import { SUPPORT_ICON } from '../modernization/modernization-labels';
import shared from '../modernization/modernization.module.scss';
import {
  STANDING,
  declarationRequest,
  parityReach,
  parityStanding,
  screenWording,
  sideLabel,
  staleSidesText,
  type DeclarationSubject
} from '../../domain/parity';
import { computeParity, declareParity } from '../../service/project-api';
import { ParityDeclarations } from './parity-declarations';
import { ParityItems } from './parity-items';
import { ParityLimits } from './parity-limits';
import { ModernOnly, ParityReportPanel } from './parity-report';

interface ParityPanelProps {
  client: EngineClient;
  pairId: string;
  value: ModernizationParity;
  onChange: () => void;
}

/**
 * A paridade de um par: em que pé está o cálculo, o relatório, as funcionalidades com a evidência e as declarações. Sem
 * resultado que valha para a revisão atual dos dois índices nada é listado, e a tela diz que isso não é "nada migrado".
 */
export function ParityPanel({ client, pairId, value, onChange }: ParityPanelProps) {
  const { parity, declarations } = value;
  const action = useAction(onChange);
  const standing = parityStanding(parity);
  const meta = STANDING[standing];
  const ready = standing === 'ready';
  const staleSides = staleSidesText(parity);
  // Sem resultado que valha, o motor já manda a frase que explica o porquê: repetir a da tela seria dizer duas vezes.
  const engineExplains = !ready && standing !== 'unanswered' && parity.limitations.length > 0;

  const compute = () =>
    action.run(() => computeParity(client, pairId), 'Não foi possível calcular a paridade do par.', {
      name: 'compute',
      success: (result) =>
        parityStanding(result.parity) === 'ready'
          ? 'Paridade calculada para a revisão atual dos dois índices.'
          : 'O cálculo terminou sem um resultado que valha: o motivo está nas limitações abaixo.'
    });

  const declare = (subject: DeclarationSubject, reason: string) =>
    action.run(
      () => declareParity(client, pairId, declarationRequest(subject, reason)),
      'Não foi possível gravar a declaração.',
      {
        name: 'declare',
        success: (result) =>
          `Declaração ${result.declarationId} gravada.` +
          (result.redacted ? ' Um trecho com cara de segredo foi trocado por uma marca antes de gravar.' : '')
      }
    );

  const computing = action.running?.name === 'compute';

  return (
    <div className={shared.stack}>
      <section className={shared.group} aria-label="Situação da paridade">
        <div className={shared.headMain}>
          <StatusBadge tone={meta.tone} icon={SUPPORT_ICON[meta.tone]}>
            {meta.label}
          </StatusBadge>
          {engineExplains ? null : <p className={shared.lead}>{meta.hint}</p>}
          {ready && parity.matching.computedAt ? (
            <p className={shared.path}>
              Casamento calculado{' '}
              <time dateTime={parity.matching.computedAt}>{formatEngineDate(parity.matching.computedAt)}</time>
            </p>
          ) : null}
          {standing === 'stale' && staleSides ? <p className={shared.lead}>{staleSides}</p> : null}
        </div>

        {parity.limitations.length > 0 ? (
          <ul className={shared.plainList} aria-label="Limitações desta leitura">
            {parity.limitations.map((limit) => (
              <li key={`${limit.code}-${limit.side ?? ''}`} className={shared.lead}>
                {limit.side ? `No ${sideLabel(limit.side)}: ` : ''}
                {screenWording(limit.message)}
              </li>
            ))}
          </ul>
        ) : null}

        <div className={shared.decideActions}>
          <Button
            type="button"
            variant={ready ? 'outlined' : 'contained'}
            color={ready ? 'inherit' : 'primary'}
            size="small"
            disabled={action.busy}
            onClick={() => void compute()}
          >
            {computing ? 'Calculando…' : ready ? 'Calcular de novo' : 'Calcular a paridade'}
          </Button>
        </div>
        <p className={shared.lead}>
          Calcular compara os dois índices como estão agora e grava só no arquivo do par: nenhum dos dois projetos é
          alterado, e as suas declarações continuam valendo.
        </p>
      </section>

      {action.notice ? <InlineNotice tone="success">{action.notice.text}</InlineNotice> : null}
      {action.error ? <InlineNotice tone="danger">{screenWording(action.error)}</InlineNotice> : null}

      {ready && parity.summary ? (
        <>
          <ParityReportPanel summary={parity.summary} reach={parityReach(parity)} />
          <ParityItems report={parity} busy={action.busy} onDeclare={declare} />
          <ModernOnly report={parity} />
        </>
      ) : null}

      <ParityDeclarations declarations={declarations} report={parity} />
      <ParityLimits report={parity} />
    </div>
  );
}
