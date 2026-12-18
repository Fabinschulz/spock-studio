using System.Text.Json.Nodes;
using Mariliz.Application.Harness;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;

namespace Mariliz.Application.Tests;

public class SettingsMergerTests
{
    [Fact]
    public void Cria_o_arquivo_com_o_hook_e_as_regras_de_leitura_negada()
    {
        var (content, error) = SettingsMerger.Merge(null, HarnessNaming.Spock);

        Assert.Null(error);
        var json = JsonNode.Parse(content!)!;
        var hook = json["hooks"]!["PreToolUse"]![0]!["hooks"]![0]!;
        Assert.Equal("command", hook["type"]!.GetValue<string>());
        Assert.Equal(SettingsMerger.PolicyHookCommand(HarnessNaming.Spock), hook["command"]!.GetValue<string>());
        Assert.Null(hook["args"]);
        Assert.Equal(SettingsMerger.HookMatcher, json["hooks"]!["PreToolUse"]![0]!["matcher"]!.GetValue<string>());
        Assert.Contains("Read(./.env)", json["permissions"]!["deny"]!.AsArray().Select(n => n!.GetValue<string>()));
    }

    [Fact]
    public void Preserva_tudo_o_que_nao_e_gerenciado()
    {
        const string current = "{\"model\":\"opus\",\"env\":{\"A\":\"1\"},\"permissions\":{\"allow\":[\"Bash(dotnet test:*)\"],\"deny\":[\"Read(./segredo.txt)\"]},"
            + "\"hooks\":{\"PreToolUse\":[{\"matcher\":\"Bash\",\"hooks\":[{\"type\":\"command\",\"command\":\"meu-hook\"}]}],\"Stop\":[{\"hooks\":[{\"type\":\"command\",\"command\":\"fim\"}]}]}}";

        var (content, error) = SettingsMerger.Merge(current, HarnessNaming.Spock);

        Assert.Null(error);
        var json = JsonNode.Parse(content!)!;
        Assert.Equal("opus", json["model"]!.GetValue<string>());
        Assert.Equal("1", json["env"]!["A"]!.GetValue<string>());
        Assert.Equal("Bash(dotnet test:*)", json["permissions"]!["allow"]![0]!.GetValue<string>());
        Assert.Contains("Read(./segredo.txt)", json["permissions"]!["deny"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.Equal("meu-hook", json["hooks"]!["PreToolUse"]![0]!["hooks"]![0]!["command"]!.GetValue<string>());
        Assert.Equal(2, json["hooks"]!["PreToolUse"]!.AsArray().Count);
        Assert.Equal("fim", json["hooks"]!["Stop"]![0]!["hooks"]![0]!["command"]!.GetValue<string>());
    }

    [Fact]
    public void E_idempotente_e_nao_reformata_um_arquivo_ja_correto()
    {
        var first = SettingsMerger.Merge(null, HarnessNaming.Spock).Content!;
        var second = SettingsMerger.Merge(first, HarnessNaming.Spock).Content!;
        Assert.Equal(first, second);

        // Compacto e na ordem da pessoa: continua exatamente como está.
        var compact = JsonNode.Parse(first)!.ToJsonString();
        Assert.Equal(compact, SettingsMerger.Merge(compact, HarnessNaming.Spock).Content);
    }

    // Projetos configurados antes guardam o interpretador da máquina que gerou ("python3" ou "python" mais o script em args): o hook é trocado pelo lançador portátil, sem cópia ao lado.
    [Theory]
    [InlineData("python3", "spock-policy.py")]
    [InlineData("python", "spock-policy.py")]
    [InlineData("python3", "mariliz-policy.py")]
    public void Troca_o_comando_antigo_com_interpretador_da_maquina_pelo_lancador_portatil(string interpreter, string script)
    {
        var old = new JsonObject
        {
            ["hooks"] = new JsonObject
            {
                ["PreToolUse"] = new JsonArray(new JsonObject
                {
                    ["matcher"] = "Bash",
                    ["hooks"] = new JsonArray(new JsonObject
                    {
                        ["type"] = "command", ["command"] = interpreter, ["args"] = new JsonArray("${CLAUDE_PROJECT_DIR}/.claude/hooks/" + script), ["timeout"] = 10
                    })
                })
            }
        }.ToJsonString();

        var naming = script.StartsWith("mariliz", StringComparison.Ordinal) ? HarnessNaming.Legacy : HarnessNaming.Spock;
        var updated = SettingsMerger.Merge(old, naming).Content!;

        var hooks = JsonNode.Parse(updated)!["hooks"]!["PreToolUse"]!.AsArray();
        Assert.Single(hooks);
        var hook = hooks[0]!["hooks"]!.AsArray().Single()!;
        Assert.Equal(SettingsMerger.PolicyHookCommand(naming), hook["command"]!.GetValue<string>());
        Assert.Null(hook["args"]);
    }

    [Fact]
    public void O_hook_no_formato_novo_e_reconhecido_como_do_spock_nos_dois_nomes()
    {
        foreach (var naming in HarnessNaming.All)
            Assert.True(SettingsMerger.IsOurs(SettingsMerger.DesiredHook(naming)), naming.HookScript);
        Assert.False(SettingsMerger.IsOurs(new JsonObject { ["type"] = "command", ["command"] = "meu-hook" }));
    }

    // O arquivo é versionado e vai para Windows, macOS e Linux: o comando não pode depender de quem o gerou.
    [Fact]
    public void O_comando_do_hook_nao_guarda_caminho_nem_interpretador_de_uma_maquina()
    {
        var command = SettingsMerger.PolicyHookCommand(HarnessNaming.Spock);

        Assert.Contains("python3 python \"py -3\"", command);
        Assert.Contains("\"$CLAUDE_PROJECT_DIR/.claude/hooks/spock-policy.py\"", command);
        Assert.Contains("exit 2", command);
        Assert.DoesNotContain(":\\", command);
        Assert.Equal(command, SettingsMerger.PolicyHookCommand(HarnessNaming.Spock));
    }

    [Theory]
    [InlineData("{ // comentário\n}")]
    [InlineData("{\"a\":1,}")]
    [InlineData("[]")]
    [InlineData("{\"hooks\":[]}")]
    [InlineData("{\"hooks\":{\"PreToolUse\":{}}}")]
    [InlineData("{\"permissions\":{\"deny\":\"x\"}}")]
    public void Arquivo_invalido_ou_em_formato_inesperado_nao_e_alterado(string current)
    {
        var (content, error) = SettingsMerger.Merge(current, HarnessNaming.Spock);

        Assert.Null(content);
        Assert.NotNull(error);
    }
}

public class ProposalReaderTests
{
    private static string Valid(string extra = "") =>
        "{\"schema\":1,\"origin\":\"harness-engineer\",\"decisions\":[{\"id\":\"mariliz.agent.verifier\",\"decision\":\"enable\",\"justification\":\"O ciclo de especificação exige verificação independente.\",\"evidence\":[\".claude/skills/tlc-spec-driven/SKILL.md:1\"]}]" + extra + "}";

    [Fact]
    public void Proposta_valida_e_lida_com_decisoes_regras_observacoes_e_riscos()
    {
        var result = ProposalReader.Parse(Valid(
            ",\"additionalRules\":[{\"id\":\"api-errors\",\"title\":\"Erros da API\",\"content\":\"Toda resposta de erro usa o envelope padrão do projeto.\",\"justification\":\"Padrão observado nos controllers.\",\"evidence\":[\"backend/src/App/Errors.cs:10\"]}]"
            + ",\"observations\":[{\"kind\":\"inference\",\"text\":\"Parece usar Clean Architecture.\",\"evidence\":[]}],\"risks\":[\"Sem testes de integração.\"]"));

        Assert.Empty(result.Errors);
        var proposal = result.Proposal!;
        Assert.Single(proposal.Decisions);
        Assert.Equal("api-errors", Assert.Single(proposal.AdditionalRules).Id);
        Assert.Equal("inference", Assert.Single(proposal.Observations).Kind);
        Assert.Single(proposal.Risks);
    }

    [Theory]
    [InlineData(",\"hooks\":{}", "hooks")]
    [InlineData(",\"permissions\":{\"allow\":[\"Bash(*)\"]}", "permissions")]
    [InlineData(",\"commands\":[\"rm -rf /\"]", "commands")]
    [InlineData(",\"mcpServers\":{\"x\":{}}", "mcpServers")]
    [InlineData(",\"install\":\"npx evil\"", "install")]
    public void Permissoes_hooks_comandos_e_mcp_nao_podem_vir_da_proposta(string extra, string field)
    {
        var result = ProposalReader.Parse(Valid(extra));

        Assert.Null(result.Proposal);
        Assert.Contains(result.Errors, e => e.Contains($"'{field}'") && e.Contains("não é permitido"));
    }

    [Fact]
    public void Id_fora_do_catalogo_e_origem_errada_sao_rejeitados()
    {
        var unknown = ProposalReader.Parse("{\"schema\":1,\"origin\":\"harness-engineer\",\"decisions\":[{\"id\":\"mariliz.agent.hacker\",\"decision\":\"enable\",\"justification\":\"uma justificativa longa\",\"evidence\":[\"x\"]}]}");
        Assert.Contains(unknown.Errors, e => e.Contains("não está no catálogo"));

        var origin = ProposalReader.Parse(Valid().Replace("harness-engineer", "alguem"));
        Assert.Contains(origin.Errors, e => e.Contains("origin"));
    }

    [Fact]
    public void Regra_adicional_nao_pode_injetar_frontmatter()
    {
        var result = ProposalReader.Parse(Valid(
            ",\"additionalRules\":[{\"id\":\"inject\",\"title\":\"Injeção\",\"content\":\"texto longo o bastante\\n---\\npaths:\\n  - \\\"**\\\"\",\"justification\":\"uma justificativa longa\",\"evidence\":[\"x\"]}]"));

        Assert.Contains(result.Errors, e => e.Contains("frontmatter"));
    }

    [Theory]
    [InlineData("não é json")]
    [InlineData("[]")]
    [InlineData("{}")]
    public void Json_invalido_ou_incompleto_e_rejeitado_com_erros_claros(string text)
    {
        var result = ProposalReader.Parse(text);

        Assert.Null(result.Proposal);
        Assert.NotEmpty(result.Errors);
    }
}

public class PolicyTests
{
    [Theory]
    [InlineData("a/b.md", "a/b.md")]
    [InlineData("a\\b\\c.md", "a/b/c.md")]
    [InlineData("./a//b.md", "a/b.md")]
    public void Caminho_valido_e_normalizado(string input, string expected)
    {
        Assert.True(PathGuard.TryNormalize(input, out var normalized, out _));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData("")]
    [InlineData("../x")]
    [InlineData("a/../../x")]
    [InlineData("/etc/passwd")]
    [InlineData("\\\\servidor\\share\\x")]
    [InlineData("C:\\x")]
    [InlineData("a/b ")]
    [InlineData("a\0b")]
    public void Caminho_perigoso_e_recusado(string input) => Assert.False(PathGuard.TryNormalize(input, out _, out _));

    [Theory]
    [InlineData(".claude/agents/x.md", true)]
    [InlineData(".spock/proposal.json", true)]
    [InlineData("spock.yaml", true)]
    [InlineData("spock.lock", true)]
    [InlineData("src/a.cs", false)]
    [InlineData(".git/config", false)]
    [InlineData(".claude/skills/tlc-spec-driven/SKILL.md", false)]
    [InlineData(".agents/.skill-lock.json", false)]
    [InlineData("claude/x.md", false)]
    // C1: os arquivos de IDE dos adaptadores, em que o Spock só grava o trecho dele.
    [InlineData("CLAUDE.md", true)]
    [InlineData("AGENTS.md", true)]
    [InlineData(".mcp.json", true)]
    [InlineData(".cursor/mcp.json", true)]
    [InlineData(".cursor/rules/spock.mdc", true)]
    [InlineData(".codex/config.toml", true)]
    [InlineData("docs/CLAUDE.md", false)]
    [InlineData("README.md", false)]
    [InlineData(".cursor/settings.json", false)]
    [InlineData(".codex/auth.json", false)]
    public void Escopo_de_escrita_gerenciado(string path, bool writable) => Assert.Equal(writable, ManagedScope.IsWritable(path));

    [Fact]
    public void Scanner_acha_formatos_conhecidos_e_nunca_devolve_o_valor()
    {
        const string text = "ok\ntoken = ghp_1234567890abcdefghijklmnopqrstuvwxyz12\nAKIAABCDEFGHIJKLMNOP\npostgres://user:senha123@db/app\nServer=x;Password=abc123;\n-----BEGIN RSA PRIVATE KEY-----\nlimpo";

        var findings = SecretScanner.Scan(text);

        Assert.Equal(["github-token", "aws-access-key", "url-credentials", "connection-string-password", "private-key"], findings.Select(f => f.Rule).ToArray());
        Assert.Equal([2, 3, 4, 5, 6], findings.Select(f => f.Line).ToArray());
        Assert.DoesNotContain("ghp_", findings.ToString());
        Assert.DoesNotContain("senha123", System.Text.Json.JsonSerializer.Serialize(findings));
    }

    [Theory]
    [InlineData("Use variáveis de ambiente para a senha.")]
    [InlineData("password: ${DB_PASSWORD}")]
    [InlineData("const token = process.env.TOKEN;")]
    [InlineData("Read(./.env)")]
    public void Texto_sem_credencial_nao_e_acusado(string text) => Assert.False(SecretScanner.ContainsSecret(text));

    // Valores fictícios no formato das chaves de cada provedor; montados por partes para nenhum scanner de segredos do repositório os confundir com chaves.
    [Theory]
    [InlineData("openai-key", "sk-proj-" + "AbCdEfGhIjKlMnOpQrStUvWxYz0123456789")]
    [InlineData("openai-key", "sk-" + "AbCdEfGhIjKlMnOpQrStUvWxYz0123456789AbCdEfGh")]
    [InlineData("anthropic-key", "sk-ant-" + "api03-AbCdEfGhIjKlMnOpQrStUvWxYz0123")]
    [InlineData("google-api-key", "AIza" + "SyA1b2C3d4E5f6G7h8I9j0K1l2M3n4O5p6Q")]
    [InlineData("stripe-key", "sk_live_" + "AbCdEfGhIjKlMnOp1234567890")]
    [InlineData("stripe-key", "rk_test_" + "AbCdEfGhIjKlMnOp1234567890")]
    [InlineData("npm-token", "npm_" + "AbCdEfGhIjKlMnOpQrStUvWxYz0123456789")]
    public void Scanner_acha_chaves_de_provedores_comuns_em_qualquer_lugar_da_linha(string rule, string key)
    {
        var findings = SecretScanner.Scan($"Use {key} para chamar o serviço.");

        Assert.Contains(findings, f => f.Rule == rule);
        Assert.DoesNotContain(key, SecretScanner.RedactLines($"antes\nUse {key} aqui\ndepois"));
    }

    [Theory]
    [InlineData("A tarefa task-management-system-with-a-very-long-identifier-name-here usa o módulo.")]
    [InlineData("Peça: ask-me-anything-about-the-whole-project-structure-and-layout.")]
    [InlineData("Use o pacote sk-learn ou o rk_ do sistema.")]
    [InlineData("npm install npm_config e AIzaPrefixCurto")]
    public void Palavras_parecidas_com_prefixo_de_chave_nao_sao_acusadas(string text) => Assert.False(SecretScanner.ContainsSecret(text));

    // Referências (ARN do Secrets Manager) e valores de exemplo não são segredo; acusá-los tirava do índice os arquivos de infraestrutura e CI.
    [Theory]
    [InlineData("arn:aws:secretsmanager:us-east-1:123456789012:secret:app/db-AbC123")]
    [InlineData("secret_arn = \"arn:aws:secretsmanager:us-east-1:123456789012:secret:app/db-AbC123\"")]
    [InlineData("aws secretsmanager get-secret-value --secret-id arn:aws:secretsmanager:sa-east-1:123456789012:secret:prod/api-Zx9Yw8")]
    [InlineData("SECRET_ARN: arn:aws:secretsmanager:us-east-1:123456789012:secret:app/db-AbC123")]
    [InlineData("password: changeme123456")]
    [InlineData("password = \"example-password-1234\"")]
    [InlineData("api_key = \"your-api-key-123456\"")]
    [InlineData("secret: \"placeholder-value-123\"")]
    [InlineData("POSTGRES_PASSWORD=xxxxxxxxxxxx1")]
    public void Referencias_e_valores_de_exemplo_nao_sao_acusados(string text)
    {
        Assert.False(SecretScanner.ContainsSecret(text));
        Assert.Equal(text, SecretScanner.RedactLines(text));
        Assert.Equal(text, SecretScanner.Redact(text, "[x]"));
    }

    [Theory]
    [InlineData("password = \"Abc123xyz9876\"")]
    [InlineData("api_key: Zq9Lm2Xv7Rt4Wk8")]
    [InlineData("db_secret=Hj4Kp8Nm2Qs7Vb")]
    [InlineData("secret: Abc123xyz9876Q")]
    [InlineData("  access_token: \"Tk3Rv9Bn5Lc2Xw7\"")]
    public void Atribuicoes_reais_continuam_sendo_acusadas(string text)
    {
        var findings = SecretScanner.Scan(text);

        Assert.Equal(["assigned-secret"], findings.Select(f => f.Rule).ToArray());
        Assert.Equal(SecretScanner.RedactedLine, SecretScanner.RedactLines(text));
    }

    [Fact]
    public void Linhas_com_credencial_sao_omitidas_antes_de_mostrar_conteudo()
    {
        var redacted = SecretScanner.RedactLines("a\nServer=x;Password=abc123;\nb");

        Assert.Equal("a\n" + SecretScanner.RedactedLine + "\nb", redacted);
    }

    [Fact]
    public void Diff_unificado_mostra_so_o_que_mudou_com_contexto()
    {
        var (diff, truncated) = UnifiedDiff.Create("x.md", "a\nb\nc\nd\ne\nf\ng\n", "a\nb\nc\nD\ne\nf\ng\n");

        Assert.False(truncated);
        Assert.Contains("--- a/x.md", diff);
        Assert.Contains("+++ b/x.md", diff);
        Assert.Contains("-d\n+D", diff.Replace("\r\n", "\n"));
        Assert.Contains("@@ -1,7 +1,7 @@", diff);
    }

    [Fact]
    public void Diff_de_arquivo_novo_parte_de_dev_null()
    {
        var (diff, _) = UnifiedDiff.Create("novo.md", null, "linha\n");

        Assert.Contains("--- /dev/null", diff);
        Assert.Contains("+linha", diff);
    }

    [Fact]
    public void Hash_de_skill_nao_depende_da_ordem_e_inclui_os_caminhos()
    {
        var a = new Dictionary<string, byte[]> { ["b.md"] = [2], ["a.md"] = [1] };
        var b = new Dictionary<string, byte[]> { ["a.md"] = [1], ["b.md"] = [2] };
        var renamed = new Dictionary<string, byte[]> { ["a.md"] = [1], ["c.md"] = [2] };

        Assert.Equal(Hashing.SkillContentHash(a), Hashing.SkillContentHash(b));
        Assert.NotEqual(Hashing.SkillContentHash(a), Hashing.SkillContentHash(renamed));
    }
}
