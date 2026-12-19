import type { Connection, Connector } from '@/shared/schema';
import { describe, expect, it } from 'vitest';

import { splitResource, summarizeConnections, viewCatalog } from '../../domain/catalog-view';

const connector = (provider: string, name: string) => ({ provider, name }) as Connector;
const connection = (id: string, provider: string, status: Connection['status'], name = id) =>
  ({ id, provider, status, name, account: `conta-${id}` }) as Connection;

const connectors = [connector('github', 'GitHub'), connector('jira', 'Jira Cloud')];

describe('viewCatalog', () => {
  it('um serviço conectado sai dos disponíveis e volta quando perde a credencial', () => {
    expect(viewCatalog(connectors, [connection('a', 'github', 'connected')], '', 'todas').available).toEqual([
      connectors[1]
    ]);
    expect(viewCatalog(connectors, [connection('a', 'github', 'disconnected')], '', 'todas').available).toHaveLength(2);
    expect(viewCatalog(connectors, [connection('a', 'github', 'error')], '', 'todas').available).toEqual([
      connectors[1]
    ]);
  });

  it('cada filtro mostra só o que diz, e os números não mudam com ele', () => {
    const all = [connection('a', 'github', 'connected'), connection('b', 'jira', 'error')];
    const conectadas = viewCatalog(connectors, all, '', 'conectadas');
    expect(conectadas.connected).toHaveLength(2);
    expect(conectadas.available).toHaveLength(0);

    const disponiveis = viewCatalog(connectors, [all[0]!], '', 'disponiveis');
    expect(disponiveis.connected).toHaveLength(0);
    expect(disponiveis.available).toEqual([connectors[1]]);

    const atencao = viewCatalog(connectors, all, '', 'atencao');
    expect(atencao.connected.map((entry) => entry.id)).toEqual(['b']);
    expect(atencao.available).toHaveLength(0);
    expect(atencao.counts).toEqual({ todas: 2, conectadas: 2, disponiveis: 0, atencao: 1 });
  });

  it('a busca olha o nome da conexão, a conta e o nome do serviço, sem ligar para maiúsculas', () => {
    const all = [connection('a', 'github', 'connected', 'Equipe A'), connection('b', 'jira', 'connected', 'Equipe B')];
    expect(viewCatalog(connectors, all, 'equipe a', 'todas').connected.map((entry) => entry.id)).toEqual(['a']);
    expect(viewCatalog(connectors, all, 'CONTA-B', 'todas').connected.map((entry) => entry.id)).toEqual(['b']);
    expect(viewCatalog(connectors, all, 'jira', 'todas').connected.map((entry) => entry.id)).toEqual(['b']);
    expect(viewCatalog(connectors, [], 'jira', 'todas').available).toEqual([connectors[1]]);
  });
});

describe('viewCatalog · categoria', () => {
  it('filtra conexões e serviços pela categoria, sem mexer nos números dos filtros', () => {
    const all = [connection('a', 'github', 'connected')];
    const code = viewCatalog(connectors, all, '', 'todas', 'Código e revisão');
    expect(code.connected.map((entry) => entry.id)).toEqual(['a']);
    expect(code.available).toEqual([]);

    const tasks = viewCatalog(connectors, all, '', 'todas', 'Gestão de tarefas');
    expect(tasks.connected).toEqual([]);
    expect(tasks.available).toEqual([connectors[1]]);
    expect(tasks.counts).toEqual(code.counts);
  });

  it('um provedor que a tela não conhece cai em «Outros»', () => {
    const unknown = [connector('gitlab', 'GitLab')];
    expect(viewCatalog(unknown, [], '', 'todas', 'Outros').available).toEqual(unknown);
    expect(viewCatalog(unknown, [], '', 'todas', 'Código e revisão').available).toEqual([]);
  });
});

describe('summarizeConnections', () => {
  it('separa o que falhou, o que perdeu a credencial e o que está pronto mas ninguém lê', () => {
    const withProjects = (entry: Connection, projects: number) => ({ ...entry, projects }) as Connection;
    const summary = summarizeConnections([
      withProjects(connection('a', 'github', 'connected'), 2),
      withProjects(connection('b', 'github', 'connected'), 0),
      withProjects(connection('c', 'jira', 'error'), 1),
      withProjects(connection('d', 'jira', 'disconnected'), 0)
    ]);
    expect(summary).toEqual({ active: 2, failing: 1, withoutCredential: 1, withoutLink: 1 });
  });
});

describe('splitResource', () => {
  it('separa o dono do nome do repositório', () => {
    expect(splitResource('acme/app')).toEqual({ owner: 'acme', name: 'app' });
    expect(splitResource('app')).toEqual({ owner: null, name: 'app' });
    expect(splitResource('/app')).toEqual({ owner: null, name: '/app' });
  });
});
