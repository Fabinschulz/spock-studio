import { describe, expect, it } from 'vitest';

import { navigationFor } from './navigation';
import { trailOf } from './trail';

describe('trailOf', () => {
  it('o início não tem trilha', () => {
    expect(trailOf('/')).toEqual([]);
  });

  it('uma tela do menu mostra a área, que leva à tela inicial dela, e o nome da tela', () => {
    expect(trailOf('/projeto/conhecimento')).toEqual([
      { label: 'Projetos', to: '/projeto' },
      { label: 'Conhecimento' }
    ]);
    expect(trailOf('/gestao/relatorio')).toEqual([{ label: 'Projetos', to: '/projeto' }, { label: 'Relatório' }]);
  });

  it('uma aba mostra o item do menu que a contém e o nome da aba', () => {
    expect(trailOf('/projeto/catalogo')).toEqual([
      { label: 'Projetos', to: '/projeto' },
      { label: 'Regras e assistentes', to: '/projeto/harness' },
      { label: 'Biblioteca de capacidades' }
    ]);
    expect(trailOf('/auditoria')).toEqual([
      { label: 'Projetos', to: '/projeto' },
      { label: 'Histórico do projeto', to: '/linha-do-tempo' },
      { label: 'Auditoria' }
    ]);
    expect(trailOf('/agentes')).toEqual([
      { label: 'Inteligência', to: '/conexoes/modelos' },
      { label: 'Agentes de IA', to: '/agentes' },
      { label: 'Pedir' }
    ]);
    expect(trailOf('/agentes/ide')).toEqual([
      { label: 'Inteligência', to: '/conexoes/modelos' },
      { label: 'Agentes de IA', to: '/agentes' },
      { label: 'Usar na IDE' }
    ]);
  });

  it('Projetos, Qualidade, Inteligência e Conexões são áreas com tela própria', () => {
    expect(trailOf('/execucoes')).toEqual([{ label: 'Projetos', to: '/projeto' }, { label: 'Execuções' }]);
    expect(trailOf('/ciclo')).toEqual([{ label: 'Projetos', to: '/projeto' }, { label: 'Ciclo de engenharia' }]);
    expect(trailOf('/rotinas')).toEqual([{ label: 'Inteligência', to: '/conexoes/modelos' }, { label: 'Rotinas' }]);
    expect(trailOf('/uso-de-modelos')).toEqual([
      { label: 'Inteligência', to: '/conexoes/modelos' },
      { label: 'Uso de modelos' }
    ]);
    expect(trailOf('/para-revisar')).toEqual([
      { label: 'Qualidade', to: '/qualidade/avaliacoes' },
      { label: 'Para revisar' }
    ]);
    expect(trailOf('/seguranca')).toEqual([
      { label: 'Qualidade', to: '/qualidade/avaliacoes' },
      { label: 'Segurança' }
    ]);
    expect(trailOf('/cloud')).toEqual([{ label: 'Conexões', to: '/conexoes' }, { label: 'Nuvem' }]);
    expect(trailOf('/projeto/banco')).toEqual([{ label: 'Projetos', to: '/projeto' }, { label: 'Banco de dados' }]);
    expect(trailOf('/projeto/harness')).toEqual([
      { label: 'Projetos', to: '/projeto' },
      { label: 'Regras e assistentes', to: '/projeto/harness' },
      { label: 'Estado e revisões' }
    ]);
  });

  it('o pedido de engenharia saiu da lista do menu, e a trilha dele segue dizendo a área', () => {
    expect(trailOf('/pedido')).toEqual([{ label: 'Projetos', to: '/projeto' }, { label: 'Pedidos' }]);
  });

  it('o elo da área leva à tela em que ela abre para o perfil de quem usa', () => {
    const management = navigationFor(['management']).shown;
    const engineering = navigationFor(['engineering']).shown;

    expect(trailOf('/gestao/relatorio', management)).toEqual([
      { label: 'Projetos', to: '/portfolio' },
      { label: 'Relatório' }
    ]);
    expect(trailOf('/execucao/run-1', navigationFor(['quality']).shown)[0]).toEqual({
      label: 'Projetos',
      to: '/execucoes'
    });
    expect(trailOf('/para-revisar', engineering)[0]).toEqual({ label: 'Qualidade', to: '/para-revisar' });
    // Uma área fora do perfil, aberta por um link, segue com a tela de partida dela.
    expect(trailOf('/qualidade', management)[0]).toEqual({ label: 'Qualidade', to: '/qualidade/avaliacoes' });
  });

  it('a tarefa do ciclo passa pela visão geral do ciclo', () => {
    expect(trailOf('/ciclo/ABC-123')).toEqual([
      { label: 'Projetos', to: '/projeto' },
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
      { label: 'Projetos', to: '/projeto' },
      { label: 'Execuções', to: '/execucoes' },
      { label: 'Execução' }
    ]);
  });

  it('uma rota que não está no menu fica sem trilha', () => {
    expect(trailOf('/nao-existe')).toEqual([]);
  });
});
