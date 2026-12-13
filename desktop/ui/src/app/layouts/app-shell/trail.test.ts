import { describe, expect, it } from 'vitest';

import { trailOf } from './trail';

describe('trailOf', () => {
  it('o início não tem trilha', () => {
    expect(trailOf('/')).toEqual([]);
  });

  it('uma tela do menu mostra a área, que leva à tela inicial dela, e o nome da tela', () => {
    expect(trailOf('/projeto/conhecimento')).toEqual([{ label: 'Projeto', to: '/projeto' }, { label: 'Conhecimento' }]);
    expect(trailOf('/gestao/relatorio')).toEqual([{ label: 'Gestão', to: '/portfolio' }, { label: 'Relatório' }]);
  });

  it('uma aba mostra o item do menu que a contém e o nome da aba', () => {
    expect(trailOf('/projeto/catalogo')).toEqual([
      { label: 'Projeto', to: '/projeto' },
      { label: 'Regras e assistentes', to: '/projeto/harness' },
      { label: 'Biblioteca de capacidades' }
    ]);
    expect(trailOf('/auditoria')).toEqual([
      { label: 'Projeto', to: '/projeto' },
      { label: 'Histórico do projeto', to: '/linha-do-tempo' },
      { label: 'Auditoria' }
    ]);
    expect(trailOf('/agentes')).toEqual([
      { label: 'Conexões', to: '/conexoes' },
      { label: 'Agentes de IA', to: '/agentes' },
      { label: 'Pedir' }
    ]);
    expect(trailOf('/agentes/ide')).toEqual([
      { label: 'Conexões', to: '/conexoes' },
      { label: 'Agentes de IA', to: '/agentes' },
      { label: 'Usar na IDE' }
    ]);
  });

  it('Trabalho e Conexões são áreas com tela própria', () => {
    expect(trailOf('/pedido')).toEqual([{ label: 'Trabalho', to: '/pedido' }, { label: 'Pedidos' }]);
    expect(trailOf('/execucoes')).toEqual([{ label: 'Trabalho', to: '/pedido' }, { label: 'Execuções' }]);
    expect(trailOf('/ciclo')).toEqual([{ label: 'Trabalho', to: '/pedido' }, { label: 'Ciclo de engenharia' }]);
    expect(trailOf('/rotinas')).toEqual([{ label: 'Trabalho', to: '/pedido' }, { label: 'Rotinas' }]);
    expect(trailOf('/para-revisar')).toEqual([{ label: 'Trabalho', to: '/pedido' }, { label: 'Para revisar' }]);
    expect(trailOf('/cloud')).toEqual([{ label: 'Conexões', to: '/conexoes' }, { label: 'Nuvem' }]);
  });

  it('a tarefa do ciclo passa pela visão geral do ciclo', () => {
    expect(trailOf('/ciclo/ABC-123')).toEqual([
      { label: 'Trabalho', to: '/pedido' },
      { label: 'Ciclo de engenharia', to: '/ciclo' },
      { label: 'Tarefa' }
    ]);
  });

  it('as Configurações têm trilha própria, que leva ao Geral', () => {
    expect(trailOf('/configuracoes/notificacoes')).toEqual([
      { label: 'Configurações', to: '/configuracoes/geral' },
      { label: 'Notificações' }
    ]);
    expect(trailOf('/configuracoes/idioma')).toEqual([
      { label: 'Configurações', to: '/configuracoes/geral' },
      { label: 'Idioma' }
    ]);
    expect(trailOf('/configuracoes/diagnostico')).toEqual([
      { label: 'Configurações', to: '/configuracoes/geral' },
      { label: 'Diagnóstico' }
    ]);
  });

  it('a execução passa pela lista de execuções', () => {
    expect(trailOf('/execucao/run-1')).toEqual([
      { label: 'Trabalho', to: '/pedido' },
      { label: 'Execuções', to: '/execucoes' },
      { label: 'Execução' }
    ]);
  });

  it('uma rota que não está no menu fica sem trilha', () => {
    expect(trailOf('/nao-existe')).toEqual([]);
  });
});
