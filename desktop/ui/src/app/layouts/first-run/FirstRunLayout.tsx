import { FirstRunFlow } from '@/features/onboarding';
import { isTauriRuntime, tauriEngineClient } from '@/shared/api';
import { Logo } from '@/shared/components';
import { app } from '@/shared/config/app';
import { NeuralBackdrop } from '@/shared/motion';

import { WindowControls } from '../app-shell';
import styles from './FirstRunLayout.module.scss';

/**
 * A janela antes da primeira escolha de perfil: só a barra de título (para arrastar, minimizar e fechar) e a primeira
 * abertura, sobre a rede do fundo. Nenhum menu, nenhuma tela de trabalho: o ambiente principal só abre depois da escolha.
 */
export function FirstRunLayout() {
  return (
    <div className={styles.window}>
      <NeuralBackdrop />
      <header className={styles.titlebar} data-tauri-drag-region>
        <span className={styles.brand}>
          <Logo className={styles.logo} />
          <span>{app.name}</span>
        </span>
        {isTauriRuntime() ? <WindowControls /> : null}
      </header>
      <main className={styles.main}>
        <FirstRunFlow client={tauriEngineClient} />
      </main>
    </div>
  );
}
