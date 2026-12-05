import { useState } from "react";
import { api } from "../api/client";
import { useShipping } from "./useShipping";

// Página de fechamento da compra: endereço, frete, pagamento. O valor do frete vem pronto do servidor; esta tela só o mostra.
export function CheckoutPage({ cart }: { cart: Cart }) {
  const [postalCode, setPostalCode] = useState("");
  const freight = useShipping(postalCode, cart);
  const [paying, setPaying] = useState(false);

  async function pay(cardToken: string) {
    setPaying(true);
    try {
      await api.post("/payments", { orderId: cart.orderId, cardToken }, { idempotencyKey: cart.orderId });
    } finally {
      setPaying(false);
    }
  }

  return (
    <form>
      <input value={postalCode} onChange={(event) => setPostalCode(event.target.value)} placeholder="CEP" />
      <p>Frete: {freight.data?.value ?? "informe o CEP"}</p>
      <button disabled={paying} onClick={() => pay("tok")}>Pagar</button>
    </form>
  );
}
