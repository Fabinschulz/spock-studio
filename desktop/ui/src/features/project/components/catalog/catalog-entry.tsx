import { componentRequestState } from '@/features/configure-project';
import { PathList, StatusChip } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import type { CatalogEntry } from '@/shared/schema';
import { plural } from '@/shared/utils';
import { Button, Drawer } from '@mariliz/ui-kit';
import { useId, type ReactNode } from 'react';
import { useNavigate } from 'react-router';

import { HARNESS_STATE } from '../../domain/harness-state';
import { kindInfo, splitTitle } from './catalog-kinds';
import styles from './catalog-library.module.scss';

function Presence({ entry }: { entry: CatalogEntry }) {
  const state =
    entry.state !== null && entry.state in HARNESS_STATE
      ? HARNESS_STATE[entry.state as keyof typeof HARNESS_STATE]
      : null;
  if (entry.presence === 'applied')
    return (
      <>
        <StatusChip tone="success">Aplicado</StatusChip>
        {state && entry.state !== 'intact' ? <StatusChip tone={state.tone}>{state.label}</StatusChip> : null}
      </>
    );
  if (entry.presence === 'excluded')
    return (
      <>
        <StatusChip tone="neutral">Dispensado na declaração</StatusChip>
        {entry.state !== null ? <StatusChip tone="warning">Os arquivos saem na próxima aplicação</StatusChip> : null}
      </>
    );
  if (entry.presence === 'not_applied') return <StatusChip tone="neutral">Não aplicado neste projeto</StatusChip>;
  return null;
}

function facts(entry: CatalogEntry): string {
  const { sheet } = entry;
  return [
    sheet.version ? `v${sheet.version}` : null,
    sheet.files.length > 0 ? plural(sheet.files.length, 'arquivo', 'arquivos') : null,
    sheet.tools.length > 0 ? plural(sheet.tools.length, 'ferramenta', 'ferramentas') : null
  ]
    .filter((fact): fact is string => fact !== null)
    .join(' · ');
}

// O cartão inteiro abre o detalhe: o botão "Ver detalhes" se estende por cima dele, e o título continua fora do botão.
export function EntryCard({
  entry,
  kind,
  icon,
  onOpen
}: {
  entry: CatalogEntry;
  kind: string;
  icon: ReactNode;
  onOpen: () => void;
}) {
  const { sheet } = entry;
  const titleId = useId();
  const meta = facts(entry);
  return (
    <li className={styles.card}>
      <div className={styles.cardHead}>
        <span className={styles.cardIcon} data-kind={kind} aria-hidden="true">
          {icon}
        </span>
        <div className={styles.cardTitles}>
          <h4 id={titleId} className={styles.cardTitle}>
            {sheet.title}
          </h4>
          {meta ? <span className={styles.cardMeta}>{meta}</span> : null}
        </div>
      </div>
      <p className={styles.cardBlurb}>{sheet.whatItDoes}</p>
      <div className={styles.cardFooter}>
        <span className={styles.cardStatus}>
          <Presence entry={entry} />
        </span>
        <Button
          type="button"
          variant="text"
          size="small"
          className={styles.open}
          aria-describedby={titleId}
          onClick={onOpen}
        >
          Ver detalhes
        </Button>
      </div>
    </li>
  );
}

export function CatalogEntryDrawer({
  entry,
  projectOpen,
  onClose
}: {
  entry: CatalogEntry | null;
  projectOpen: boolean;
  onClose: () => void;
}) {
  return (
    <Drawer
      anchor="right"
      open={entry !== null}
      onClose={onClose}
      title={entry?.sheet.title}
      description={entry?.sheet.whatItDoes}
      closeLabel="Fechar o detalhe"
    >
      {entry ? <EntryDetail key={entry.sheet.id} entry={entry} projectOpen={projectOpen} /> : null}
    </Drawer>
  );
}

function EntryDetail({ entry, projectOpen }: { entry: CatalogEntry; projectOpen: boolean }) {
  const { sheet } = entry;
  const info = kindInfo(sheet.kind);
  return (
    <div className={styles.detail}>
      <div className={styles.detailTags}>
        <span className={styles.kindTag}>
          <span className={styles.kindTagIcon} data-kind={info.kind} aria-hidden="true">
            {info.icon}
          </span>
          {splitTitle(info.title).name}
        </span>
        {sheet.version ? <span className={styles.detailVersion}>versão {sheet.version}</span> : null}
      </div>

      {entry.presence !== null ? (
        <div className={styles.detailBlock}>
          <h3 className={styles.detailHeading}>Estado neste projeto</h3>
          <div className={styles.detailPresence}>
            <Presence entry={entry} />
          </div>
        </div>
      ) : null}

      <div className={styles.detailBlock}>
        <h3 className={styles.detailHeading}>Como funciona</h3>
        <dl className={styles.sheet}>
          <dt>Quando age</dt>
          <dd>{sheet.whenItActs}</dd>
          <dt>O que lê</dt>
          <dd>
            <ul className={styles.bullets}>
              {sheet.reads.map((item) => (
                <li key={item}>{item}</li>
              ))}
            </ul>
          </dd>
          <dt>O que pode alterar</dt>
          <dd>
            <ul className={styles.bullets}>
              {sheet.canChange.map((item) => (
                <li key={item}>{item}</li>
              ))}
            </ul>
          </dd>
          {sheet.tools.length > 0 ? (
            <>
              <dt>Ferramentas</dt>
              <dd>
                <ul className={styles.tools}>
                  {sheet.tools.map((tool) => (
                    <li key={tool.name}>
                      <code className={styles.toolName}>{tool.name}</code>: {tool.plain}
                    </li>
                  ))}
                </ul>
              </dd>
            </>
          ) : null}
        </dl>
      </div>

      <div className={styles.detailBlock}>
        <h3 className={styles.detailHeading}>Onde fica</h3>
        <dl className={styles.sheet}>
          <dt>Onde fica no projeto</dt>
          <dd>
            <PathList aria-label={`Arquivos de ${sheet.title}`} items={sheet.files.map((file) => ({ path: file }))} />
          </dd>
          <dt>De onde veio</dt>
          <dd>{sheet.origin}</dd>
        </dl>
      </div>

      {projectOpen ? <EntryActions entry={entry} /> : null}
    </div>
  );
}

/** As mesmas ações de Estado e revisões: cada uma só abre o plano em Configurar, que pede aprovação. */
function EntryActions({ entry }: { entry: CatalogEntry }) {
  const navigate = useNavigate();
  const { sheet } = entry;
  const item = { id: sheet.id, label: sheet.title };
  const request = (kind: 'exclude' | 'include') =>
    void navigate(pathTo('configure'), { state: componentRequestState({ [kind]: [item] }) });

  return (
    <div className={styles.detailBlock}>
      <h3 className={styles.detailHeading}>Ações</h3>
      <div className={styles.actions}>
        {sheet.manageable && entry.presence === 'applied' ? (
          <Button type="button" variant="outlined" size="small" onClick={() => request('exclude')}>
            Dispensar
          </Button>
        ) : null}
        {sheet.manageable && entry.presence === 'excluded' ? (
          <Button type="button" variant="outlined" size="small" onClick={() => request('include')}>
            Voltar a aplicar
          </Button>
        ) : null}
        <Button type="button" variant="text" size="small" onClick={() => void navigate(pathTo('configure'))}>
          Abrir Configurar
        </Button>
      </div>
      <p className={styles.actionsHint}>
        Abre o plano em Configurar: nada muda sem a sua aprovação, e a aplicação pode ser revertida.
      </p>
    </div>
  );
}
