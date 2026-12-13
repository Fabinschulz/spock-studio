# Segurança e permissões — Universal Intelligence

> Segurança é requisito arquitetural. Base: PathGuard, SecretScanner, cofre SO,
> aprovação por hash, escopo MCP, [ADR-0007](../architecture/adr/0007-politicas-de-acesso.md) (proposta).

## 1. Estado atual

| Controle | Maturidade |
| --- | --- |
| Autorização por pasta nativa | Implementado |
| Sem usuário/org/RBAC | Ausente |
| Cofre DPAPI/Keychain/Secret Service | Implementado |
| Redação de segredos (MCP/texto) | Implementado |
| Aprovação presa a hash de plano | Implementado |
| Boot teto nível 1 (só leitura/prep) | Implementado |
| Isolamento de sessão Workspace | N/A (store ainda não existe) |

## 2. Matriz de classes de operação (Boot)

Já modelado em `OperationClass`:

| Classe | Exemplos | Quem executa |
| --- | --- | --- |
| Leitura | overview, harness status | Boot / MCP |
| Preparação | analyze, knowledge refresh | Boot (só pasta de dados Spock) |
| Análise | security scan, review | Handoff ou Direct analysis |
| Alteração interna | configure, request, ideia | Tela + aprovação |
| Sensível | state IaC | Confirmação extra |
| Destrutiva / produção | apply IaC | Múltiplas confirmações |
| Credencial | model.save, connection.create | **Nunca** o Boot |

O modelo **não** é autoridade final de autorização. `PermissionEvaluator` é determinístico.

## 3. Alvo (Fases 1–5)

1. Manter teto do Boot; Workspace herda as mesmas classes.
2. Isolar sessões e workspaces (paths + ids).
3. Tokens temporários / least privilege para tools do Agent Gateway.
4. Política anti prompt-injection: marcar conteúdo de projeto/integração como não confiável
   (já em prompts); estender a tools MCP inbound quando cliente MCP existir.
5. Classificar explicitamente na UI: local reversível · leitura externa · escrita · destrutiva ·
   terceiros · produção.
6. RBAC/org quando ADR-0007 for decidida — até lá, não fingir multi-tenant.

## 4. IDEs

- Não extrair tokens privados da IDE.
- Não reutilizar sessão interna de autenticação.
- Não engenharia reversa de protocolos privados.
- Declarar qual identidade/credencial/modelo cada execução usou.
