import type { EngineClient } from '@/shared/api';
import { cn } from '@/shared/utils';
import { describeProfiles, type UsageProfileId } from '@/shared/usage-profile';
import { Button, LoadingBar, StatusGlyph, type StatusGlyphState } from '@mariliz/ui-kit';

import { stillChecking, type ReadinessCheck, type ReadinessState } from '../../../domain/readiness';
import styles from '../first-run.module.scss';
import { useReadiness } from '../../../hooks/use-readiness';
import { StageHeading } from './stage-heading';

const GLYPH: Record<ReadinessState, { state: StatusGlyphState; label: string }> = {
  checking: { state: 'running', label: 'conferindo' },
  done: { state: 'done', label: 'pronto' },
  pending: { state: 'warning', label: 'para configurar depois' },
  unknown: { state: 'skipped', label: 'sem leitura' }
};

// "Pronto" só quando tudo foi conferido e está pronto; com pendência ou sem leitura, dá para começar, mas sem prometer mais.
function title(checks: readonly ReadinessCheck[]): string {
  if (stillChecking(checks)) return 'Preparando seu ambiente';
  return checks.every((check) => check.state === 'done') ? 'Seu ambiente está pronto' : 'Tudo certo para começar';
}

interface PreparingStageProps {
  client: EngineClient;
  profiles: readonly UsageProfileId[];
  onBack: () => void;
  onFinish: () => void;
  busy: boolean;
}

/** A confirmação e a preparação na mesma tela: diz o que foi escolhido, confere o ambiente e deixa entrar a qualquer momento. */
export function PreparingStage({ client, profiles, onBack, onFinish, busy }: PreparingStageProps) {
  const checks = useReadiness(client, profiles);
  const checking = stillChecking(checks);
  const settled = checks.filter((check) => check.state !== 'checking').length;

  return (
    <div className={styles.stage}>
      <StageHeading
        eyebrow="Passo 2 de 2"
        title={title(checks)}
        lead={`Perfis escolhidos: ${describeProfiles(profiles)}. O menu e as sugestões já seguem essa escolha.`}
      />

      <section className={cn(styles.readiness, styles.narrow)} aria-labelledby="preparacao-titulo" data-reveal>
        <div className={styles.readinessHead}>
          <h2 id="preparacao-titulo" className={styles.readinessTitle}>
            O que o Spock encontrou
          </h2>
          <span className={styles.readinessStatus} role="status">
            {checking
              ? `Conferindo… ${settled} de ${checks.length}`
              : 'Conferido. O que ficou pendente não impede de começar.'}
          </span>
        </div>
        <LoadingBar
          variant="determinate"
          value={(settled / checks.length) * 100}
          aria-label="Progresso da preparação"
        />
        <ul className={styles.checks}>
          {checks.map((check) => (
            <li key={check.id} className={styles.check} data-state={check.state}>
              <StatusGlyph state={GLYPH[check.state].state} label={GLYPH[check.state].label} />
              <div className={styles.checkBody}>
                <span className={styles.checkLabel}>{check.label}</span>
                <span className={styles.checkText}>{check.text}</span>
              </div>
            </li>
          ))}
        </ul>
      </section>

      <footer className={cn(styles.footer, styles.narrow)} data-reveal>
        <Button type="button" variant="text" color="inherit" size="small" disabled={busy} onClick={onBack}>
          Voltar e ajustar
        </Button>
        <Button type="button" variant="contained" size="small" disabled={busy} onClick={onFinish}>
          Abrir o Spock
        </Button>
      </footer>
    </div>
  );
}
