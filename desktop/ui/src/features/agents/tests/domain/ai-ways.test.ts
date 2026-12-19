import { describe, expect, it } from 'vitest';

import type { AiTool } from '@/shared/schema';

import { hasAiWay, usableAgents } from '../../domain/ai-ways';

const tool = (id: string, installed: boolean, harnessSupport: boolean): AiTool => ({
  id,
  name: id,
  binary: id,
  installed,
  version: null,
  harnessSupport
});

const claude = tool('claude', true, true);
const missing = tool('cursor', false, true);
const unsupported = tool('gemini', true, false);

describe('usableAgents', () => {
  it('só conta o que está instalado e que o Spock consegue ligar ao projeto', () => {
    expect(usableAgents([claude, missing, unsupported])).toEqual([claude]);
  });

  it('segue sem resposta enquanto o motor não disse nada', () => {
    expect(usableAgents(null)).toBeNull();
  });
});

describe('hasAiWay', () => {
  it('basta a chave', () => {
    expect(hasAiWay(true, [])).toBe(true);
    expect(hasAiWay(true, null)).toBe(true);
  });

  it('basta um agente instalado, sem chave', () => {
    expect(hasAiWay(false, [claude])).toBe(true);
    expect(hasAiWay(null, [claude])).toBe(true);
  });

  it('só afirma que falta quando o motor respondeu nas duas vias', () => {
    expect(hasAiWay(false, [])).toBe(false);
    expect(hasAiWay(false, null)).toBeNull();
    expect(hasAiWay(null, [])).toBeNull();
    expect(hasAiWay(null, null)).toBeNull();
  });
});
