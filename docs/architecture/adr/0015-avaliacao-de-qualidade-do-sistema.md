# ADR-0015: Avaliação de qualidade do sistema em execução, com o motor executando um plano fechado e o modelo só propondo

**Status:** aceita em 2026-12-08: o dono aprovou as recomendações das decisões QD-4 a QD-12. Implementação por fases (T1 a
T7); o estado de cada uma está no documento de diagnóstico. O diagnóstico, a matriz de reaproveitamento, a medição do
navegador e as fases estão em
[AVALIACAO_DO_SISTEMA.md](../../quality/AVALIACAO_DO_SISTEMA.md).

## Contexto

A qualidade do Spock ([ADR-0011](0011-engineering-quality-intelligence.md)) revisa o que mudou no git. Ela não abre a
aplicação: não há automação de navegador, plano de testes, evidência de execução, guarda de rede nem escrita em banco no
motor. O pedido de 2026-12-07 é que o Spock conheça um projeto, planeje testes, execute jornadas de ponta a ponta, julgue com
evidência e relate, reutilizando o que existe.

A auditoria mostrou três coisas que condicionam o desenho: o Harness projeta arquivos de IA e não é um runtime de agentes;
não existe orquestração multiagente genérica, só dois grafos fixos e o padrão prepare/check da sessão; e o teto de autonomia
do motor é o nível 1 (preparar, com a pessoa aprovando).

## Decisão

1. **Um segundo pilar no domínio de qualidade, não um domínio novo.** Mora em `Mariliz.Application/Quality/Assessment`, com
   contrato próprio (`quality.assessment.v1`) e métodos `quality.assessment.*`. Compartilha com a revisão o vocabulário de
   gravidade e confiança, a redação de segredos e a área da interface. Não compartilha contrato, armazenamento nem serviço.
2. **O motor executa; o modelo propõe.** O plano de testes é escrito num vocabulário fechado de passos, com localizadores por
   papel, nome acessível, rótulo ou identificador de teste. O motor confere o plano sem modelo, a pessoa o aprova (aprovação
   presa ao hash) e o motor o executa. Nenhum modelo participa do laço de execução na primeira versão.
3. **Ambiguidade bloqueia.** Localizador que não resolve para exatamente um elemento encerra o cenário como bloqueado, com
   evidência. "Bloqueado" e "inconclusivo" são resultados, não falhas escondidas.
4. **O juiz de cenário é regra do motor.** Aprovado exige todas as expectativas atendidas e a evidência de cada uma no disco.
   Cenário sem expectativa verificável é recusado no plano. Um modelo, quando comentar, é hipótese e nunca aprova.
5. **A automação de navegador é um adaptador fora do executável do motor**, atrás de uma porta da aplicação, obtido sob
   demanda. O domínio não conhece a ferramenta. A medição (109 MB por plataforma, navegador do sistema sem download) está no
   documento de diagnóstico.
6. **Credenciais só na memória do motor, por avaliação**, com redação por valor em tudo o que é gravado. Trace, vídeo e
   captura não existem nos passos de autenticação: a medição mostrou que o trace grava a senha digitada.
7. **Rede negada por padrão.** Cada ambiente tem as origens permitidas; o resto é abortado antes de sair. Produção não é um
   tipo de ambiente. Escrita só em cenário declarado como "altera dados".
8. **Nenhum segundo cérebro.** Rotas, páginas, endpoints e entidades entram no índice que já existe; regra de negócio
   encontrada vira candidato no registro de conhecimento; o que é de qualidade (cenários, cobertura, histórico) fica na
   avaliação e cita, sem copiar.
9. **Tudo na pasta de dados do Spock.** O relatório só vai para o repositório por ação da pessoa.

## Alternativas descartadas

- **Um agente de navegador com modelo decidindo cada passo.** A credencial e o conteúdo das páginas passariam pelo modelo, a
  execução deixaria de ser reproduzível e o nível 1 de autonomia não bastaria. Fica para o teste exploratório, em leitura,
  depois de medir o executor.
- **Construir um "Quality Harness" sobre o Harness.** O Harness não executa agentes; seria um runtime novo com o nome de um
  mecanismo que faz outra coisa.
- **Um runtime multiagente genérico.** Sete papéis com contrato num grafo fixo resolvem o pedido; um runtime genérico é
  complexidade sem segundo uso.
- **Um cliente próprio do protocolo de depuração do navegador.** Sem dependência, mas reescreve espera automática,
  localizador por papel e captura. Custo alto para ganhar tamanho.
- **Embutir o componente de navegador no instalador.** Triplica o tamanho.
- **SQL livre para criar massa de dados.** A guarda de leitura de hoje é uma expressão regular; escrita livre por um agente
  não tem como ser conferida. Operações tipadas com inventário, ou o dado criado pela própria aplicação.
- **Guardar a credencial de teste no cofre.** Passaria a ser recuperável depois da sessão, o contrário do que se pede.

## Decisões do dono

QD-4 a QD-12, na seção 9 do [documento de diagnóstico](../../quality/AVALIACAO_DO_SISTEMA.md), aprovadas como recomendado em
2026-12-08. As que definem a arquitetura: QD-5 (o motor dirige o navegador), QD-6 (o componente chega sob demanda), QD-7 (a
sessão da IDE planeja primeiro) e QD-8 (escrita em banco de teste só com operações tipadas e inventário, depois do primeiro
fluxo completo; amplia a DD-10).
