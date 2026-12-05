# ADR-0002: Chave de idempotência em todo pagamento

Status: aceita.

## Contexto

Clientes com rede ruim tocavam em "Pagar" duas vezes e eram cobrados em dobro. O suporte estornava à mão, todo mês.

## Decisão

Toda cobrança exige o cabeçalho `Idempotency-Key`. O servidor guarda o resultado da primeira tentativa por 24 horas e devolve o mesmo
resultado para a mesma chave, sem chamar o gateway de novo.

## Consequências

Cliente e interface precisam gerar a chave (usamos o id do pedido). Cobrança sem a chave é recusada com 422.
