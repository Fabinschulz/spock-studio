import { describe, expect, it } from 'vitest';

import type { ArchitectureFinding } from '@/shared/schema';

import { affectedFiles, matchesFinding, rulesOf, ruleLabel, viewFinding } from './architecture-findings';

const finding = (code: string, title: string, evidence: ArchitectureFinding['evidence'] = []): ArchitectureFinding => ({
  code,
  severity: 'warning',
  title,
  evidence
});

describe('achados da análise do Spock', () => {
  it('lê origem e destino de cada título no formato que o motor escreve', () => {
    expect(
      viewFinding(
        finding('dependency-direction', 'Svc.Application (aplicação) depende de Svc.Infrastructure (infraestrutura)')
      ).flow
    ).toEqual({
      from: { name: 'Svc.Application', kind: 'aplicação' },
      relation: 'depende de',
      to: { name: 'Svc.Infrastructure', kind: 'infraestrutura' }
    });
    expect(viewFinding(finding('framework-in-domain', 'Svc.Domain (domínio) usa EF Core, Dapper')).flow).toEqual({
      from: { name: 'Svc.Domain', kind: 'domínio' },
      relation: 'usa',
      to: { name: 'EF Core, Dapper' }
    });
    expect(
      viewFinding(
        finding('feature-cross-import', 'A feature vagas importa o interior da feature candidaturas (3 imports)')
      ).flow
    ).toEqual({
      from: { name: 'vagas', kind: 'feature' },
      relation: 'importa o interior de',
      to: { name: 'candidaturas', kind: 'feature' }
    });
    expect(viewFinding(finding('shared-imports-feature', 'shared importa a feature vagas (1 import)')).flow).toEqual({
      from: { name: 'shared' },
      relation: 'importa',
      to: { name: 'vagas', kind: 'feature' }
    });
  });

  it('título em outro formato não vira origem e destino inventados', () => {
    expect(viewFinding(finding('dependency-direction', 'Outra frase qualquer')).flow).toBeNull();
    expect(viewFinding(finding('large-file', 'src/a.ts tem 900 linhas')).flow).toBeNull();
  });

  it('o total de imports é o do título; a evidência pode trazer só os primeiros', () => {
    const view = viewFinding(
      finding('feature-cross-import', 'A feature a importa o interior da feature b (12 imports)', [
        { path: 'src/features/a/x.ts', detail: 'import @/features/b/detail/card' },
        { path: 'src/features/a/x.ts', detail: 'import @/features/b/detail/list' },
        { path: 'src/features/a/y.ts', detail: 'import @/features/b/detail/card' }
      ])
    );

    expect(view.imports).toBe(12);
    expect(view.files).toEqual([
      { path: 'src/features/a/x.ts', details: ['import @/features/b/detail/card', 'import @/features/b/detail/list'] },
      { path: 'src/features/a/y.ts', details: ['import @/features/b/detail/card'] }
    ]);
    expect(viewFinding(finding('dependency-direction', 'x')).imports).toBeNull();
  });

  it('a busca olha título, regra, código, caminho e detalhe', () => {
    const view = viewFinding(
      finding('dependency-direction', 'Svc.Application (aplicação) depende de Svc.Infrastructure (infraestrutura)', [
        {
          path: 'Svc.Application/Svc.Application.csproj',
          detail: 'ProjectReference=Svc.Infrastructure/Svc.Infrastructure.csproj'
        }
      ])
    );

    for (const query of ['', 'svc.application', 'direção de dependência', 'dependency-direction', 'projectreference'])
      expect(matchesFinding(view, query)).toBe(true);
    expect(matchesFinding(view, 'vagas')).toBe(false);
  });

  it('as regras contam os achados, os arquivos afetados não se repetem, e código novo aparece com o próprio nome', () => {
    const findings = [
      finding('dependency-direction', 'a', [{ path: 'A.csproj', detail: null }]),
      finding('dependency-direction', 'b', [
        { path: 'A.csproj', detail: null },
        { path: 'B.csproj', detail: null }
      ]),
      finding('regra-nova', 'c')
    ];

    expect(rulesOf(findings)).toEqual([
      { code: 'dependency-direction', label: 'Direção de dependência', count: 2 },
      { code: 'regra-nova', label: 'regra-nova', count: 1 }
    ]);
    expect(affectedFiles(findings)).toBe(2);
    expect(ruleLabel('large-file')).toBe('Arquivo grande');
  });
});
