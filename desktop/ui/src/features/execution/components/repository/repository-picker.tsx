import { InputField } from '@/shared/components';
import { StatusChip } from '@/shared/components/ui';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import type { CatalogState } from '../../hooks/use-repository-preparation';
import styles from './repository-preparation-card.module.scss';

interface RepositoryPickerProps {
  catalog: CatalogState;
  onChoose: (url: string) => void;
  onSearch: (query: string) => void;
}

/**
 * De onde vem o repositório quando o Spock não o achou sozinho: um endereço digitado ou um da conta do GitHub. Nenhum campo
 * aqui pede token: o acesso a repositório privado vem do login do GitHub CLI ou da conexão em Serviços.
 */
export function RepositoryPicker({ catalog, onChoose, onSearch }: RepositoryPickerProps) {
  const [url, setUrl] = useState('');
  const [query, setQuery] = useState('');

  return (
    <div className={styles.picker} data-testid="repository-picker">
      <form
        className={styles.row}
        onSubmit={(event) => {
          event.preventDefault();
          if (url.trim()) onChoose(url);
        }}
      >
        <InputField
          label="Endereço do repositório"
          placeholder="https://github.com/dono/repositorio"
          size="small"
          value={url}
          onChange={(event) => setUrl(event.target.value)}
        />
        <Button type="submit" size="small" variant="contained" disabled={url.trim() === ''}>
          Usar este endereço
        </Button>
      </form>

      <form
        className={styles.row}
        onSubmit={(event) => {
          event.preventDefault();
          onSearch(query);
        }}
      >
        <InputField
          label="Buscar na minha conta do GitHub"
          placeholder="Nome do repositório ou da organização"
          size="small"
          value={query}
          onChange={(event) => setQuery(event.target.value)}
        />
        <Button type="submit" size="small" variant="outlined" disabled={catalog.status === 'loading'}>
          Buscar
        </Button>
      </form>

      {catalog.status === 'loading' ? <p className={styles.hint}>Consultando o GitHub…</p> : null}
      {catalog.status === 'failed' ? (
        <p role="alert" className={styles.warning}>
          {catalog.message}
        </p>
      ) : null}
      {catalog.status === 'loaded' && catalog.catalog.state !== 'ok' ? (
        <p role="status" className={styles.hint}>
          {catalog.catalog.reason}
        </p>
      ) : null}
      {catalog.status === 'loaded' && catalog.catalog.state === 'ok' ? (
        catalog.catalog.repositories.length === 0 ? (
          <p role="status" className={styles.hint}>
            Nenhum repositório da sua conta combina. Informe o endereço acima.
          </p>
        ) : (
          <ul className={styles.repositories} aria-label="Repositórios do GitHub">
            {catalog.catalog.repositories.map((repository) => (
              <li key={repository.fullName}>
                <Button type="button" size="small" variant="text" onClick={() => onChoose(repository.url)}>
                  {repository.fullName}
                </Button>
                {repository.private ? <StatusChip tone="neutral">Privado</StatusChip> : null}
                {repository.description ? <span className={styles.hint}>{repository.description}</span> : null}
              </li>
            ))}
          </ul>
        )
      ) : null}
      {catalog.status === 'loaded' && catalog.catalog.truncated ? (
        <p className={styles.hint}>A lista foi cortada. Refine a busca para achar o repositório.</p>
      ) : null}
    </div>
  );
}
