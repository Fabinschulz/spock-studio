import { z } from 'zod';

/** `progress.cancel`: falso quando o pedido já tinha terminado (ou não era deste canal), e então não há o que parar. */
export const progressCancelResultSchema = z.object({ cancelled: z.boolean() });

export type ProgressCancelResult = z.infer<typeof progressCancelResultSchema>;
