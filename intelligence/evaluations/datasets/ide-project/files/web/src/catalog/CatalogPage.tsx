import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { api } from "../api/client";

// Lista de produtos com busca por nome e paginação de 20 em 20.
export function CatalogPage() {
  const [text, setText] = useState("");
  const [page, setPage] = useState(1);
  const products = useQuery({ queryKey: ["catalog", text, page], queryFn: () => api.get<Product[]>("/catalog", { text, page }) });

  return (
    <section>
      <input value={text} onChange={(event) => setText(event.target.value)} placeholder="Buscar produto" />
      <ul>{products.data?.map((product) => <li key={product.sku}>{product.name} · {product.price}</li>)}</ul>
      <button onClick={() => setPage(page + 1)}>Próxima página</button>
    </section>
  );
}
