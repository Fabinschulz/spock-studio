# Testes de interface depois do Pull Request

> Feito em 2026-12-17, só na tela (`desktop/ui/src/features/qa-handoff/`). O motor não mudou. Parte da "Home Experience 2.0".
> Complementa a passagem para o QA do EP-9 ([qa-handoff-architecture.md](../engineering-pipeline/qa-handoff-architecture.md)): a leitura e o plano são os mesmos; o que
> é novo é **quando** o Spock oferece os testes e **como** ele convida a pessoa a usar o perfil de Qualidade.

## 1. O que a pessoa vê

Quando a entrega vira Pull Request, o Spock decide entre três ofertas:

| Oferta | Quando | O que aparece |
| --- | --- | --- |
| `oferecer` | Há PR, a mudança toca a interface e o perfil **Qualidade** está escolhido | Cartão "O Pull Request #N muda a interface. Dá para validar com testes de interface (Playwright)" com **Iniciar testes de interface** (abre Avaliações com o ambiente e o rascunho do plano, como o "Abrir no QA" do EP-9) e **Ver as etapas** |
| `sugerir-perfil` | Há PR, a mudança toca a interface e o perfil Qualidade **não** está escolhido | Cartão "…O perfil Qualidade ajuda a testá-la" com **Ver o perfil Qualidade** (abre um painel ao lado) e **Agora não** (some só para aquela tarefa, neste computador) |
| `nao-aplica` | Sem PR; mudança não toca interface; o motor ainda lê a mudança ou não conseguiu lê-la (sem worktree, erro) | Nada. O Spock não sugere teste de interface para o que não tem interface, e não chuta quando não sabe |

O painel do perfil e o painel das etapas abrem **ao lado** (`Drawer` do ui-kit), com Esc para fechar (testado), nome acessível (testado) e foco preso pelo componente do ui-kit (comportamento da biblioteca, não testado à parte aqui). A pessoa continua na execução:
nada navega até ela clicar em **Iniciar testes de interface**.

### Habilitar o perfil sem sair do contexto

O painel mostra o que o perfil traz à mão (os mesmos recursos do seletor de perfis), diz que o perfil **só muda o menu e os atalhos deste computador e não dá nem tira
permissão** (é a regra de `shared/usage-profile/profiles.ts`) e oferece **Adicionar o perfil Qualidade**. Adicionar grava o perfil no armazenamento local, como o seletor
de perfis da Configuração; não toca GitHub, Jira nem o motor. Sem armazenamento local, o painel avisa que a escolha vale só até fechar o aplicativo.
Depois de adicionar, o cartão por trás vira a oferta de iniciar.

## 2. De onde vem cada decisão

`domain/offer.ts` (`decideQaOffer`) é uma função pura de três fatos que já existem:

1. **Há PR?** Quem monta a tela passa `{ number }` ou `null` (na Execução, o primeiro item de `delivery.pullRequests`). Sem PR, o cartão **nem chama o motor**.
2. **A mudança toca interface?** `involvesFrontend` do resultado de `quality.handoff.prepare`. O motor já devolvia isso como dado (`QaHandoffService`:
   arquivo de interface alterado **ou** tela do mapa de rotas tocada). Por isso **não houve mudança de contrato**: derivar na tela seria o contrário do pedido,
   e o motor já responde.
3. **O perfil Qualidade está escolhido?** `useUsageProfiles()`. Lista vazia conta como "não escolhido".

A tabela de casos está em `domain/offer.test.ts` (12 casos, as três ofertas e cada razão).

## 3. As etapas, só com estado real

O painel **Ver as etapas** (`domain/flow.ts`, `components/qa-flow-drawer.tsx`) mostra sete etapas. Cada uma vem de um dado que o motor já grava; nenhuma é simulada:

