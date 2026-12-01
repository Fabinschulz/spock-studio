# ADR-0012 — Envio opcional de relatórios de erro

**Status:** aceita em 2026-12-01 pelo dono, com o envio desligado por padrão.
**Substitui em parte:** a frase "sem telemetria" da [ADR-0008](0008-modelo-de-distribuicao.md). O resto da ADR-0008
(local-first, sem servidor, sem login) continua valendo.

## Contexto

O Spock Studio roda no computador de cada pessoa. Quando algo quebra, o dono do produto só fica sabendo se a pessoa copiar o
relatório do Diagnóstico e o enviar. Sem isso não há como saber quais erros acontecem em campo, em que versão, nem quantas
pessoas atingem. Ao mesmo tempo, o produto promete que nada sai do computador sem a pessoa decidir, e o `ROADMAP` já previa
uma "telemetria mínima" (C-2) ainda não feita.

## Decisão

1. **Opcional e desligado por padrão.** A pessoa liga em Configurações › Diagnóstico, vê o que é enviado e desliga quando
   quiser. Sem a escolha dela, nenhum pacote do serviço de monitoramento nem sequer é carregado.
2. **Só erros.** Sem rastreamento de desempenho, sem gravação de sessão, sem migalhas de pão (cliques, navegação, rede, console),
   sem identificação de pessoa.
3. **A limpeza acontece antes de sair do computador**, numa regra pura e testada (`features/error-reporting/domain/scrub.ts`),
   com o mesmo critério do registro do host: segredos, caminhos de pasta e e-mails viram marcadores; `request`, `user`, nome da
   máquina, contextos além de sistema e navegador, e dados extras são removidos. Nome de projeto, texto de pedido e conteúdo de
   arquivo nunca entram no relatório.
4. **O destino é uma configuração de build**, não de código: `VITE_SENTRY_DSN`, vazio por padrão. Sem ele a interface diz que
   esta versão não tem para onde enviar e o interruptor fica desligado. O endereço não é versionado: entra pelo CI no build de
   distribuição, e o repositório público não cita a conta nem o projeto.
5. **Uma fatia por camada.** Esta ADR cobre a interface (React). O host (Rust) e o motor (.NET) entram em mudanças próprias, com
   a mesma regra de consentimento e de limpeza, e marcam cada evento com a camada (`ui`, `host`, `motor`).
6. **O SDK entra por carregamento sob demanda**, atrás de uma porta (`ReportingPort`): o domínio e a interface não importam o SDK,
   e trocar de serviço não muda a regra de privacidade.

## Consequências

- A CSP do host passa a permitir `connect-src` ao domínio de envio do serviço. Com o consentimento desligado nenhuma conexão é
  aberta.
- Nova dependência (`@sentry/react`, MIT) no inventário de licenças e no SBOM.
- O que a pessoa liga vale só neste computador (preferência local) e vale também para as próximas aberturas.
- Quem recebe os relatórios passa a ter dados de usuários: o acesso ao projeto do serviço é do dono do produto, e a retenção
  segue a configuração do serviço.

## Alternativas rejeitadas

- **Ligado por padrão:** quebra a promessa do produto e a ADR-0008, e pode contrariar a política de privacidade das organizações
  que usam o aplicativo.
- **Só relatório manual:** mantém tudo como está, mas o produto continua sem saber o que quebra em campo.
- **Gravação de sessão e rastreamento de desempenho:** capturariam o que está na tela (nomes de projeto, trechos de código) e o
  tempo de cada chamada. Não são necessários para corrigir um erro.
