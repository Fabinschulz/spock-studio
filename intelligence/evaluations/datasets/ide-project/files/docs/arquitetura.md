# Arquitetura

A API é um monólito modular em .NET: cada pasta de `src/` é um módulo com fronteira clara.

## Módulos e quem fala com quem

- **Orders** orquestra a criação do pedido: chama Inventory para reservar o estoque, Shipping para o frete e Notifications para o e-mail.
- **Payments** cobra um pedido já criado e fala com o gateway de pagamento externo; só ele conhece o gateway.
- **Inventory** é a única fronteira com o sistema de armazém.
- **Shipping** calcula o frete a partir de uma tabela por região do CEP.
- **Coupons** calcula descontos e depende de Shipping apenas para o cupom de frete grátis.
- **Auth** valida o token de cada requisição antes de qualquer módulo ser chamado.
- **Infra** guarda o que é comum: `DomainException` e `LogRedactor`.

## Regras de dependência

Orders pode depender de Inventory, Shipping e Notifications. Nenhum módulo depende de Orders, exceto Payments (que lê o pedido
para saber o valor). Notifications e Infra não dependem de nenhum outro módulo de negócio.

## Dados

Os pedidos ficam em banco relacional. O estoque é do armazém: o que a loja guarda é só a reserva de 15 minutos.
