import { InputField, ResourceView, StatusChip } from '@/shared/components';
import { InlineNotice } from '@/shared/components/ui';
import { useAsyncResource } from '@/shared/hooks';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useState, type FormEvent } from 'react';

import styles from '../../quality-page.module.scss';
import type { ItemCriteria, QualityApi, ReviewItemRef, ReviewItems } from '../../service/quality-api';

const when = new Intl.DateTimeFormat('pt-BR', { dateStyle: 'short', timeStyle: 'short' });

const METHOD: Record<ItemCriteria['method'], string> = {
  section: 'da seção de critérios de aceite',
  gherkin: 'dos cenários Dado/Quando/Então',
  none: ''
};

interface ItemSourceProps {
  api: QualityApi;
  projectId: string;
  item: ReviewItemRef | null;
  disabled: boolean;
  /** Os critérios chegam já lidos; quem chama decide o que fazer com o texto do campo. */
  onPick: (item: ReviewItemRef, criteria: ItemCriteria) => void;
  onClear: () => void;
}

/**
 * D2: a revisão pode partir de um item que o Spock já sincronizou. Os critérios saem do texto da descrição, sem modelo e sem
 * rede, e vão para o campo de critérios, onde a pessoa os confere e os edita antes de rodar.
 */
export function ItemSource({ api, projectId, item, disabled, onPick, onClear }: ItemSourceProps) {
  const [open, setOpen] = useState(false);
  const [source, setSource] = useState<ItemCriteria | null>(null);
  const [failure, setFailure] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  const pick = async (ref: ReviewItemRef) => {
    setLoading(true);
    setFailure(null);
    try {
      const criteria = await api.itemCriteria(projectId, ref);
      setSource(criteria);
      onPick(ref, criteria);
      setOpen(false);
    } catch {
      setFailure('Não foi possível ler os critérios deste item. Sincronize a fonte de novo e tente outra vez.');
    } finally {
      setLoading(false);
    }
  };

  const clear = () => {
    setSource(null);
    onClear();
  };

  return (
    <div className={styles.itemSource} role="group" aria-label="Item de origem">
      <p className={styles.note}>
        Opcional. Escolha um item que o Spock já sincronizou: os critérios de aceite são lidos da descrição dele e
        aparecem abaixo para você conferir e editar. Só vão ao provedor de IA, junto com o diff, quando você rodar a
        revisão.
      </p>
      {item && source ? <Selected source={source} /> : null}
      {failure ? <InlineNotice tone="danger">{failure}</InlineNotice> : null}
      <div className={styles.itemActions}>
        <Button
          type="button"
          variant="outlined"
          size="small"
          disabled={disabled || loading}
          onClick={() => setOpen((current) => !current)}
        >
          {item ? 'Trocar o item' : 'Escolher um item sincronizado'}
        </Button>
        {item ? (
          <Button type="button" variant="outlined" color="inherit" size="small" disabled={disabled} onClick={clear}>
            Tirar o item
          </Button>
        ) : null}
      </div>
      {open ? (
        <ItemSearch api={api} projectId={projectId} disabled={disabled || loading} onPick={(ref) => void pick(ref)} />
      ) : null}
    </div>
  );
}

function Selected({ source }: { source: ItemCriteria }) {
  const { origin } = source;
  const found = source.criteria.length;
  return (
    <div className={styles.itemSelected}>
      <p className={styles.itemTitle}>
        <strong>{origin.key}</strong> · {origin.title}
      </p>
      <p className={styles.note}>
        {found > 0
          ? `${found} critério(s) inferido(s) ${METHOD[source.method]} do item: confira antes de rodar a revisão.`
          : (source.note ?? 'O item não trouxe critérios.')}
      </p>
      {source.truncated ? (
        <p className={styles.note}>
          A descrição tinha mais critérios, ou mais texto, do que a revisão confere de uma vez: só os primeiros
          entraram.
        </p>
      ) : null}
      {origin.syncedAsOf ? (
        <p className={styles.note}>
          Dados sincronizados até {when.format(new Date(origin.syncedAsOf))}.
          {source.complete ? '' : ' A última sincronização desta fonte não terminou: o item pode ter mudado.'}
        </p>
      ) : null}
    </div>
  );
}

function ItemSearch({
  api,
  projectId,
  disabled,
  onPick
}: {
  api: QualityApi;
  projectId: string;
  disabled: boolean;
  onPick: (item: ReviewItemRef) => void;
}) {
  const [text, setText] = useState('');
  const [query, setQuery] = useState('');
  const items = useAsyncResource(useCallback(() => api.items(projectId, query), [api, projectId, query]));

  const search = (event: FormEvent) => {
    event.preventDefault();
    setQuery(text.trim());
  };

  return (
    <div className={styles.itemSearch}>
      <form className={styles.branchForm} role="search" aria-label="Buscar item sincronizado" onSubmit={search}>
        <InputField
          label="Buscar por id ou título"
          size="small"
          value={text}
          onChange={(event) => setText(event.target.value)}
          slotProps={{ htmlInput: { spellCheck: false } }}
        />
        <Button type="submit" variant="outlined" size="small">
          Buscar
        </Button>
      </form>
      <ResourceView
        resource={items}
        loading="Lendo os itens sincronizados…"
        fallbackError="Não foi possível ler os itens."
      >
        {(value) => <ItemList items={value} disabled={disabled} onPick={onPick} />}
      </ResourceView>
    </div>
  );
}

function ItemList({
  items,
  disabled,
  onPick
}: {
  items: ReviewItems;
  disabled: boolean;
  onPick: (item: ReviewItemRef) => void;
}) {
  if (items.items.length === 0)
    return (
      <p className={styles.note}>
        Nenhum item encontrado. Vincule uma fonte (Jira, GitHub) e sincronize em Integrações, ou mude a busca.
      </p>
    );
  return (
    <>
      <ul className={styles.itemList} aria-label="Itens sincronizados">
        {items.items.map((entry) => (
          <li key={`${entry.integrationId}:${entry.key}`} className={styles.itemRow}>
            <div>
              <div>
                <strong>{entry.key}</strong> · {entry.title}
              </div>
              <div className={styles.itemMeta}>
                <span>
                  {entry.providerName} · {entry.type} · {entry.status}
                </span>
                {entry.hasCriteria ? (
                  <StatusChip tone="success">Tem critérios</StatusChip>
                ) : (
                  <StatusChip tone="neutral">
                    {entry.hasDescription ? 'Sem seção de critérios' : 'Sem descrição'}
                  </StatusChip>
                )}
              </div>
            </div>
            <Button
              type="button"
              variant="outlined"
              size="small"
              disabled={disabled}
              aria-label={`Usar o item ${entry.key}`}
              onClick={() => onPick({ integrationId: entry.integrationId, key: entry.key })}
            >
              Usar
            </Button>
          </li>
        ))}
      </ul>
      {items.total > items.items.length ? (
        <p className={styles.note}>
          Mostrando {items.items.length} de {items.total}. Refine a busca para achar os outros.
        </p>
      ) : null}
    </>
  );
}
