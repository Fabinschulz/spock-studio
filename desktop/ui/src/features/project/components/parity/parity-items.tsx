import { FilterChip, FilterChipRow, InlineNotice, SelectInput, StatusBadge } from '@/shared/components';
import {
  PARITY_STATES,
  type ParityCapability,
  type ParityCounterpart,
  type ParityEvidence,
  type ParityReport,
  type ParityState,
  type ParityStateItem
} from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useId, useState } from 'react';

import { SUPPORT_ICON } from '../modernization/modernization-labels';
import shared from '../modernization/modernization.module.scss';
import {
  COUNTERPART_ROLE,
  PARITY_STATE,
  VERDICT,
  capabilityKindLabel,
  capabilityName,
  confidenceLabel,
  counterpartKindLabel,
  evidenceLine,
  groupByState,
  missingCallText,
  notComparedText,
  reasonText,
  sustainedByLabel,
  validationLabel,
  type DeclarationSubject
} from '../../domain/parity';
import { ParityDeclareForm } from './parity-declare';
import styles from './parity.module.scss';

type Declare = (subject: DeclarationSubject, reason: string) => Promise<boolean>;

interface ParityItemsProps {
  report: ParityReport;
  busy: boolean;
  onDeclare: Declare;
}

/**
 * As funcionalidades do legado, na ordem dos estados do relatório. Cada linha abre a evidência a favor e contra de cada
 * correspondente e é onde a pessoa decide: confirmar ou recusar um par, apontar o correspondente que o casamento não achou,
 * ou tirar a funcionalidade da conta (substituída, não aplicável).
 */
