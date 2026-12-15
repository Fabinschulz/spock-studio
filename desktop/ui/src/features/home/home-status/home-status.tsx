import { Drawer } from '@mariliz/ui-kit';
import { useState, type ReactNode } from 'react';

import styles from './home-status.module.scss';
import type { HomeWorkspaceFacts } from '../home-header';

export type HomeStatusTone = 'ok' | 'warn' | 'muted';

/**
 * Um rótulo só para a pergunta "está tudo pronto?". Só diz "conectado" com o que o motor confirmou; enquanto algo ainda
 * está sendo conferido, diz isso, em vez de supor.
 */
export function homeStatusOf(
  facts: HomeWorkspaceFacts,
  projectOpen: boolean,
  connectionsAttention: number
): { label: string; tone: HomeStatusTone } {
  if (!projectOpen) return { label: 'Sem projeto', tone: 'muted' };
  const modelKnown = facts.model !== null || facts.agent !== null;
  if (facts.harness === null || !modelKnown || facts.connections === null) {
    return { label: 'Conferindo', tone: 'muted' };
  }
  const ready = facts.harness && Boolean(facts.model || facts.agent) && facts.connections && connectionsAttention === 0;
  return ready ? { label: 'Projeto conectado', tone: 'ok' } : { label: 'Falta configurar', tone: 'warn' };
}

interface HomeStatusProps {
  facts: HomeWorkspaceFacts;
  projectOpen: boolean;
  connectionsAttention: number;
  /** O detalhe que abre sob pedido: a faixa de situação e o guia de primeiros passos. */
  children: ReactNode;
}

/** O estado do projeto como uma pílula discreta; o detalhe fica num painel lateral, só quando a pessoa pede. */
export function HomeStatus({ facts, projectOpen, connectionsAttention, children }: HomeStatusProps) {
  const [open, setOpen] = useState(false);
  const status = homeStatusOf(facts, projectOpen, connectionsAttention);

  return (
    <>
      <button
        type="button"
        className={styles.pill}
        data-tone={status.tone}
        aria-haspopup="dialog"
        onClick={() => setOpen(true)}
      >
        <span className={styles.dot} aria-hidden="true" />
        {status.label}
      </button>
      <Drawer
        anchor="right"
        open={open}
        onClose={() => setOpen(false)}
        title="Situação do projeto"
        description="Nada muda no seu projeto sem a sua aprovação."
        closeLabel="Fechar a situação do projeto"
      >
        {children}
      </Drawer>
    </>
  );
}
