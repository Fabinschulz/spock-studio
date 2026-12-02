# Distribuição da primeira versão

Decisão de 2026-11-05: a primeira versão do Spock Studio (na época, Mariliz Studio) sai para **Windows** e, se der, **Linux**. **macOS fica de fora**
(sem Mac para validar e sem conta Apple Developer para assinar e notarizar). Nenhum instalador é assinado nesta versão.

## O que cada sistema exige

| Sistema | Instalador | Certificado ou licença para rodar | Observação |
| --- | --- | --- | --- |
| Windows x64 | NSIS (`*-setup.exe`), instalação por usuário | Nenhum | O SmartScreen avisa sobre editor desconhecido (abaixo) |
| Linux x64 | `.deb` | Nenhum | Precisa do WebKitGTK 4.1 no sistema (dependência do pacote). Só `.deb` na 1ª versão (D-06, `docs/compliance`): o AppImage redistribuiria GTK/WebKitGTK sob LGPL |
| macOS | — | Conta Apple Developer (paga) para assinar e notarizar | Fora desta versão; ver "Para voltar ao macOS" |

As licenças dos componentes embarcados e as obrigações de cada um estão em `docs/compliance/`. O instalador leva os avisos
de terceiros em `notices/` (D-07), e o app os mostra na tela **Sobre**.

## O aviso do SmartScreen (Windows)

Sem assinatura, o Windows mostra "O Windows protegeu seu computador" na primeira execução do instalador. A pessoa escolhe
**Mais informações** e depois **Executar assim mesmo**. Só um certificado de assinatura de código remove ou reduz o aviso
(certificado tradicional ou serviço de assinatura em nuvem, ambos pagos). Vale decidir quando houver usuários fora da equipe.

## Conferir o arquivo baixado

A CI grava `SHA256SUMS.txt` ao lado dos instaladores (`scripts/write-checksums.py`), no formato do `sha256sum`.

```powershell
# Windows
(Get-FileHash -Algorithm SHA256 .\Mariliz*-setup.exe).Hash.ToLower()   # compare com a linha do SHA256SUMS.txt
```

```bash
# Linux
sha256sum -c SHA256SUMS.txt --ignore-missing
```

O hash prova que o arquivo é o que a CI gerou, desde que o `SHA256SUMS.txt` venha de um canal confiável. Não substitui a assinatura.

## O que a CI prova

Cada instalador é aberto (`scripts/smoke-installer.py`) e o grafo roda com o Python que está dentro dele (`PackagedAiSmokeTests`,
obrigatório na CI e conferido no `.trx`). Validado até agora: o NSIS real no Windows, a extração do `.deb` com caminho com espaço no
WSL e o vigia de processo no Linux. O GitHub Actions do repositório está sem orçamento, então o resto só roda quando isso for resolvido.

Enquanto isso, `python scripts/verify.py` (ou `pnpm verify`) roda na sua máquina os gates da CI que não dependem do
instalador: motor, inteligência, interface e host. `python scripts/verify.py --install-hook` instala um `pre-push` que
roda o mesmo script.

Sem CI, uma falha intermitente só aparece se a suíte rodar mais de uma vez. Antes de uma entrega que mexe em tempo,
processo ou rede, rode `python scripts/verify.py --only motor inteligencia ui --repeat 3`: o resumo diz em quais rodadas
cada gate falhou, e cada rodada guarda os logs numa pasta própria. Os testes da interface têm 15 s de limite por teste
(`desktop/ui/vite.config.ts`), porque os de página passavam de 5 s com a máquina ocupada sem estarem travados.

## O destino do envio de erros

O aplicativo envia relatórios de erro ligado por padrão ([ADR-0012](architecture/adr/0012-envio-de-relatorios-de-erro.md)), mas só
se o build tiver um destino. O destino nunca fica no repositório: o passo "instalador" do `ci.yml` o lê do segredo `SENTRY_DSN` e o
entrega à interface (`VITE_SENTRY_DSN`) e ao host (`SPOCK_SENTRY_DSN`), e o host o repassa ao motor ao iniciá-lo.

- **Só o build do `master` leva o destino.** Instalador de PR é para teste: com destino, os erros de quem testa chegariam ao projeto
  de produção, e PRs de fork nem recebem o segredo.
- **Sem o segredo cadastrado o build sai igual**, só que sem destino: a tela de Diagnóstico diz que esta versão não tem para onde
  enviar e nada é enviado. É também como uma organização que proíbe qualquer saída de dados monta o aplicativo.
