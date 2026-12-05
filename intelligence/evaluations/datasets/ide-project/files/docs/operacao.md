# Operação

## Pagamento fora do ar

Se o gateway de pagamento falhar duas vezes seguidas, o circuito abre por 30 segundos e a API responde 503 nas cobranças.
Confira o painel do gateway antes de reiniciar qualquer coisa. Pedidos abertos não são perdidos: a reserva de estoque dura 15 minutos.

## Estoque preso

Reserva sem pagamento expira sozinha em 15 minutos. Se o armazém não liberar, rode a liberação manual por SKU
(`DELETE stock/{sku}/hold`) e avise o time de armazém.

## Atualizar a tabela de frete

A tabela por região está em `ShippingTable`. A operação revisa os valores a cada trimestre; toda mudança entra no CHANGELOG e passa
pelos testes de `ShippingCalculatorTests`.

## Alertas

Erro 5xx acima de 1% em 5 minutos acorda quem está de plantão. Latência do endpoint de pagamento acima de 4 segundos gera aviso.
