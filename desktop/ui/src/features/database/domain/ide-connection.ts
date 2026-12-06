import type { DatabaseIde, DatabaseView, IdeLinkState } from '@/shared/schema';

import { notReady } from './database-readiness';

export type LinkTone = 'success' | 'warning' | 'neutral';

export interface IdeFileRow {
  id: string;
  title: string;
  path: string;
  state: IdeLinkState;
  label: string;
  tone: LinkTone;
  /** O que fazer ou o que acontece, dito pelo estado que o motor informou. Nulo quando está tudo em dia. */
  hint: string | null;
}

export interface IdeDatabaseRow {
  id: string;
  engine: string;
  reaches: boolean;
  /** Por que o banco fica de fora da IDE nesta máquina; nulo quando chega. */
  reason: string | null;
}

const IDE_NAMES: Record<string, string> = { 'claude-code': 'Claude Code', cursor: 'Cursor', codex: 'Codex' };

export const ideName = (environment: string) => IDE_NAMES[environment] ?? environment;

const STATE_LABELS: Record<IdeLinkState, { label: string; tone: LinkTone }> = {
  inSync: { label: 'Em dia', tone: 'success' },
  absent: { label: 'Ainda não gravado', tone: 'warning' },
  differs: { label: 'Diferente do esperado', tone: 'warning' },
  unreadable: { label: 'Não deu para ler', tone: 'warning' }
};

function configHint(state: IdeLinkState): string | null {
  switch (state) {
    case 'inSync':
      return null;
    case 'absent':
      return 'O plano do Harness ainda não gravou este arquivo.';
    case 'differs':
      return 'O Spock não o usa: o comando spock db cria uma cópia temporária só para este computador. Planeje de novo para regravá-lo.';
    case 'unreadable':
      return 'O arquivo não pôde ser lido: confira se ele está acessível.';
  }
}

function keyHint(state: IdeLinkState, path: string): string | null {
  switch (state) {
    case 'inSync':
      return null;
    case 'absent':
      return `O plano do Harness ainda não gravou a chave spock-db em ${path}.`;
    case 'differs':
      return `O trecho spock-db de ${path} difere do que o Spock grava. Planeje de novo para regravá-lo.`;
    case 'unreadable':
      return `Não deu para ler ${path}: o formato não se edita com segurança ou o arquivo está bloqueado. Corrija à mão.`;
  }
}

/** Os arquivos que ligam o banco à IDE, na ordem: o do DBHub e depois a chave de cada IDE. */
export function ideFileRows(ide: DatabaseIde): IdeFileRow[] {
  const config: IdeFileRow = {
    id: 'config',
    title: 'Configuração do DBHub',
    path: ide.configPath,
    state: ide.config,
    ...STATE_LABELS[ide.config],
    hint: configHint(ide.config)
  };
  const keys = ide.entries.map((entry): IdeFileRow => ({
    id: entry.environment,
    title: `${ideName(entry.environment)} · chave spock-db`,
    path: entry.path,
    state: entry.state,
    ...STATE_LABELS[entry.state],
    hint: keyHint(entry.state, entry.path)
  }));
  return [config, ...keys];
}

/** Falta gravar ou regravar alguma coisa: o caminho é o plano do Harness, que mostra o diff antes. */
export const needsHarnessPlan = (ide: DatabaseIde) =>
  ide.config !== 'inSync' || ide.entries.length === 0 || ide.entries.some((entry) => entry.state !== 'inSync');

/** Só os bancos declarados chegam à IDE; cada um com o motivo de ficar de fora nesta máquina, se ficar. */
export function ideDatabaseRows(databases: readonly DatabaseView[]): IdeDatabaseRow[] {
  return databases
    .filter((database) => database.declared)
    .map((database) => {
      const pending = notReady(database);
      return { id: database.id, engine: database.engine, reaches: pending === null, reason: pending?.reason ?? null };
    });
}