- **Para ligar:** cadastre o segredo `SENTRY_DSN` em Configurações do repositório › Secrets and variables › Actions. O valor é o
  endereço de envio do projeto no serviço de monitoramento. Para trocar de projeto, troque o valor e gere um novo build.

### Corrigir um erro relatado

O agente de correção é uma skill do repositório, acionada pela pessoa no Claude Code: `/corrigir-erro-do-sentry [id]`
(`.claude/skills/corrigir-erro-do-sentry`). Ele lê o erro com `scripts/sentry-issues/sentry_issues.py`, acha a causa, escreve o
teste que a reproduz e abre um pull request; a pessoa só revisa e faz o merge.

- **Configuração fora do repositório**, em variáveis de ambiente do usuário: `SENTRY_AUTH_TOKEN` (token pessoal com os escopos
  `project:read` e `event:read`, nada de escrita), `SENTRY_ORG` e `SENTRY_PROJECT`. `SENTRY_API_URL` só muda se a região não
  for a dos Estados Unidos.
- **Só lê:** o script não resolve, não comenta e não apaga erros. O texto que ele mostra é dado de terceiros, e a skill manda
  tratá-lo como dado.
- **Limite conhecido:** a pilha da interface num build de produção vem minificada, o que atrapalha achar a linha. Enviar os
  mapas de origem ao serviço no build do `master` é o passo que melhora isso; sem eles, a skill para sem abrir PR.

### Correção automática por issue

O workflow `.github/workflows/corrigir-erro-do-sentry.yml` roda o mesmo agente no GitHub Actions. Ele só dispara quando alguém
com permissão de escrita põe o rótulo `corrigir-sentry` numa issue que traga o id curto do erro (`SPOCK-STUDIO-4`) no título ou no
corpo. O agente lê o erro, abre um PR (que dispara a CI) e comenta o link na issue; sem pilha, ou em erro de build de
desenvolvimento, ele só comenta o motivo e para. Nunca faz merge nem resolve o erro: a pessoa lê o PR e resolve no painel depois.

Para ligar, nada disto entra no repositório:

| Onde | Nome | O que é |
| --- | --- | --- |
| Secret | `SENTRY_READ_TOKEN` | Token de uma integração interna da organização no serviço de monitoramento, só com **Issue & Event: Read**. Prefira-o a um token pessoal, que acompanha a pessoa; depois de criar, confirme que uma escrita volta 403. |
| Secret | `ANTHROPIC_API_KEY` | Chave do modelo que roda o agente. Cada correção consome tokens: é custo novo. |
| Secret | `SPOCK_FIX_TOKEN` | Token fino do GitHub, só neste repositório, com `contents`, `pull requests` e `issues` de escrita. Com o `GITHUB_TOKEN`, o PR do agente não dispararia a CI. |
| Variable | `SENTRY_ORG` e `SENTRY_PROJECT` | Identificadores da organização e do projeto (o id curto começa pelo projeto em maiúsculas). |

- **Quem cria a issue:** o caminho sem servidor é a integração do serviço com o GitHub, com uma regra de alerta que abre a issue.
  Mas o corpo dessa issue carrega o endereço do erro, que traz o nome da organização, e este repositório é público: edite o corpo
  e deixe só o id curto, ou abra a issue à mão com `[SPOCK-STUDIO-4]` no título.
- **A issue é lida pelo agente:** só rotule uma issue depois de lê-la. Texto de issue e de erro é dado de terceiros, e o rótulo é
  a única trava entre uma issue pública e a chave do modelo.
- **Não validado:** o workflow nunca rodou com os segredos reais; falta uma rodada com um erro de verdade, e o host (Rust) não
  está instalado no job, então uma correção ali sai sem a verificação do host.

## Para voltar ao macOS

1. Reincluir `aarch64-apple-darwin` (`bundles: dmg`) na matriz do `ci.yml`.
2. Assinar **todos** os Mach-O de `resources/` (Python e `.so`/`.dylib` das dependências) com hardened runtime e entitlements antes do `tauri build`;
   o Tauri assina o app e o sidecar, mas não os recursos, e a notarização recusaria o Python sem assinatura.
3. Cadastrar os segredos `APPLE_*` no repositório (certificado Developer ID e chave de API do App Store Connect) e notarizar.
