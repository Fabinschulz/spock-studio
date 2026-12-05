# ADR-0004: O pedido é gravado de forma síncrona

Status: aceita. Substitui a ADR-0001.

## Contexto

A fila de mensagens da ADR-0001 confirmava pedidos que ainda não existiam e permitia vender o mesmo estoque duas vezes.

## Decisão

`OrderService.Create` reserva o estoque, calcula o frete e grava o pedido na mesma requisição. A fila ficou só para os e-mails.

## Consequências

O cliente só vê a confirmação depois que o pedido está gravado. O pico de venda é absorvido por mais instâncias da API, não por fila.
