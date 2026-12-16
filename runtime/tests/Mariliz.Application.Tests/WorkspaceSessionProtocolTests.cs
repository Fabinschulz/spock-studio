using System.Text.Json.Nodes;
using Mariliz.Application.Boot;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.WorkspaceSession;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.WorkspaceSession;

namespace Mariliz.Application.Tests;

public sealed class WorkspaceSessionProtocolTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly EngineSession _session;
    private readonly string _projectId;
    private readonly FakeClock _clock = new() { UtcNow = Now };
    private readonly FileWorkspaceSessionStore _store;

    public WorkspaceSessionProtocolTests()
    {
        var engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        _projectId = engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        _store = new FileWorkspaceSessionStore(_project.DataDir);
        var sessions = new WorkspaceSessionService(engine.Workspace, _store, _clock);
        _session = new EngineSession("test", workspace: engine.Workspace, workspaceSessions: sessions);
    }

    public void Dispose() => _project.Dispose();

    private JsonObject Call(string method, JsonObject parameters) =>
        _session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;

    private JsonObject Result(string method, JsonObject parameters) =>
        Call(method, parameters)["result"]?.AsObject() ?? throw new InvalidOperationException(Call(method, parameters).ToJsonString());

    [Fact]
    public void Os_metodos_da_sessao_sao_anunciados_no_hello()
    {
        var hello = _session.Handle(new JsonObject
        {
            ["v"] = 1, ["kind"] = "request", ["id"] = "h", ["method"] = "engine.hello",
            ["params"] = new JsonObject { ["protocol"] = new JsonArray(1), ["hostVersion"] = "t" }
        }.ToJsonString()).Response["result"]!["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();

        Assert.All(ProtocolMethods.WorkspaceSession, method => Assert.Contains(method, hello));
    }

    [Fact]
    public void Read_sem_arquivo_devolve_sessao_vazia_e_append_persiste_apos_reinicio()
    {
        var empty = Result(ProtocolMethods.WorkspaceSessionRead, new JsonObject { ["projectId"] = _projectId })["session"]!;
        Assert.Equal(WorkspaceSessionContract.Version, empty["contract"]!.GetValue<string>());
        Assert.Equal(0, empty["version"]!.GetValue<int>());
        Assert.Empty(empty["messages"]!.AsArray());
        Assert.Empty(empty["crumbs"]!.AsArray());

        var bootId = BootIds.New();
        var written = Result(ProtocolMethods.WorkspaceSessionAppend, new JsonObject
        {
            ["projectId"] = _projectId,
            ["messages"] = new JsonArray
            {
                new JsonObject { ["role"] = "user", ["text"] = "Quais riscos o projeto tem?" },
                new JsonObject { ["role"] = "assistant", ["text"] = "Revisar os riscos", ["bootId"] = bootId }
            }
        })["session"]!;

        Assert.Equal(1, written["version"]!.GetValue<int>());
        Assert.Equal(2, written["messages"]!.AsArray().Count);

        // Persistência no disco, independente da sessão HTTP do motor.
        var fromDisk = _store.Load(_projectId)!;
        Assert.Equal(2, fromDisk.Messages.Count);
        Assert.Equal("user", fromDisk.Messages[0].Role);
        Assert.Equal(bootId, fromDisk.Messages[1].BootId);
        Assert.Equal("Revisar os riscos", fromDisk.Messages[1].Text);
        Assert.Empty(fromDisk.Crumbs ?? []);

        var again = Result(ProtocolMethods.WorkspaceSessionRead, new JsonObject { ["projectId"] = _projectId })["session"]!;
        Assert.Equal(2, again["messages"]!.AsArray().Count);
    }

    [Fact]
    public void Append_grava_crumb_no_handoff_e_sessao_antiga_sem_crumbs_continua_valida()
    {
        // Sessão antiga só com mensagens (sem campo crumbs no JSON).
        var legacyPath = Path.Combine(_project.DataDir, "projects", _projectId, "sessions", "workspace.json");
        Directory.CreateDirectory(Path.GetDirectoryName(legacyPath)!);
        File.WriteAllText(legacyPath, """
            {
              "contract": "workspace.session.v1",
              "projectId": "PLACEHOLDER",
              "version": 1,
              "updatedAt": "2026-12-13T11:00:00+00:00",
              "messages": [
                {
                  "id": "msg-aaaaaaaaaaaa",
                  "role": "user",
                  "text": "Configurar meu ambiente",
                  "bootId": null,
                  "at": "2026-12-13T11:00:00+00:00"
                }
              ]
            }
            """.Replace("PLACEHOLDER", _projectId, StringComparison.Ordinal));

        var loaded = Result(ProtocolMethods.WorkspaceSessionRead, new JsonObject { ["projectId"] = _projectId })["session"]!;
        Assert.Single(loaded["messages"]!.AsArray());
        Assert.Empty(loaded["crumbs"]!.AsArray());

        var bootId = BootIds.New();
        var withCrumb = Result(ProtocolMethods.WorkspaceSessionAppend, new JsonObject
        {
            ["projectId"] = _projectId,
            ["crumbs"] = new JsonArray
            {
                new JsonObject { ["route"] = "/configurar", ["label"] = "Configurar o ambiente", ["bootId"] = bootId }
            }
        })["session"]!;

        Assert.Equal(2, withCrumb["version"]!.GetValue<int>());
        var crumb = Assert.Single(withCrumb["crumbs"]!.AsArray())!.AsObject();
        Assert.Equal("/configurar", crumb["route"]!.GetValue<string>());
        Assert.Equal("Configurar o ambiente", crumb["label"]!.GetValue<string>());
        Assert.Equal(bootId, crumb["bootId"]!.GetValue<string>());
        Assert.Equal(Now, crumb["at"]!.GetValue<DateTimeOffset>());

        var fromDisk = _store.Load(_projectId)!;
        Assert.Single(fromDisk.Crumbs);
        Assert.Equal("/configurar", fromDisk.Crumbs[0].Route);
    }

    [Fact]
    public void Append_nao_empilha_o_mesmo_atalho_de_tela_duas_vezes()
    {
        object Crumb(string route, string label) => new JsonObject { ["route"] = route, ["label"] = label, ["bootId"] = BootIds.New() };
        void Add(string route, string label) => Result(ProtocolMethods.WorkspaceSessionAppend, new JsonObject
        {
            ["projectId"] = _projectId,
            ["crumbs"] = new JsonArray { (JsonNode)Crumb(route, label) }
        });

        Add("/integracoes", "Abrir Serviços");
        Add("/configurar", "Configurar o ambiente");
        Add("/integracoes", "Abrir Serviços");

        var crumbs = _store.Load(_projectId)!.Crumbs;
        Assert.Equal(["/configurar", "/integracoes"], crumbs.Select(crumb => crumb.Route));
    }

    [Fact]
    public void Read_nao_devolve_atalhos_repetidos_gravados_antes_da_deduplicacao()
    {
        var legacyPath = Path.Combine(_project.DataDir, "projects", _projectId, "sessions", "workspace.json");
        Directory.CreateDirectory(Path.GetDirectoryName(legacyPath)!);
        File.WriteAllText(legacyPath, """
            {
              "contract": "workspace.session.v1",
              "projectId": "PLACEHOLDER",
              "version": 3,
              "updatedAt": "2026-12-14T11:00:00+00:00",
              "messages": [],
              "crumbs": [
                { "route": "/integracoes", "label": "Abrir Serviços", "bootId": "boot-aaaaaaaaaaaa", "at": "2026-12-14T10:00:00+00:00" },
                { "route": "/configurar", "label": "Configurar o ambiente", "bootId": "boot-bbbbbbbbbbbb", "at": "2026-12-14T10:30:00+00:00" },
                { "route": "/integracoes", "label": "Abrir Serviços", "bootId": "boot-cccccccccccc", "at": "2026-12-14T11:00:00+00:00" }
              ]
            }
            """.Replace("PLACEHOLDER", _projectId, StringComparison.Ordinal));

        var crumbs = Result(ProtocolMethods.WorkspaceSessionRead, new JsonObject { ["projectId"] = _projectId })["session"]!["crumbs"]!.AsArray();

        Assert.Equal(["/configurar", "/integracoes"], crumbs.Select(crumb => crumb!["route"]!.GetValue<string>()));
        Assert.Equal("boot-cccccccccccc", crumbs[1]!["bootId"]!.GetValue<string>());
    }

    [Fact]
    public void Append_grava_refs_de_anexo_sem_bytes_e_sessao_antiga_sem_attachments_continua_valida()
    {
        var legacyPath = Path.Combine(_project.DataDir, "projects", _projectId, "sessions", "workspace.json");
        Directory.CreateDirectory(Path.GetDirectoryName(legacyPath)!);
        File.WriteAllText(legacyPath, """
            {
              "contract": "workspace.session.v1",
              "projectId": "PLACEHOLDER",
              "version": 1,
              "updatedAt": "2026-12-13T11:00:00+00:00",
              "messages": [
                {
                  "id": "msg-bbbbbbbbbbbb",
                  "role": "user",
                  "text": "Sem anexos",
                  "bootId": null,
                  "at": "2026-12-13T11:00:00+00:00"
                }
              ]
            }
            """.Replace("PLACEHOLDER", _projectId, StringComparison.Ordinal));

        var loaded = Result(ProtocolMethods.WorkspaceSessionRead, new JsonObject { ["projectId"] = _projectId })["session"]!;
        Assert.Empty(loaded["messages"]![0]!["attachments"]!.AsArray());

        var written = Result(ProtocolMethods.WorkspaceSessionAppend, new JsonObject
        {
            ["projectId"] = _projectId,
            ["messages"] = new JsonArray
            {
                new JsonObject
                {
                    ["role"] = "user",
                    ["text"] = "Com este PDF",
                    ["attachments"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["name"] = "escopo.pdf",
                            ["mediaType"] = "application/pdf",
                            ["byteLength"] = 2048
                        }
                    }
                }
            }
        })["session"]!;

        var message = written["messages"]!.AsArray().Last()!.AsObject();
        var attachment = Assert.Single(message["attachments"]!.AsArray())!.AsObject();
        Assert.StartsWith("att-", attachment["id"]!.GetValue<string>());
        Assert.Equal("escopo.pdf", attachment["name"]!.GetValue<string>());
        Assert.Equal("application/pdf", attachment["mediaType"]!.GetValue<string>());
        Assert.Equal(2048, attachment["byteLength"]!.GetValue<long>());

        var fromDisk = _store.Load(_projectId)!;
        Assert.Single(fromDisk.Messages[^1].Attachments);
        Assert.Equal("escopo.pdf", fromDisk.Messages[^1].Attachments[0].Name);
    }

    [Fact]
    public void Append_recusa_anexo_em_assistente_e_nome_com_caminho()
    {
        var assistant = Call(ProtocolMethods.WorkspaceSessionAppend, new JsonObject
        {
            ["projectId"] = _projectId,
            ["messages"] = new JsonArray
            {
                new JsonObject
                {
                    ["role"] = "assistant",
                    ["text"] = "ok",
                    ["bootId"] = BootIds.New(),
                    ["attachments"] = new JsonArray { new JsonObject { ["name"] = "x.txt" } }
                }
            }
        });
        var pathName = Call(ProtocolMethods.WorkspaceSessionAppend, new JsonObject
        {
            ["projectId"] = _projectId,
            ["messages"] = new JsonArray
            {
                new JsonObject
                {
                    ["role"] = "user",
                    ["text"] = "x",
                    ["attachments"] = new JsonArray { new JsonObject { ["name"] = "../segredo.txt" } }
                }
            }
        });

        Assert.Equal("SESSION_INVALID", assistant["error"]!["code"]!.GetValue<string>());
        Assert.Equal("SESSION_INVALID", pathName["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public void Append_recusa_papel_invalido_usuario_com_bootId_e_rota_invalida()
    {
        var role = Call(ProtocolMethods.WorkspaceSessionAppend, new JsonObject
        {
            ["projectId"] = _projectId,
            ["messages"] = new JsonArray { new JsonObject { ["role"] = "system", ["text"] = "x" } }
        });
        var userBoot = Call(ProtocolMethods.WorkspaceSessionAppend, new JsonObject
        {
            ["projectId"] = _projectId,
            ["messages"] = new JsonArray
            {
                new JsonObject { ["role"] = "user", ["text"] = "oi", ["bootId"] = BootIds.New() }
            }
        });
        var badRoute = Call(ProtocolMethods.WorkspaceSessionAppend, new JsonObject
        {
            ["projectId"] = _projectId,
            ["crumbs"] = new JsonArray
            {
                new JsonObject { ["route"] = "configurar", ["label"] = "Configurar" }
            }
        });

        Assert.Equal("SESSION_INVALID", role["error"]!["code"]!.GetValue<string>());
        Assert.Equal("SESSION_INVALID", userBoot["error"]!["code"]!.GetValue<string>());
        Assert.Equal("SESSION_INVALID", badRoute["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public void Conversas_novas_ficam_separadas_da_padrao_e_aparecem_na_lista()
    {
        Result(ProtocolMethods.WorkspaceSessionAppend, new JsonObject
        {
            ["projectId"] = _projectId,
            ["messages"] = new JsonArray { new JsonObject { ["role"] = "user", ["text"] = "Quais riscos o projeto tem?" } }
        });
        _clock.UtcNow = Now.AddMinutes(5);
        var created = Result(ProtocolMethods.WorkspaceSessionCreate, new JsonObject { ["projectId"] = _projectId })["session"]!;
        var sessionId = created["sessionId"]!.GetValue<string>();
        Assert.Matches("^ses-[0-9a-f]{12}$", sessionId);

        _clock.UtcNow = Now.AddMinutes(10);
        var written = Result(ProtocolMethods.WorkspaceSessionAppend, new JsonObject
        {
            ["projectId"] = _projectId,
            ["sessionId"] = sessionId,
            ["messages"] = new JsonArray { new JsonObject { ["role"] = "user", ["text"] = "Como subir o ambiente\nlocal?" } }
        })["session"]!;
        Assert.Single(written["messages"]!.AsArray());
        Assert.Single(_store.Load(_projectId)!.Messages);

        var list = Result(ProtocolMethods.WorkspaceSessionList, new JsonObject { ["projectId"] = _projectId })["sessions"]!.AsArray();
        Assert.Equal([sessionId, WorkspaceSessionIds.Default], list.Select(item => item!["sessionId"]!.GetValue<string>()));
        // Sem nome dado, o título é o primeiro pedido numa linha só.
        Assert.Equal("Como subir o ambiente local?", list[0]!["title"]!.GetValue<string>());
        Assert.False(list[0]!["named"]!.GetValue<bool>());
        Assert.Equal(1, list[0]!["messageCount"]!.GetValue<int>());
    }

    [Fact]
    public void Renomear_arquivar_buscar_e_excluir()
    {
        var sessionId = Result(ProtocolMethods.WorkspaceSessionCreate, new JsonObject { ["projectId"] = _projectId, ["title"] = "Riscos" })["session"]!["sessionId"]!.GetValue<string>();
        Result(ProtocolMethods.WorkspaceSessionAppend, new JsonObject
        {
            ["projectId"] = _projectId,
            ["sessionId"] = sessionId,
            ["messages"] = new JsonArray { new JsonObject { ["role"] = "user", ["text"] = "O prazo da migração preocupa." } }
        });

        var renamed = Result(ProtocolMethods.WorkspaceSessionRename, new JsonObject
        {
            ["projectId"] = _projectId, ["sessionId"] = sessionId, ["title"] = "  Riscos   da migração "
        })["session"]!;
        Assert.Equal("Riscos da migração", renamed["title"]!.GetValue<string>());

        List<string> Ids(JsonObject parameters)
        {
            parameters["projectId"] = _projectId;
            return Result(ProtocolMethods.WorkspaceSessionList, parameters)["sessions"]!.AsArray()
                .Select(item => item!["sessionId"]!.GetValue<string>()).ToList();
        }

        Assert.Equal([sessionId], Ids(new JsonObject { ["query"] = "PRAZO" }));
        Assert.Equal([sessionId], Ids(new JsonObject { ["query"] = "migração" }));
        Assert.Empty(Ids(new JsonObject { ["query"] = "banco" }));

        Result(ProtocolMethods.WorkspaceSessionArchive, new JsonObject { ["projectId"] = _projectId, ["sessionId"] = sessionId });
        Assert.Empty(Ids(new JsonObject()));
        Assert.Equal([sessionId], Ids(new JsonObject { ["includeArchived"] = true }));
        Result(ProtocolMethods.WorkspaceSessionArchive, new JsonObject { ["projectId"] = _projectId, ["sessionId"] = sessionId, ["archived"] = false });
        Assert.Equal([sessionId], Ids(new JsonObject()));

        var deleted = Result(ProtocolMethods.WorkspaceSessionDelete, new JsonObject { ["projectId"] = _projectId, ["sessionId"] = sessionId });
        Assert.True(deleted["deleted"]!.GetValue<bool>());
        Assert.Empty(Ids(new JsonObject { ["includeArchived"] = true }));
        var gone = Call(ProtocolMethods.WorkspaceSessionRead, new JsonObject { ["projectId"] = _projectId, ["sessionId"] = sessionId });
        Assert.Equal("SESSION_NOT_FOUND", gone["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public void Id_de_conversa_que_vira_caminho_e_recusado()
    {
        var traversal = Call(ProtocolMethods.WorkspaceSessionRead, new JsonObject { ["projectId"] = _projectId, ["sessionId"] = "../../outro" });
        var longTitle = Call(ProtocolMethods.WorkspaceSessionCreate, new JsonObject { ["projectId"] = _projectId, ["title"] = new string('a', 81) });

        Assert.Equal("SESSION_INVALID", traversal["error"]!["code"]!.GetValue<string>());
        Assert.Equal("SESSION_INVALID", longTitle["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public void Arquivo_antigo_sem_id_de_conversa_continua_sendo_a_padrao()
    {
        var folder = Path.Combine(_project.DataDir, "projects", _projectId, "sessions");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "workspace.json"), $$"""
            {"contract":"workspace.session.v1","projectId":"{{_projectId}}","version":3,"updatedAt":"2026-12-01T10:00:00+00:00",
             "messages":[{"id":"msg-000000000001","role":"user","text":"Pedido antigo","at":"2026-12-01T10:00:00+00:00"}]}
            """);

        var session = Result(ProtocolMethods.WorkspaceSessionRead, new JsonObject { ["projectId"] = _projectId })["session"]!;
        var list = Result(ProtocolMethods.WorkspaceSessionList, new JsonObject { ["projectId"] = _projectId })["sessions"]!.AsArray();

        Assert.Equal(WorkspaceSessionIds.Default, session["sessionId"]!.GetValue<string>());
        Assert.Equal("Pedido antigo", Assert.Single(list)!["title"]!.GetValue<string>());
    }
}
