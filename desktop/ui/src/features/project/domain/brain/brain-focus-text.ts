import type { ContextFocus } from '@/shared/schema';

import { count } from '../knowledge-text';

const grouped = (value: number) => value.toLocaleString('pt-BR');

export const focusSizeText = (focus: ContextFocus): string =>
  `Texto de ${grouped(focus.characters)} caracteres (teto de ${grouped(focus.maxCharacters)}), cerca de ${grouped(focus.tokens)} tokens.`;

export const focusCutText = (omitted: number): string =>
  `${count(omitted, 'arquivo ligado ao foco não coube', 'arquivos ligados ao foco não couberam')} no texto.`;

export const blindSpotsTitle = (amount: number): string => `O que o mapa não vê (${count(amount, 'ponto', 'pontos')})`;