export function ParityItems({ report, busy, onDeclare }: ParityItemsProps) {
  const [filter, setFilter] = useState<ParityState | 'all'>('all');
  const groups = groupByState(report.items, PARITY_STATES);
  // Uma declaração pode esvaziar o estado que estava filtrado: a lista volta a mostrar tudo em vez de ficar vazia.
  const active = groups.some((group) => group.state === filter) ? filter : 'all';
  const visible = active === 'all' ? report.items : report.items.filter((item) => item.state === active);

  return (
    <section className={shared.group} aria-label="Funcionalidades do legado">
      <div className={shared.groupHead}>
        <h3 className={shared.groupTitle}>Funcionalidades do legado</h3>
        <span className={shared.groupHint}>Abra uma linha para ver a evidência a favor e contra, e decidir</span>
      </div>

      {report.items.length === 0 ? (
        <p className={shared.lead}>
          O índice do projeto legado não tem funcionalidade lida (tela ou endpoint). Veja os pontos cegos: um framework
          sem leitor aparece lá, não como &quot;sem funcionalidades&quot;.
        </p>
      ) : (
        <>
          {groups.length > 1 ? (
            <FilterChipRow aria-label="Filtrar por estado">
              <FilterChip
                label="Todas"
                count={report.items.length}
                selected={active === 'all'}
                onClick={() => setFilter('all')}
              />
              {groups.map((group) => (
                <FilterChip
                  key={group.state}
                  label={PARITY_STATE[group.state].label}
                  count={group.items.length}
                  selected={active === group.state}
                  onClick={() => setFilter(group.state)}
                />
              ))}
            </FilterChipRow>
          ) : null}

          <div className={shared.tableWrap}>
            <table className={shared.table}>
              <caption className="visually-hidden">Funcionalidades do legado por estado de paridade</caption>
              <thead>
                <tr>
                  <th scope="col">Funcionalidade</th>
                  <th scope="col">Paridade</th>
                  <th scope="col">Sustentada por</th>
                  <th scope="col">Menor classe</th>
                  <th scope="col">No moderno</th>
                </tr>
              </thead>
              <tbody>
                {visible.map((item) => (
                  <ItemRows
                    key={item.capability.id}
                    item={item}
                    modernOnly={report.modernOnly}
                    busy={busy}
                    onDeclare={onDeclare}
                  />
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}

      {report.cut.items > 0 ? (
        <p className={shared.lead}>
          Lista cortada em {report.cut.limit}: {report.cut.items} funcionalidades do legado ficaram fora desta leitura.
          O relatório conta todas.
        </p>
      ) : null}
    </section>
  );
}

function ItemRows({
  item,
  modernOnly,
  busy,
  onDeclare
}: {
  item: ParityStateItem;
  modernOnly: ParityCapability[];
  busy: boolean;
  onDeclare: Declare;
}) {
  const [open, setOpen] = useState(false);
  const detailId = useId();
  const meta = PARITY_STATE[item.state];
  const validation = validationLabel(item.validation);
  const name = capabilityName(item.capability);

  return (
    <>
      <tr>
        <th scope="row">
          <button
            type="button"
            className={shared.versionSummary}
            aria-expanded={open}
            aria-controls={detailId}
            onClick={() => setOpen((value) => !value)}
          >
            <span className={shared.mono}>{name}</span>
            <span className={shared.versionId}>{capabilityKindLabel(item.capability.kind)}</span>
          </button>
        </th>
        <td data-label="Paridade">
          <span className={styles.state}>
            <StatusBadge tone={meta.tone} icon={SUPPORT_ICON[meta.tone]} variant="label">
              {meta.label}
            </StatusBadge>
            {validation ? <span className={styles.qualifier}>{validation}</span> : null}
            {item.contested ? <span className={styles.qualifier}>contestada</span> : null}
          </span>
        </td>
        <td data-label="Sustentada por">{sustainedByLabel(item.sustainedBy)}</td>
        <td data-label="Menor classe">{confidenceLabel(item.confidence)}</td>
        <td data-label="No moderno">
          {item.counterparts.length === 0
            ? 'Nenhum'
            : item.counterparts.map((counterpart) => capabilityName(counterpart.modern)).join(', ')}
        </td>
      </tr>
      {open ? (
        <tr className={shared.detailRow}>
          <td colSpan={5}>
            <div id={detailId} className={shared.detailPanel} role="group" aria-label={`Evidência de ${name}`}>
              <ItemDetail item={item} modernOnly={modernOnly} busy={busy} onDeclare={onDeclare} />
            </div>
          </td>
        </tr>
      ) : null}
    </>
  );
}

function ItemDetail({
  item,
  modernOnly,
  busy,
  onDeclare
}: {
  item: ParityStateItem;
  modernOnly: ParityCapability[];
  busy: boolean;
  onDeclare: Declare;
}) {
  const [pending, setPending] = useState<DeclarationSubject | null>(null);
  const [pointed, setPointed] = useState('');
  const legacy = item.capability;
  const name = capabilityName(legacy);
  const pointedCapability = modernOnly.find((capability) => capability.id === pointed) ?? null;
  const observed = item.observed.passed + item.observed.failed;

  const submit = async (reason: string) => {
    if (pending && (await onDeclare(pending, reason))) setPending(null);
  };

  return (
    <>
      <p className={styles.reason}>{reasonText(item.reason)}</p>
      {item.reason === 'no_counterpart' ? (
        <p className={shared.lead}>
          Isso não prova que a funcionalidade falta no moderno. Se ela existe lá, aponte o correspondente abaixo; se foi
          deixada de fora de propósito, declare.
        </p>
      ) : null}
      {item.contested ? (
        <InlineNotice tone="warning">
          A sua declaração contradiz a evidência lida. A declaração vale, e a evidência contrária continua listada.
        </InlineNotice>
      ) : null}
      {observed > 0 ? (
        <p className={shared.lead}>
          Cenários observados: {item.observed.passed} passaram e {item.observed.failed} falharam.
        </p>
      ) : null}

      {item.missing.calls.length > 0 ? (
        <TextList
          label={`Chamadas do legado sem cobertura em ${name}`}
          title="Chamadas externas do legado que nenhum par que sustenta cobre"
          items={item.missing.calls.map(missingCallText)}
          mono
          note={item.missing.truncated ? 'A lista guardada foi cortada: pode faltar mais do que o listado.' : null}
        />
      ) : null}
      {item.dependencies.length > 0 ? (
        <TextList
          label={`Dependências não migradas de ${name}`}
          title="Dependências do legado ausentes no destino"
          items={item.dependencies.map(
            (dependency) => `${dependency.kind}: ${dependency.name} (${confidenceLabel(dependency.confidence)})`
          )}
        />
      ) : null}
      {item.rules.length > 0 ? (
        <TextList
          label={`Regras sem correspondente de ${name}`}
          title="Regras aprovadas sem correspondente no destino"
          items={item.rules}
        />
      ) : null}

      {item.counterparts.map((counterpart) => (
        <Counterpart
          key={counterpart.modern.id}
          legacy={legacy}
          counterpart={counterpart}
          busy={busy || pending !== null}
          onAsk={setPending}
        />
      ))}

      {pending ? (
        <ParityDeclareForm subject={pending} busy={busy} onSubmit={submit} onCancel={() => setPending(null)} />
      ) : (
        <fieldset className={shared.fieldset}>
          <legend>Declarar sobre {name}</legend>
          {modernOnly.length > 0 ? (
            <div className={styles.point}>
              <SelectInput
                label={`Correspondente de ${name} no moderno`}
                fullWidth
                disabled={busy}
                value={pointed}
                onChange={(event) => setPointed(String(event.target.value))}
                options={modernOnly.map((capability) => ({
                  label: `${capabilityName(capability)} (${capabilityKindLabel(capability.kind)})`,
                  value: capability.id
                }))}
              />
              <Button
                type="button"
                variant="outlined"
                size="small"
                disabled={busy || !pointedCapability}
                onClick={() => setPending({ verdict: 'confirm', legacy, modern: pointedCapability })}
              >
                Apontar este correspondente
              </Button>
            </div>
          ) : null}
          <div className={shared.decideActions}>
            <Button
              type="button"
              variant="outlined"
              color="inherit"
              size="small"
              disabled={busy}
              onClick={() => setPending({ verdict: 'replaced', legacy, modern: null })}
            >
              {VERDICT.replaced.action}
            </Button>
            <Button
              type="button"
              variant="outlined"
              color="inherit"
              size="small"
              disabled={busy}
              onClick={() => setPending({ verdict: 'not_applicable', legacy, modern: null })}
            >
              {VERDICT.not_applicable.action}
            </Button>
          </div>
        </fieldset>
      )}
    </>
  );
}

function Counterpart({
  legacy,
  counterpart,
  busy,
  onAsk
}: {
  legacy: ParityCapability;
  counterpart: ParityCounterpart;
  busy: boolean;
  onAsk: (subject: DeclarationSubject) => void;
}) {
  const name = capabilityName(counterpart.modern);
  const role = COUNTERPART_ROLE[counterpart.role];

  return (
    <div className={styles.counterpart} role="group" aria-label={`Correspondente ${name}`}>
      <div className={styles.counterpartHead}>
        <span className={shared.mono}>{name}</span>
        <StatusBadge tone={role.tone} icon={SUPPORT_ICON[role.tone]} variant="label">
          {role.label}
        </StatusBadge>
        <span className={shared.stepMeta}>
          {counterpartKindLabel(counterpart.kind)} · menor classe: {confidenceLabel(counterpart.confidence)}
        </span>
      </div>
      {counterpart.verdict ? (
        <p className={shared.lead}>
          Sua declaração: {VERDICT[counterpart.verdict].done}
          {counterpart.declaration ? ` (${counterpart.declaration})` : ''}.
        </p>
      ) : null}
      {counterpart.observed ? (
        <p className={shared.lead}>
          Cenários observados neste par: {counterpart.observed.passed} passaram e {counterpart.observed.failed}{' '}
          falharam.
        </p>
      ) : null}

      <div className={styles.split}>
        <EvidenceList
          title="A favor"
          label={`Evidências a favor de ${name}`}
          items={counterpart.for}
          empty="Nenhuma evidência a favor foi lida."
        />
        <EvidenceList
          title="Contra"
          label={`Evidências contra ${name}`}
          items={counterpart.against}
          empty="Nenhuma evidência contrária foi lida."
        />
      </div>
      {counterpart.notCompared.length > 0 ? (
        <TextList
          label={`O que não foi comparado com ${name}`}
          title="Não comparado"
          items={counterpart.notCompared.map(notComparedText)}
        />
      ) : null}

      <div className={shared.decideActions}>
        {counterpart.verdict === 'confirm' ? null : (
          <Button
            type="button"
            variant="outlined"
            size="small"
            disabled={busy}
            aria-label={`Confirmar o par com ${name}`}
            onClick={() => onAsk({ verdict: 'confirm', legacy, modern: counterpart.modern })}
          >
            {VERDICT.confirm.action}
          </Button>
        )}
        {counterpart.verdict === 'refuse' ? null : (
          <Button
            type="button"
            variant="outlined"
            color="inherit"
            size="small"
            disabled={busy}
            aria-label={`Recusar o par com ${name}`}
            onClick={() => onAsk({ verdict: 'refuse', legacy, modern: counterpart.modern })}
          >
            {VERDICT.refuse.action}
          </Button>
        )}
      </div>
    </div>
  );
}

function EvidenceList({
  title,
  label,
  items,
  empty
}: {
  title: string;
  label: string;
  items: ParityEvidence[];
  empty: string;
}) {
  return (
    <div className={styles.evidence}>
      <p className={styles.evidenceTitle}>{title}</p>
      {items.length === 0 ? (
        <p className={shared.lead}>{empty}</p>
      ) : (
        <ul className={shared.plainList} aria-label={label}>
          {items.map((item) => {
            const line = evidenceLine(item);
            return (
              <li key={`${item.kind}-${item.finding}`}>
                {line.text} <span className={shared.stepMeta}>(classe: {line.confidence})</span>
                {line.calls.length > 0 ? (
                  <ul className={styles.calls}>
                    {line.calls.map((call) => (
                      <li key={call} className={shared.mono}>
                        {call}
                      </li>
                    ))}
                  </ul>
                ) : null}
                {line.notes.map((note) => (
                  <p key={note} className={shared.lead}>
                    {note}
                  </p>
                ))}
              </li>
            );
          })}
        </ul>
      )}
    </div>
  );
}

function TextList({
  label,
  title,
  items,
  mono = false,
  note = null
}: {
  label: string;
  title: string;
  items: string[];
  mono?: boolean;
  note?: string | null;
}) {
  return (
    <div className={styles.evidence}>
      <p className={styles.evidenceTitle}>{title}</p>
      <ul className={shared.plainList} aria-label={label}>
        {items.map((item) => (
          <li key={item} className={mono ? shared.mono : undefined}>
            {item}
          </li>
        ))}
      </ul>
      {note ? <p className={shared.lead}>{note}</p> : null}
    </div>
  );
}
