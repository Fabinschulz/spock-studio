import scanFixture from '@contracts/fixtures/security/scan.json';
import { describe, expect, it } from 'vitest';

import { securityReportSchema } from '@/shared/schema';

import {
  DEFAULT_VIEW,
  directoriesOf,
  directoryOf,
  facetCounts,
  filterFindings,
  groupFindings,
  hasFilters,
  locationOf,
  readView,
  sortFindings,
  summarize,
  writeView
} from '../../domain/finding-view';

const { findings } = securityReportSchema.parse(scanFixture);

describe('achados de segurança', () => {
  it('resume total, gravidade, arquivos e quem resolve', () => {
    expect(summarize(findings)).toEqual({ total: 7, high: 4, medium: 3, files: 5, fixable: 4, manual: 3 });
  });

  it('localiza por arquivo e linha, e a pasta é a de primeiro nível', () => {
    expect(locationOf(findings.find((finding) => finding.line === 2)!)).toBe('src/config.ts:2');
    expect(locationOf(findings.find((finding) => finding.path === '.env')!)).toBe('.env');
    expect(directoryOf('src/deep/config.ts')).toBe('src');
    expect(directoryOf('src\\config.ts')).toBe('src');
    expect(directoryOf('.env')).toBe('.');
    expect(directoriesOf(findings)).toEqual(['.', '.claude', '.codex', 'certs', 'src']);
  });

  it('filtra por busca, gravidade, categoria, quem resolve e pasta, juntos', () => {
    const view = { ...DEFAULT_VIEW, severity: 'high', owner: 'you' } as const;
    expect(filterFindings(findings, view).map((finding) => finding.rule)).toEqual([
      'codex-full-access',
      'github-token'
    ]);
    expect(filterFindings(findings, { ...DEFAULT_VIEW, query: 'GITIGNORE' })).toHaveLength(2);
    expect(filterFindings(findings, { ...DEFAULT_VIEW, query: 'senha' })).toHaveLength(0);
    expect(filterFindings(findings, { ...DEFAULT_VIEW, query: 'codex' })).toHaveLength(2);
    expect(filterFindings(findings, { ...DEFAULT_VIEW, kind: 'unprotected-file', directory: 'certs' })).toHaveLength(1);
  });

  it('cada opção conta o que mostraria, com os outros filtros valendo', () => {
    const counts = facetCounts(findings, { ...DEFAULT_VIEW, severity: 'high', owner: 'spock' }, 'severity');
    expect(Object.fromEntries(counts)).toEqual({ high: 2, medium: 2 });
  });

  it('ordena por gravidade e, no empate, por arquivo', () => {
    expect(sortFindings(findings, 'severity').map(locationOf)).toEqual([
      '.claude/settings.json',
      '.codex/config.toml',
      '.env',
      'src/config.ts:2',
      '.claude/settings.json',
      '.codex/config.toml',
      'certs/ca.pem'
    ]);
    expect(sortFindings(findings, 'path')[0]?.severity).toBe('high');
  });

  it('agrupa por regra e diz a orientação uma vez só', () => {
    const groups = groupFindings(sortFindings(findings, 'severity'), 'rule');
    const unprotected = groups.find((group) => group.key === 'unprotected-file')!;
    expect(groups[0]).toBe(unprotected);
    expect(unprotected.findings.map((finding) => finding.path)).toEqual(['.env', 'certs/ca.pem']);
    expect(unprotected.severity).toBe('high');
    expect(unprotected.advice).toMatch(/acrescenta o caminho ao \.gitignore/);
    expect(groups).toHaveLength(6);
  });

  it('agrupa por gravidade, por arquivo ou não agrupa', () => {
    expect(groupFindings(findings, 'severity').map((group) => group.title)).toEqual(['Grave', 'Atenção']);
    expect(groupFindings(findings, 'path').find((group) => group.key === '.claude/settings.json')!.advice).toBeNull();
    expect(groupFindings(findings, 'none')).toHaveLength(1);
    expect(groupFindings([], 'rule')).toEqual([]);
  });

  it('a URL guarda só o que difere do padrão e volta igual', () => {
    const view = { ...DEFAULT_VIEW, query: 'env', severity: 'high', group: 'path', selected: 'abc' } as const;
    const params = writeView(view);
    expect(params.toString()).toBe('busca=env&gravidade=high&agrupar=path&achado=abc');
    expect(readView(params)).toEqual(view);
    expect(writeView(DEFAULT_VIEW).toString()).toBe('');
  });

  it('valores estranhos na URL voltam ao padrão', () => {
    expect(readView(new URLSearchParams('gravidade=low&ordem=data&densidade=x'))).toEqual(DEFAULT_VIEW);
    expect(hasFilters(DEFAULT_VIEW)).toBe(false);
    const sorted = { ...DEFAULT_VIEW, sort: 'path' as const };
    expect(hasFilters(sorted)).toBe(false);
    expect(hasFilters({ ...DEFAULT_VIEW, directory: 'src' })).toBe(true);
  });
});
