import { z } from 'zod';

/**
 * O texto que abre uma pergunta sobre uma região do mapa (`context.focus`): o motor o monta com o que a região usa, quem depende dela (até dois
 * saltos, com força e rota), os testes a rodar e o que o mapa não vê. Leva caminhos e contagens, nunca conteúdo de arquivo. O tamanho vem na
 * resposta e nunca passa de `maxCharacters`; `omitted` são os arquivos ligados ao foco que não couberam. Sem `state` igual a `read` não há texto:
 * a tela não monta um por conta própria. `complete`
 * falso diz que parte do mapa não respondeu e o texto saiu sem ela.
 */
export const contextFocusSchema = z
  .object({
    projectId: z.string(),
    state: z.enum(['read', 'unavailable', 'notIndexed']),
    text: z.string().nullable(),
    characters: z.number().int(),
    maxCharacters: z.number().int(),
    tokens: z.number().int(),
    omitted: z.number().int(),
    complete: z.boolean(),
    blindSpots: z.array(z.string()),
    limitations: z.array(z.string())
  })
  .refine((focus) => focus.state !== 'read' || (focus.text !== null && focus.text.length <= focus.maxCharacters), {
    message: 'Uma leitura traz o texto, dentro do teto que ela declara.'
  });

export type ContextFocus = z.infer<typeof contextFocusSchema>;
