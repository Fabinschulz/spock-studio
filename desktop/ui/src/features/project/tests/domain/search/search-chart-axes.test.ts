import { describe, expect, it } from 'vitest';

import {
  axisCount,
  axisScore,
  CHANNEL_COLOR,
  dayAxis,
  markFor,
  shortDay,
  unitOrEmpty
} from '../../../domain/search/search-chart-axes';
import { CHART_COLOR } from '../../../domain/search/search-charts';

describe('formatadores dos eixos', () => {
  it('a nota no eixo leva as casas que o passo pede, até quatro, e vazio sem valor', () => {
    expect(axisScore(null)).toBe('');
    expect(axisScore(0.5)).toBe('0,5');
    expect(axisScore(0.0163934426)).toBe('0,0164');
  });

  it('a contagem no eixo usa o separador de milhar do pt-BR, e vazio sem valor', () => {
    expect(axisCount(null)).toBe('');
    expect(axisCount(1234)).toBe('1.234');
  });

  it('a medida de 0 a 1 tem três casas, e a que a medição não trouxe diz "Sem medida"', () => {
    expect(unitOrEmpty(null)).toBe('Sem medida');
    expect(unitOrEmpty(2 / 3)).toBe('0,667');
  });
});

describe('eixo de dias', () => {
  it('o dia curto é dia e mês, sem o ano', () => {
    expect(shortDay('2026-12-07')).toBe('07/12');
  });

  it('as marcas usam o dia curto; a dica e o anúncio do teclado, o completo', () => {
    const axis = dayAxis(['2026-12-06', '2026-12-07']);

    expect(axis.scaleType).toBe('point');
    expect(axis.data).toEqual(['2026-12-06', '2026-12-07']);
    expect(axis.valueFormatter('2026-12-07', { location: 'tick' })).toBe('07/12');
    expect(axis.valueFormatter('2026-12-07', { location: 'tooltip' })).toBe('07/12/2026');
  });

  it('o eixo guarda uma cópia dos dias, não a lista de quem chamou', () => {
    const days = ['2026-12-06'];

    expect(dayAxis(days).data).not.toBe(days);
  });
});

describe('marca dos pontos', () => {
  it('com poucos pontos, todos têm marca', () => {
    expect(markFor([1, null, 3], true)({ index: 0 })).toBe(true);
    expect(markFor([1, 2, 3], true)({ index: 1 })).toBe(true);
  });

  it('com muitos, só o ponto isolado entre dias sem valor tem marca', () => {
    const data = [1, 2, null, 4, null, 6, 7];
    const mark = markFor(data, false);

    expect(mark({ index: 1 })).toBe(false);
    expect(mark({ index: 3 })).toBe(true);
    expect(mark({ index: 0 })).toBe(false);
    expect(mark({ index: 6 })).toBe(false);
  });

  it('as pontas da série contam o que está fora como sem valor', () => {
    expect(markFor([5, null], false)({ index: 0 })).toBe(true);
    expect(markFor([null, 5], false)({ index: 1 })).toBe(true);
    expect(markFor([5], false)({ index: 0 })).toBe(true);
  });
});

describe('cor dos canais', () => {
  it('lexical e símbolos têm as cores do gráfico; o que não se separa fica neutro', () => {
    expect(CHANNEL_COLOR.lexical).toBe(CHART_COLOR.lexical);
    expect(CHANNEL_COLOR.symbol).toBe(CHART_COLOR.symbol);
    expect(CHANNEL_COLOR.map).toBe(CHART_COLOR.map);
    expect(CHANNEL_COLOR.both).toBe(CHART_COLOR.neutral);
    expect(CHANNEL_COLOR.unknown).toBe(CHART_COLOR.neutral);
  });
});
