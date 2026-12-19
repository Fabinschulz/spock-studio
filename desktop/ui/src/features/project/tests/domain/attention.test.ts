import profileFixture from '@contracts/fixtures/engineering/profile.json';
import { describe, expect, it } from 'vitest';

import { compatibilitySchema, discoverySchema, type Compatibility, type Discovery } from '@/shared/schema';

import { MAX_ATTENTION, attentionFacts } from '../../domain/attention';
import { discovery as baseDiscovery, item } from '../support/project-engine';

const read = (over: Record<string, unknown> = {}): Discovery => discoverySchema.parse({ ...baseDiscovery, ...over });
const clean = read({ inventory: { ...baseDiscovery.inventory, agents: [item('revisor', true)] } });

const endOfLife = (name: string, version: string | null): Compatibility['modules'][number] => ({
  ...compatibilitySchema.parse(profileFixture.compatibility).modules[0]!,
  name,
  version,
  status: 'end-of-life'
});
const compatibilityWith = (...modules: Compatibility['modules']): Compatibility => ({
  ...compatibilitySchema.parse(profileFixture.compatibility),
  modules
});

const ids = (facts: ReturnType<typeof attentionFacts>) => facts.map((fact) => fact.id);

describe('pontos de atenção', () => {
  it('projeto em ordem e modelo configurado: nada pede atenção', () => {
    expect(attentionFacts({ discovery: clean, compatibility: null, modelConfigured: true })).toEqual([]);
  });

  it('conta as capacidades não gerenciadas, com a origem no inventário', () => {
    const facts = attentionFacts({ discovery: read(), compatibility: null, modelConfigured: true });
    expect(facts).toEqual([
      expect.objectContaining({
        id: 'unmanaged',
        tone: 'warning',
        text: '1 capacidade não é gerenciada pelo Spock.',
        origin: 'Inventário do projeto',
        target: { kind: 'tab', tab: 'capabilities', label: 'Ver capacidades' }
      })
    ]);
  });

  it('Git com mudanças conta as alterações; sem a lista, não inventa o número', () => {
    const changed = (changedPaths: string[]) =>
      attentionFacts({
        discovery: read({
          inventory: clean.inventory,
          git: { isRepository: true, hasUncommittedChanges: true, changedPaths }
        }),
        compatibility: null,
        modelConfigured: true
      });
    expect(changed(['a', 'b'])[0]).toMatchObject({ id: 'git-changes', tone: 'info' });
    expect(changed(['a', 'b'])[0]!.text).toBe('O Git tem 2 alterações ainda não commitadas.');
    expect(changed(['a'])[0]!.text).toBe('O Git tem 1 alteração ainda não commitadas.');
    expect(changed([])[0]!.text).toBe('O Git tem mudanças locais ainda não commitadas.');
  });

  it('especificação inválida é grave e diverge da aplicada pede atenção; as outras não dizem nada', () => {
    const spec = (state: string, problems: string[] = []) =>
      attentionFacts({
        discovery: read({
          inventory: clean.inventory,
          specification: { ...baseDiscovery.specification, state, problems }
        }),
        compatibility: null,
        modelConfigured: true
      });
    expect(spec('invalid', ['campo version ausente'])[0]).toMatchObject({
      id: 'specification-invalid',
      tone: 'danger',
      text: 'A especificação do Spock está inválida: campo version ausente'
    });
    expect(spec('drifted')[0]).toMatchObject({ id: 'specification-drifted', tone: 'warning' });
    expect(spec('installed')).toEqual([]);
    expect(spec('not_installed')).toEqual([]);
  });

  it('versão em fim de suporte lista os nomes e some o excedente em "e mais N"', () => {
    const one = attentionFacts({
      discovery: clean,
      compatibility: compatibilityWith(endOfLife('.NET', 'net6.0')),
      modelConfigured: true
    });
    expect(one[0]).toMatchObject({ id: 'end-of-life', text: 'Uma versão está em fim de suporte: .NET net6.0.' });

    const many = attentionFacts({
      discovery: clean,
      compatibility: compatibilityWith(
        endOfLife('A', '1'),
        endOfLife('B', '2'),
        endOfLife('C', null),
        endOfLife('D', '4'),
        endOfLife('A', '1')
      ),
      modelConfigured: true
    });
    expect(many[0]!.text).toBe('4 versões estão em fim de suporte: A 1, B 2, C e mais 1.');
  });

  it('modelo de IA só é apontado quando a resposta foi "não configurado"', () => {
    const model = (modelConfigured: boolean | null) =>
      attentionFacts({ discovery: clean, compatibility: null, modelConfigured });
    expect(ids(model(false))).toEqual(['model-missing']);
    expect(model(false)[0]!.target).toMatchObject({ kind: 'route', to: '/conexoes/modelos' });
    expect(model(true)).toEqual([]);
    expect(model(null)).toEqual([]);
  });

  it('cada aviso da leitura vira um ponto, com o código como origem', () => {
    const facts = attentionFacts({
      discovery: read({
        inventory: clean.inventory,
        warnings: [{ code: 'mcp-json-invalid', message: 'O .mcp.json não é um JSON válido.', paths: ['.mcp.json'] }]
      }),
      compatibility: null,
      modelConfigured: true
    });
    expect(facts[0]).toMatchObject({
      tone: 'info',
      text: 'O .mcp.json não é um JSON válido.',
      origin: 'Aviso da leitura do projeto (mcp-json-invalid)'
    });
  });

  it('ordena do mais grave ao menos grave, e entre iguais pela ordem de leitura', () => {
    const facts = attentionFacts({
      discovery: read({
        git: { isRepository: true, hasUncommittedChanges: true, changedPaths: ['a'] },
        specification: { ...baseDiscovery.specification, state: 'invalid', problems: [] },
        warnings: [{ code: 'w', message: 'Aviso.', paths: [] }]
      }),
      compatibility: compatibilityWith(endOfLife('.NET', 'net6.0')),
      modelConfigured: false
    });
    expect(ids(facts)).toEqual([
      'specification-invalid',
      'end-of-life',
      'model-missing',
      'unmanaged',
      'git-changes',
      'warning-w-0'
    ]);
    expect(facts.length).toBeGreaterThan(MAX_ATTENTION);
  });
});
