# Loja

Plataforma de vendas online: catálogo, pedidos, frete, pagamento e avisos por e-mail.

- `src/`: API em .NET, um módulo por pasta (Orders, Shipping, Payments, Inventory, Notifications, Auth, Catalog, Coupons, Infra).
- `tests/`: testes da API, espelhando as pastas de `src/`.
- `web/`: interface em React.
- `docs/`: arquitetura, convenções, operação e as decisões (ADRs).

Para rodar localmente: `dotnet run --project src` e `pnpm --dir web dev`. O pagamento usa o gateway de homologação.
