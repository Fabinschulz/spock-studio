# ADR-0003: O frete é calculado no servidor

Status: aceita.

## Contexto

A primeira interface calculava o frete no navegador, com uma cópia da tabela. A cópia envelhecia e o cliente via um valor e pagava outro.

## Decisão

O cálculo mora só em `ShippingCalculator`. A interface pergunta o valor ao servidor e o exibe, sem refazer a conta.

## Consequências

Mudar a tabela de regiões não exige publicar a interface de novo. O preço mostrado e o cobrado vêm da mesma regra.
