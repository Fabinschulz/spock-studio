import { describe, expect, it } from 'vitest';

import { fieldProblem, guideFor, normalizeJiraSite } from '../../domain/connector-guide';

describe('guia de conexão', () => {
  it('cada ferramenta tem passos, link direto de https e a nota do que o Spock faz com a credencial', () => {
    for (const provider of ['github', 'jira']) {
      const guide = guideFor(provider);
      expect(guide?.steps.length).toBeGreaterThanOrEqual(4);
      expect(guide?.link.url).toMatch(/^https:\/\//);
      expect(guide?.afterNote).toMatch(/só lê/);
    }
    expect(guideFor('desconhecida')).toBeUndefined();
  });

  it('o Jira tem um guia próprio para o token com escopos, e as outras ferramentas seguem no guia único', () => {
    const scoped = guideFor('jira', true);
    expect(scoped?.title).toMatch(/com escopos/);
    expect(scoped?.steps.join(' ')).toMatch(/read:jira-work.*read:jira-user/);
    expect(scoped?.afterNote).toMatch(/90 dias/);
    expect(scoped?.link.url).toMatch(/^https:\/\//);
    expect(guideFor('jira')?.title).toBe('Como criar o token do Jira');
    expect(guideFor('github', true)).toBe(guideFor('github'));
  });

  it('o endereço do Jira vira só o endereço do site', () => {
    expect(normalizeJiraSite('  Portal-Easymart.atlassian.net/jira/projects ')).toBe(
      'https://portal-easymart.atlassian.net'
    );
    expect(normalizeJiraSite('https://acme.atlassian.net/')).toBe('https://acme.atlassian.net');
    expect(normalizeJiraSite('')).toBe('');
  });

  it('diz o que corrigir em cada campo e deixa passar o que está certo', () => {
    expect(fieldProblem('jira', 'site', 'https://sistema.exemplo.com')).toMatch(/endereço do seu Jira/);
    expect(fieldProblem('jira', 'site', 'acme.atlassian.net')).toBeNull();
    expect(fieldProblem('jira', 'email', 'sem-arroba')).toMatch(/e-mail completo/);
    expect(fieldProblem('jira', 'email', 'ana@empresa.com.br')).toBeNull();
    expect(fieldProblem('github', 'token', 'https://github.com/settings')).toMatch(/endereço, não um token/);
    expect(fieldProblem('github', 'token', 'abc')).toMatch(/incompleto/);
    expect(fieldProblem('github', 'token', 'github_pat_11ABCDEFG0123456789')).toBeNull();
    expect(fieldProblem('github', 'token', '')).toBeNull();
  });
});
