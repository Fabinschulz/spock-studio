import { useQuery } from "@tanstack/react-query";
import { api } from "../api/client";

// Pergunta o frete ao servidor sempre que o CEP ou o carrinho mudam. Não calcula nada no navegador (ADR-0003).
export function useShipping(postalCode: string, cart: Cart) {
  return useQuery({
    queryKey: ["shipping", postalCode, cart.lines],
    enabled: postalCode.length >= 8,
    queryFn: () => api.get<{ value: number }>("/shipping/quote", { postalCode, lines: cart.lines }),
  });
}
