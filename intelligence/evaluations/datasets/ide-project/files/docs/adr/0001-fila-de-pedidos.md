# ADR-0001: Pedidos passam por uma fila de mensagens

Status: substituída pela ADR-0004.

## Contexto

Na primeira versão esperávamos picos de venda e queríamos absorver a criação de pedidos sem derrubar o banco.

## Decisão

Todo pedido seria publicado numa fila de mensagens e gravado por um consumidor assíncrono.

## Consequências

O cliente recebia a confirmação antes de o pedido existir de fato, e o estoque podia ser vendido duas vezes. A ADR-0004 desfez isto.