| Etapa | De onde vem o estado |
| --- | --- |
| Preparação | A leitura da worktree (`handoff.change`); "pede atenção" se há alteração sem commit |
| Fluxo alterado | `handoff.screens` e o motivo do mapa de rotas quando não há tela |
| Cenários | `handoff.scenarios` (quantos, quantos rodam sem texto da pessoa) |
| Execução dos testes | A etapa `execution` da avaliação ligada à tarefa (`quality.assessment.detail`); sem avaliação, "ainda não iniciada" |
| Evidências | A contagem real de evidências da última execução (`quality.assessment.execution`) |
| Consolidação do resultado | A etapa `report` da avaliação |
| Publicação no Jira | `quality.publication.targets` (há conexão **gravável**?) e `quality.publication.list`; sem conexão: "indisponível"; sem conseguir consultar: "não deu para conferir" |

A avaliação ligada à tarefa é a que a tela guardou ao abrir "Abrir no QA" (`recallHandoffAssessment`, só neste computador). Se a pessoa criou a avaliação por outro
caminho, o painel não a encontra e mostra a execução como "ainda não iniciada": é uma limitação, não um erro.

As leituras do painel só acontecem **quando ele abre**, são só de leitura, e cada uma falha sozinha (uma que falha não esconde as outras).

### Limites, ditos como limites

Abaixo das etapas, "O que o Spock não faz" lista, sem fingir etapa: o Spock **não sobe a aplicação nem instala dependências** (cita o comando que o projeto declara, que
ele leu mas não executa); **não lê valores de variáveis** (usuário e senha de teste são informados na avaliação e ficam só na memória do motor); e repete as
limitações que o motor devolveu no handoff.

## 4. Publicação no Jira

O painel **não publica nada**. A etapa só diz se há conexão por token de API com escrita. Publicar continua pelo fluxo existente (`AssessmentPublicationService`):
prévia com hash e confirmação da pessoa, e exige token de API, não o login Atlassian.

## 5. O que foi provado e o que não foi

**Provado só com teste** (Vitest + Testing Library + axe, contra as fixtures douradas que o motor gerou):

- A tabela de decisão (`offer.test.ts`) e a dispensa por tarefa (`offer-dismissal.test.ts`).
- Os estados de cada etapa e dos limites (`flow.test.ts`), incluindo "o Jira disponível nunca promete publicar sozinho".
- Os dois cartões e os dois painéis renderizados com o formato real do motor: oferta e sugestão, "sem PR não lê o motor", "sem interface não aparece", "sem leitura não chuta",
  adicionar o perfil (grava `spock.usage-profiles`, não chama o motor além da leitura, troca a sugestão pela oferta), Esc fecha sem mudar o perfil, "Agora não" lembra.
- Acessibilidade (axe, sem contraste: o jsdom não calcula estilo) dos dois cartões e dos dois painéis.

**Não visto no app real**, e portanto não afirmado:

- A aparência e o contraste dos cartões e dos painéis no Tauri; o foco ao fechar o painel do perfil (o botão que o abriu some quando o cartão vira oferta).
- **Ligação na Execução**: o cartão ainda **não está montado** na tela da Execução (outra sessão é dona desse arquivo). Ver o ponto de integração abaixo.
- **Iniciar testes de interface** levando a Avaliações com o plano preenchido e rodando de verdade num projeto real (o Edge passou só na aplicação de exemplo, no EP-9).
- Ofertas com um Pull Request real, com GitHub real.

## 6. Ponto de integração (Execução e ciclo)

`QaOfferCard` é exportado por `@/features/qa-handoff` e **substitui** o `QaHandoffCard` no mesmo lugar de `features/execution/execution-page.tsx`, ou entra ao lado dele:

```tsx
<QaOfferCard
  client={client}
  projectId={snapshot.projectId}
  branch={branch}
  pullRequest={pullRequest ? { number: pullRequest.number } : null} // delivery?.pullRequests[0]
  onOpenQa={(prefill) => navigate(pathTo('qualityAssessments'), { state: { ...returnState(...), ...qaPrefillState(prefill) } })}
  onRead={/* o mesmo callback do QaHandoffCard, para reler o estado da tarefa */}
/>
```

O `QaHandoffCard` continua existindo e **não depende do PR**: mostra o detalhe da passagem (telas, variáveis, prontidão). Os dois leem o mesmo `quality.handoff.prepare`;
se ficarem lado a lado, vale ter só um deles visível por vez (por exemplo, o detalhe atrás de "Ver as etapas" ou o cartão de oferta só depois do PR).
