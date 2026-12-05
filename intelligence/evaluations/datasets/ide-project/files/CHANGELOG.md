# Histórico de versões

## 1.2.0

- Frete grátis por região: cada região tem o seu valor mínimo (ver a tabela em `ShippingTable`).
- A cobrança repete no máximo 2 vezes e só em erro de rede; o circuito abre por 30 segundos depois de 2 falhas seguidas.
- O log mascara CPF, e-mail e cartão.

## 1.1.0

- Chave de idempotência obrigatória em todo pagamento (ADR-0002).
- Reserva de estoque de 15 minutos ao criar o pedido.
- Cupons não acumulam.

## 1.0.0

- Primeira versão: catálogo, pedido, frete fixo, pagamento e e-mail de confirmação.
- Os pedidos passavam por uma fila de mensagens (ADR-0001, substituída depois pela ADR-0004).
