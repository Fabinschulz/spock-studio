import { openAuthorizationPage } from '@/shared/api';
import { useCopyToClipboard } from '@/shared/hooks';
import { Button } from '@mariliz/ui-kit';

import type { CloudLoginState } from '../hooks/use-cloud-login';
import styles from './cloud-login-panel.module.scss';

interface CloudLoginPanelProps {
  login: CloudLoginState;
  onCancel: () => void;
}

/** O que a pessoa precisa durante o login: o comando que o Spock está rodando, o código a confirmar e a página onde confirmar. */
export function CloudLoginPanel({ login, onCancel }: CloudLoginPanelProps) {
  const clipboard = useCopyToClipboard({ resetAfterMs: 3000 });
  const { prompt } = login;

  return (
    <section className={styles.panel} aria-label="Login na nuvem" role="status">
      <p className={styles.title}>
        {login.phase === 'starting'
          ? 'Preparando o login…'
          : prompt
            ? 'Confirme o código na página de login'
            : 'Aguardando você concluir o login no navegador'}
      </p>

      {login.command ? (
        <p className={styles.command}>
          O Spock está rodando <code>{login.command}</code>
        </p>
      ) : null}

      {prompt ? (
        <>
          <p className={styles.code} aria-label={`Código do login: ${prompt.code}`}>
            {prompt.code}
          </p>
          <p className={styles.hint}>
            {login.pageNotOpened
              ? 'Não foi possível abrir o navegador sozinho. Abra a página pelo botão e confirme que o código é este.'
              : 'A página abriu no navegador do sistema. Confirme que o código é este e autorize o acesso.'}
          </p>
          <div className={styles.actions}>
            <Button
              type="button"
              size="small"
              variant="contained"
              onClick={() => void openAuthorizationPage(prompt.url)}
            >
              Abrir a página de login
            </Button>
            <Button type="button" size="small" variant="outlined" onClick={() => void clipboard.copy(prompt.code)}>
              {clipboard.state === 'copied' ? 'Código copiado' : 'Copiar o código'}
            </Button>
            <Button type="button" size="small" variant="text" onClick={onCancel}>
              Cancelar
            </Button>
          </div>
        </>
      ) : (
        <div className={styles.actions}>
          <Button type="button" size="small" variant="text" onClick={onCancel}>
            Cancelar
          </Button>
        </div>
      )}
    </section>
  );
}
