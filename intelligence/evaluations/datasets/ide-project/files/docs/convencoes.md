# Convenções

## Nomes

- Serviços terminam em `Service` e ficam em `src/<Modulo>/`. Antes da versão 1.1 usávamos o sufixo `Manager`; não use mais.
- Um arquivo por classe pública, com o nome da classe.
- Testes: um arquivo por classe testada, em `tests/<Modulo>/`, com o nome `Metodo_cenario_resultado`.

## Erros

- Regra de negócio quebrada: lance `DomainException` com a mensagem que o cliente pode ler. Nunca lance `Exception` pura.
- A API devolve 422 para `DomainException` e 500 sem detalhe para o resto.

## Logs

- Nunca registre CPF, e-mail ou número de cartão. Passe o texto por `LogRedactor.Mask` antes de logar.

## Datas e valores

- Datas sempre em UTC no servidor; a conversão para o fuso do usuário é só na interface.
- Valores em `decimal`, arredondados em 2 casas na saída.

## Pagamento

- Toda cobrança exige o cabeçalho `Idempotency-Key` (ADR-0002).
- Chamada ao gateway: timeout de 5 segundos e no máximo 2 tentativas, só em erro de rede.
