import { session } from "../auth/session";

// Cliente HTTP único da interface. Põe o token em todo pedido e, nas cobranças, o cabeçalho Idempotency-Key.
async function request<T>(method: string, path: string, body?: unknown, options: { idempotencyKey?: string } = {}): Promise<T> {
  const headers: Record<string, string> = { "Content-Type": "application/json", Authorization: `Bearer ${session.token()}` };
  if (options.idempotencyKey) headers["Idempotency-Key"] = options.idempotencyKey;
  const response = await fetch(`/api${path}`, { method, headers, body: body ? JSON.stringify(body) : undefined });
  if (response.status === 401) session.expire();
  if (!response.ok) throw new Error(await response.text());
  return response.json() as Promise<T>;
}

export const api = {
  get: <T>(path: string, query?: unknown) => request<T>("GET", `${path}?${new URLSearchParams(query as Record<string, string>)}`),
  post: <T>(path: string, body: unknown, options?: { idempotencyKey?: string }) => request<T>("POST", path, body, options),
};
