import { Disclosure, InlineNotice, ProviderLogo, StatusLabel } from '@/shared/components';
import { useCopyToClipboard } from '@/shared/hooks';
import { Button } from '@mariliz/ui-kit';
import { useEffect, useRef } from 'react';

import { explainFailure, formatEntryReport } from '../domain/failure-explanation';
import { agoText, KIND_LABEL, KIND_LABEL_PLURAL, type HubEntry } from '../domain/hub-entry';
import styles from '../connections-hub-page.module.scss';

interface HubDetailProps {
  id: string;
  entry: HubEntry;
  now: Date;
  busy: boolean;
  checking: boolean;
  onRecheck: () => void;
  onClose: () => void;
}

/** Diz a tela de destino pelo nome que o menu dá a ela: "Conexões" sozinho não diz qual das três abre. */
const manageLabel = (entry: HubEntry) =>
  `${entry.health === 'available' ? 'Conectar' : 'Abrir'} em ${KIND_LABEL_PLURAL[entry.kind]}`;

export function HubDetail({ id, entry, now, busy, checking, onRecheck, onClose }: HubDetailProps) {
  const title = useRef<HTMLHeadingElement>(null);
  const { state, copy } = useCopyToClipboard({ resetAfterMs: 4000 });
  const explanation = entry.failure ? explainFailure(entry.failure.code, entry.failure.message) : null;

  const panel = useRef<HTMLElement>(null);

  // Abrir o detalhe leva o foco para ele: quem usa teclado ou leitor de tela não precisa procurá-lo.
  useEffect(() => title.current?.focus(), [entry.id]);

  // Um ouvinte no elemento, e não `onKeyDown` no JSX: o painel não é um controle, só atende ao Esc que vem de dentro dele.
  useEffect(() => {
    const element = panel.current;
    if (!element) return;
    const onKeyDown = (event: globalThis.KeyboardEvent) => {
      if (event.key !== 'Escape') return;
      event.stopPropagation();
      onClose();
    };
    element.addEventListener('keydown', onKeyDown);
    return () => element.removeEventListener('keydown', onKeyDown);
  }, [onClose]);

  return (
    <aside ref={panel} id={id} className={styles.detail} aria-label={`Detalhe de ${entry.name}`}>
      <header className={styles.detailHead}>
        <div className={styles.detailIdentity}>
          <ProviderLogo provider={entry.provider} />
          <h2 ref={title} tabIndex={-1} className={styles.detailTitle}>
            {entry.name}
          </h2>
        </div>
        <Button type="button" variant="text" color="inherit" size="small" onClick={onClose}>
          Fechar
        </Button>
      </header>

      <dl className={styles.facts}>
        <div>
          <dt>Estado</dt>
          <dd>
            <StatusLabel tone={entry.tone}>{entry.statusLabel}</StatusLabel>
          </dd>
        </div>
        <div>
          <dt>Tipo</dt>
          <dd>{KIND_LABEL[entry.kind]}</dd>
        </div>
        <div>
          <dt>Conta ou modelo</dt>
          <dd>{entry.detail}</dd>
        </div>
        {entry.health !== 'available' ? (
          <div>
            <dt>Última conferência</dt>
            <dd>{agoText(entry.checkedAt, now)}</dd>
          </div>
        ) : null}
        {entry.projects !== null ? (
          <div>
            <dt>Usada em</dt>
            <dd>
              {entry.projects === 0
                ? 'Nenhum projeto'
                : entry.projects === 1
                  ? '1 projeto'
                  : `${entry.projects} projetos`}
            </dd>
          </div>
        ) : null}
      </dl>

      {entry.failure && explanation ? (
        <InlineNotice tone="danger" title="O que aconteceu">
          <p>{explanation.happened}</p>
          <p>
            <strong>O que fazer:</strong> {explanation.todo}
          </p>
          <Disclosure summary="Detalhe técnico">
            <p className={styles.technical}>
              {entry.failure.code} · {entry.failure.message}
              <br />
              {entry.failure.at}
            </p>
          </Disclosure>
        </InlineNotice>
      ) : null}

      <div className={styles.detailActions}>
        {entry.failure ? (
          <Button type="button" variant="text" color="inherit" onClick={() => void copy(formatEntryReport(entry, now))}>
            Copiar relatório
          </Button>
        ) : null}
        <Button variant="outlined" color="inherit" href={entry.manageTo}>
          {manageLabel(entry)}
        </Button>
        {entry.recheck ? (
          <Button type="button" variant="contained" disabled={busy} onClick={onRecheck}>
            {checking ? 'Conferindo…' : 'Conferir agora'}
          </Button>
        ) : null}
      </div>
      <p className={styles.meta} role="status">
        {state === 'copied' ? 'Relatório copiado. Não inclui credencial nem caminho de projeto.' : null}
        {state === 'failed' ? 'Não foi possível copiar. Selecione o detalhe técnico e copie à mão.' : null}
      </p>
    </aside>
  );
}
