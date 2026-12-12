import type { LiveFrame } from '@/shared/schema';

/** Quantos quadros a tela guarda: o motor guarda 12, e a tela soma os que chegam enquanto está aberta. Só a memória. */
export const MAX_HELD_FRAMES = 40;

/** Junta os quadros que chegaram, na ordem de `seq` e sem repetir, e solta os mais antigos acima do teto. */
export function appendFrames(held: readonly LiveFrame[], incoming: readonly LiveFrame[]): LiveFrame[] {
  const known = new Set(held.map((frame) => frame.seq));
  const merged = [...held, ...incoming.filter((frame) => !known.has(frame.seq))].sort((a, b) => a.seq - b.seq);
  return merged.length > MAX_HELD_FRAMES ? merged.slice(merged.length - MAX_HELD_FRAMES) : merged;
}
