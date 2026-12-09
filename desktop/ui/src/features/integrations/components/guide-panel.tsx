import { openExternalLink } from '@/shared/api';
import type { Connector } from '@/shared/schema';
import { Button, Disclosure, ShieldIcon } from '@mariliz/ui-kit';

import { cliStepsFor, type ConnectorGuide } from '../domain/connector-guide';
import styles from './guide-panel.module.scss';

interface GuidePanelProps {
  connector: Connector;
  /** Nulo quando a ferramenta não tem guia de token: o painel só fala do login da ferramenta, se houver. */
  guide: ConnectorGuide | undefined;
  viaCli: boolean;
}

/** Em tela estreita a ajuda abre fechada, para o formulário vir primeiro; em tela larga fica aberta ao lado dele. */
function openByDefault(): boolean {
  return typeof window.matchMedia !== 'function' || window.matchMedia('(min-width: 60rem)').matches;
}

/** Onde achar cada credencial, passo a passo, com o link oficial. O conteúdo é o do guia da ferramenta, só reorganizado. */
export function GuidePanel({ connector, guide, viaCli }: GuidePanelProps) {
  const cli = connector.cli;
  const cliMode = viaCli && cli !== null;
  const steps = cliMode ? cliStepsFor(connector.provider) : (guide?.steps ?? []);
  if (steps.length === 0) return null;

  return (
    <aside className={styles.panel} aria-label="Ajuda para conectar">
      <Disclosure
        key={cliMode ? 'cli' : (guide?.title ?? 'token')}
        defaultOpen={openByDefault()}
        summary={<span className={styles.summary}>Como obter suas credenciais?</span>}
      >
        <section
          className={styles.body}
          aria-label={cliMode ? `Como conectar pelo ${cli.label}` : (guide?.title ?? 'Como conectar')}
        >
          <h3 className={styles.title}>{cliMode ? `Como conectar pelo ${cli.label}` : guide?.title}</h3>
          {!cliMode && guide ? <p className={styles.estimate}>Leva {guide.estimate}.</p> : null}
          <ol className={styles.steps}>
            {steps.map((step) => (
              <li key={step}>{step}</li>
            ))}
          </ol>

          {!cliMode && guide ? (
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
              <ShieldIcon sx={{ fontSize: 16 }} aria-hidden="true" />
              Segurança
            </h4>
            <p className={styles.hint}>{cliMode ? cli.hint : guide?.afterNote}</p>
          </div>
        </section>
      </Disclosure>
    </aside>
  );
}
