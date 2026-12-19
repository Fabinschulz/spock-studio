import { AppIcon } from '@/shared/components';
import { openExternalLink } from '@/shared/api';
import type { Connector } from '@/shared/schema';
import { Button, Disclosure } from '@mariliz/ui-kit';

import { cliStepsFor, oauthStepsFor, type ConnectorGuide } from '../../domain/connector-guide';
import styles from './guide-panel.module.scss';

interface GuidePanelProps {
  connector: Connector;
  /** Nulo quando a ferramenta não tem guia de token: o painel só fala do login da ferramenta, se houver. */
  guide: ConnectorGuide | undefined;
  viaCli: boolean;
  /** Entrando com a conta do provedor: o painel conta o que acontece no navegador, em vez de onde criar uma credencial. */
  viaOAuth?: boolean;
}

/** Em tela estreita a ajuda abre fechada, para o formulário vir primeiro; em tela larga fica aberta ao lado dele. */
function openByDefault(): boolean {
  return typeof window.matchMedia !== 'function' || window.matchMedia('(min-width: 60rem)').matches;
}

/** Onde achar cada credencial, passo a passo, com o link oficial. O conteúdo é o do guia da ferramenta, só reorganizado. */
export function GuidePanel({ connector, guide, viaCli, viaOAuth = false }: GuidePanelProps) {
  const cli = connector.cli;
  const oauth = connector.oauth;
  const oauthMode = viaOAuth && oauth !== null && !viaCli;
  const cliMode = viaCli && cli !== null;
  const steps = oauthMode
    ? oauthStepsFor(connector.provider)
    : cliMode
      ? cliStepsFor(connector.provider)
      : (guide?.steps ?? []);
  if (steps.length === 0) return null;
  const title = oauthMode
    ? `Como entrar com a conta`
    : cliMode
      ? `Como conectar pelo ${cli.label}`
      : (guide?.title ?? 'Como conectar');

  return (
    <aside className={styles.panel} aria-label="Ajuda para conectar">
      <Disclosure
        key={oauthMode ? 'oauth' : cliMode ? 'cli' : (guide?.title ?? 'token')}
        defaultOpen={openByDefault()}
        summary={
          <span className={styles.summary}>
            {oauthMode ? 'Como funciona o login?' : 'Como obter suas credenciais?'}
          </span>
        }
      >
        <section className={styles.body} aria-label={title}>
          <h3 className={styles.title}>{title}</h3>
          {!cliMode && !oauthMode && guide ? <p className={styles.estimate}>Leva {guide.estimate}.</p> : null}
          <ol className={styles.steps}>
            {steps.map((step) => (
              <li key={step}>{step}</li>
            ))}
          </ol>

          {!cliMode && !oauthMode && guide ? (
            <>
              <div className={styles.actions}>
                <Button type="button" variant="outlined" onClick={() => void openExternalLink(guide.link.url)}>
                  {guide.link.label}
                </Button>
              </div>
              <p className={styles.hint}>
                Se a página não abrir, copie este endereço: <span className={styles.url}>{guide.link.url}</span>
              </p>
            </>
          ) : null}

          <div className={styles.security}>
            <h4 className={styles.securityTitle}>
              <AppIcon name="security" size="sm" />
              Segurança
            </h4>
            <p className={styles.hint}>{oauthMode ? oauth.hint : cliMode ? cli.hint : guide?.afterNote}</p>
          </div>
        </section>
      </Disclosure>
    </aside>
  );
}
