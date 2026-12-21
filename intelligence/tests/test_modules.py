"""O módulo de um arquivo vindo do manifesto do projeto (``knowledge.modules`` e a camada ``manifest``) e o sinal de corte de arestas
(``MAX_EDGES``): da leitura de cada manifesto até o mapa e a consulta, pelo índice."""

import sqlite3
import tempfile
import unittest

import _paths  # noqa: F401

from knowledge import extract as layers
from knowledge import graph, modules, store, structure
from knowledge import index as rag
from knowledge.extract import manifest
from knowledge.extract.dart import DartExtractor

_PROJECT = "p-0123456789ab"


def _source(path: str, text: str) -> dict:
    return {"path": path, "hash": format(abs(hash(path + text)), "x").rjust(64, "0")[:64], "text": text}


def _provides(path: str, text: str) -> list[tuple[str, str]]:
    return [row for row in layers.extract(path, text).provides if row[0].startswith("manifest:")]


def _package(name: str | None = None, **extra) -> str:
    import json

    return json.dumps({**({"name": name} if name else {}), **extra})


_CS = "namespace X;\npublic class {0} {{ }}\n"


class ManifestReading(unittest.TestCase):
    def test_csproj_usa_o_nome_do_arquivo(self) -> None:
        self.assertEqual([(manifest.MODULE, "Shop.Api")], _provides("src/Shop.Api/Shop.Api.csproj", "<Project Sdk='Microsoft.NET.Sdk.Web' />"))

    def test_csproj_usa_o_assembly_name_quando_e_simples(self) -> None:
        text = "<Project><PropertyGroup><AssemblyName>Loja.Servico</AssemblyName></PropertyGroup></Project>"
        self.assertEqual([(manifest.MODULE, "Loja.Servico")], _provides("src/Api/Api.csproj", text))

    def test_csproj_ignora_assembly_name_com_propriedade_do_msbuild(self) -> None:
        text = "<Project><PropertyGroup><AssemblyName>$(Company).Api</AssemblyName></PropertyGroup></Project>"
        self.assertEqual([(manifest.MODULE, "Api")], _provides("src/Api/Api.csproj", text))

    def test_csproj_ilegivel_ainda_oferece_o_nome_do_arquivo(self) -> None:
        self.assertEqual([(manifest.MODULE, "Api")], _provides("src/Api/Api.csproj", "<Project><<< nao e xml"))

    def test_package_json_oferece_nome_e_workspaces(self) -> None:
        text = _package("monorepo", workspaces=["packages/*", "./apps/web/", "!packages/legado"])
        self.assertEqual(
            [(manifest.MODULE, "monorepo"), (manifest.WORKSPACE, "packages/*"), (manifest.WORKSPACE, "apps/web"), (manifest.WORKSPACE, "!packages/legado")],
            _provides("package.json", text),
        )

    def test_package_json_aceita_workspaces_como_objeto_e_pacote_com_escopo(self) -> None:
        text = _package("@acme/raiz", workspaces={"packages": ["pacotes/*"]})
        self.assertEqual([(manifest.MODULE, "@acme/raiz"), (manifest.WORKSPACE, "pacotes/*")], _provides("package.json", text))

    def test_package_json_sem_nome_nao_oferece_modulo(self) -> None:
        self.assertEqual([], _provides("dist/package.json", '{"type": "module"}'))

    def test_package_json_ilegivel_ou_de_outro_formato_nao_oferece_nada(self) -> None:
        self.assertEqual([], _provides("a/package.json", "{ nao e json"))
        self.assertEqual([], _provides("a/package.json", "[1, 2]"))
        self.assertEqual([], _provides("a/package.json", _package("x" * 200)))
        self.assertEqual([], _provides("a/package.json", _package(".")))

    def test_workspace_que_sai_da_pasta_ou_nao_e_texto_fica_de_fora(self) -> None:
        text = _package("p", workspaces=["../fora", "/abs", 3, "", "ok/*"])
        self.assertEqual([(manifest.MODULE, "p"), (manifest.WORKSPACE, "ok/*")], _provides("a/package.json", text))

    def test_pnpm_workspace_oferece_os_padroes(self) -> None:
        text = "# comentario\npackages:\n  - 'apps/*'\n  - \"libs/**\"\n  - '!libs/velho'\ncatalog:\n  - nao\n"
        self.assertEqual(
            [(manifest.WORKSPACE, "apps/*"), (manifest.WORKSPACE, "libs/**"), (manifest.WORKSPACE, "!libs/velho")],
            _provides("pnpm-workspace.yaml", text),
        )

    def test_pubspec_pyproject_e_setup_cfg(self) -> None:
        self.assertEqual([(manifest.MODULE, "meu_app")], _provides("apps/m/pubspec.yaml", "name: meu_app\nversion: 1.0.0\n"))
        self.assertEqual([(manifest.MODULE, "servico")], _provides("py/pyproject.toml", '[build-system]\nrequires = ["x"]\n\n[project]\nname = "servico"\n'))
        self.assertEqual([(manifest.MODULE, "poetica")], _provides("py/pyproject.toml", '[tool.poetry]\nname = "poetica"\n'))
        self.assertEqual([(manifest.MODULE, "padrao")], _provides("py/pyproject.toml", '[tool.poetry]\nname = "poetica"\n[project]\nname = "padrao"\n'))
        self.assertEqual([(manifest.MODULE, "antigo")], _provides("py/setup.cfg", "[metadata]\nname = antigo\nversion = 1\n"))
        self.assertEqual([], _provides("py/setup.cfg", "[options]\nname = nao\n"))
        self.assertEqual([], _provides("py/pyproject.toml", "[project\nname = "))

    def test_arquivo_que_nao_e_manifesto_nao_oferece_nada(self) -> None:
        self.assertEqual([], _provides("src/app.ts", "export const x = 1;"))
        self.assertEqual([], _provides("docs/package.json.md", "# nome"))
        self.assertIsNone(manifest.kind_of(".csproj"))


class FolderRule(unittest.TestCase):
    def test_a_regra_de_pasta_de_sempre(self) -> None:
        self.assertEqual("", modules.folder_module("README.md"))
        self.assertEqual("docs", modules.folder_module("docs/a.md"))
        self.assertEqual("src", modules.folder_module("src/a.ts"))
        self.assertEqual("src/loja", modules.folder_module("src/loja/a.ts"))
        self.assertEqual("packages/ui", modules.folder_module("packages/ui/src/a.ts"))
        self.assertEqual("tests", modules.folder_module("tests/Shop.Tests/A.cs"))


def _map(*rows: tuple[str, str, str]) -> modules.ModuleMap:
    return modules.ModuleMap.from_rows(list(rows))


class NearestManifest(unittest.TestCase):
    def test_o_manifesto_mais_proximo_acima_do_arquivo_vence(self) -> None:
        found = _map(
            ("apps/web/package.json", manifest.MODULE, "web"),
            ("apps/web/packages/ui/package.json", manifest.MODULE, "ui"),
        )
        self.assertEqual("web", found.module_of("apps/web/src/a.ts"))
        self.assertEqual("ui", found.module_of("apps/web/packages/ui/src/a.ts"))
        self.assertEqual("ui", found.module_of("apps/web/packages/ui/package.json"))

    def test_sem_manifesto_acima_vale_a_regra_de_pasta(self) -> None:
        found = _map(("apps/web/package.json", manifest.MODULE, "web"))
        self.assertEqual("docs", found.module_of("docs/a.md"))
        self.assertEqual("src/loja", found.module_of("src/loja/a.ts"))
        self.assertEqual("", found.module_of("LEIAME.md"))

    def test_manifesto_na_raiz_nao_da_modulo(self) -> None:
        found = _map(("package.json", manifest.MODULE, "app"), ("Shop.csproj", manifest.MODULE, "Shop"))
        self.assertEqual("src/loja", found.module_of("src/loja/a.ts"))
        self.assertEqual("", found.module_of("package.json"))

    def test_documento_do_motor_usa_so_a_regra_de_pasta(self) -> None:
        found = _map(("run/package.json", manifest.MODULE, "x"))
        self.assertEqual("@run", found.module_of("@run/1/a.md"))

    def test_mais_de_um_manifesto_na_pasta_vale_a_ordem_dos_tipos(self) -> None:
        found = _map(
            ("srv/package.json", manifest.MODULE, "pacote"),
            ("srv/Servico.csproj", manifest.MODULE, "Servico"),
            ("srv/setup.cfg", manifest.MODULE, "cfg"),
        )
        self.assertEqual("Servico", found.module_of("srv/a.cs"))

    def test_nome_repetido_em_pastas_diferentes_leva_a_pasta(self) -> None:
        found = _map(("legado/Api/Api.csproj", manifest.MODULE, "Api"), ("novo/Api/Api.csproj", manifest.MODULE, "Api"), ("x/Z/Z.csproj", manifest.MODULE, "Z"))
        self.assertEqual("Api (legado/Api)", found.module_of("legado/Api/a.cs"))
        self.assertEqual("Api (novo/Api)", found.module_of("novo/Api/a.cs"))
        self.assertEqual("Z", found.module_of("x/Z/a.cs"))

    def test_package_json_fora_dos_padroes_do_workspace_nao_e_fronteira(self) -> None:
        found = _map(
            ("package.json", manifest.WORKSPACE, "packages/*"),
            ("packages/a/package.json", manifest.MODULE, "a"),
            ("packages/a/exemplos/x/package.json", manifest.MODULE, "exemplo"),
            ("tools/solto/package.json", manifest.MODULE, "solto"),
        )
        self.assertEqual("a", found.module_of("packages/a/src/i.ts"))
        # O exemplo está dentro de packages/a mas o padrão ``packages/*`` não o alcança: o pacote dono continua valendo.
        self.assertEqual("a", found.module_of("packages/a/exemplos/x/i.ts"))
        # ``tools/solto`` também não é do workspace.
        self.assertEqual("tools", found.module_of("tools/solto/i.ts"))

    def test_pnpm_workspace_e_a_negacao(self) -> None:
        found = _map(
            ("web/pnpm-workspace.yaml", manifest.WORKSPACE, "libs/**"),
            ("web/pnpm-workspace.yaml", manifest.WORKSPACE, "!libs/velho"),
            ("web/package.json", manifest.MODULE, "web"),
            ("web/libs/novo/package.json", manifest.MODULE, "novo"),
            ("web/libs/velho/package.json", manifest.MODULE, "velho"),
            ("web/libs/grupo/interno/package.json", manifest.MODULE, "interno"),
        )
        self.assertEqual("novo", found.module_of("web/libs/novo/a.ts"))
        self.assertEqual("web", found.module_of("web/libs/velho/a.ts"))
        self.assertEqual("interno", found.module_of("web/libs/grupo/interno/a.ts"))

    def test_a_assinatura_muda_quando_o_conjunto_de_manifestos_muda(self) -> None:
        base = _map(("a/package.json", manifest.MODULE, "a"))
        self.assertEqual(base.signature, _map(("a/package.json", manifest.MODULE, "a")).signature)
        self.assertNotEqual(base.signature, _map(("a/package.json", manifest.MODULE, "b")).signature)
        self.assertNotEqual(base.signature, _map(("a/package.json", manifest.MODULE, "a"), ("a/package.json", manifest.WORKSPACE, "x/*")).signature)


def _sync(files: dict[str, str], root: str) -> dict:
    return rag.sync(root, _PROJECT, [_source(path, text) for path, text in files.items()])


def _query(root: str, sql: str, *params) -> list:
    with store.session(store.index_file(root, _PROJECT)) as conn:
        return conn.execute(sql, params).fetchall()


def _module_of(root: str) -> dict[str, str]:
    return dict(_query(root, "SELECT path, module FROM documents"))


class ModulesInTheIndex(unittest.TestCase):
    def _root(self) -> str:
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        return directory.name

    def test_dois_projetos_csharp_viram_dois_modulos_e_o_mapa_liga_um_ao_outro(self) -> None:
        root = self._root()
        _sync({
            "src/Shop.Domain/Shop.Domain.csproj": "<Project Sdk='Microsoft.NET.Sdk' />",
            "src/Shop.Domain/Pedido.cs": "namespace Shop.Domain;\npublic class Pedido { }\n",
            "src/Shop.Api/Shop.Api.csproj": "<Project Sdk='Microsoft.NET.Sdk.Web' />",
            "src/Shop.Api/Controle.cs": "using Shop.Domain;\nnamespace Shop.Api;\npublic class Controle { Pedido p; }\n",
        }, root)

        found = _module_of(root)
        self.assertEqual("Shop.Domain", found["src/Shop.Domain/Pedido.cs"])
        self.assertEqual("Shop.Domain", found["src/Shop.Domain/Shop.Domain.csproj"])
        self.assertEqual("Shop.Api", found["src/Shop.Api/Controle.cs"])
        overview = graph.snapshot(root, _PROJECT)
        self.assertEqual({"Shop.Api", "Shop.Domain"}, {item["id"] for item in overview["modules"]})
        self.assertEqual([("Shop.Api", "Shop.Domain", "uses")], [(link["source"], link["target"], link["kind"]) for link in overview["links"]])
        detail = graph.snapshot(root, _PROJECT, "Shop.Api")
        self.assertEqual(["src/Shop.Api/Controle.cs", "src/Shop.Api/Shop.Api.csproj"], sorted(item["path"] for item in detail["files"]))
        self.assertEqual([("src/Shop.Api/Controle.cs", "Shop.Domain", "uses", "out")], [
            (item["file"], item["module"], item["kind"], item["direction"]) for item in detail["external"]
        ])

    def test_o_modulo_do_no_e_o_do_documento(self) -> None:
        root = self._root()
        _sync({
            "src/Shop.Domain/Shop.Domain.csproj": "<Project />",
            "src/Shop.Domain/Pedido.cs": "namespace Shop.Domain;\npublic class Pedido { }\n",
            "docs/leia.md": "# Leia\n",
        }, root)

        nodes = _query(root, "SELECT file, module_id FROM nodes ORDER BY file, id")
        documents = _module_of(root)
        self.assertTrue(nodes)
        self.assertTrue(all(documents[file] == module for file, module in nodes))
        self.assertIn(("src/Shop.Domain/Pedido.cs", "Shop.Domain"), nodes)

    def test_monorrepo_com_package_json_por_pacote_e_workspaces(self) -> None:
        root = self._root()
        _sync({
            "package.json": _package("monorepo", workspaces=["packages/*"]),
            "packages/ui/package.json": _package("@acme/ui"),
            "packages/ui/src/botao.ts": "export const botao = 1;\n",
            "packages/app/package.json": _package("@acme/app"),
            "packages/app/src/tela.ts": "import { botao } from '../../ui/src/botao';\nexport const tela = botao;\n",
            "packages/app/exemplos/demo/package.json": _package("demo"),
            "packages/app/exemplos/demo/index.ts": "export const demo = 1;\n",
            "docs/guia.md": "# guia\n",
            "package-extra.ts": "export const x = 1;\n",
        }, root)

        found = _module_of(root)
        self.assertEqual("@acme/ui", found["packages/ui/src/botao.ts"])
        self.assertEqual("@acme/app", found["packages/app/src/tela.ts"])
        # O exemplo não é um pacote do workspace (``packages/*`` não alcança ``packages/app/exemplos/demo``).
        self.assertEqual("@acme/app", found["packages/app/exemplos/demo/index.ts"])
        self.assertEqual("docs", found["docs/guia.md"])
        # O manifesto da raiz não vira um módulo do projeto inteiro: os arquivos soltos seguem a regra de pasta.
        self.assertEqual("", found["package-extra.ts"])
        self.assertEqual("", found["package.json"])
        overview = graph.snapshot(root, _PROJECT)
        self.assertEqual([("@acme/app", "@acme/ui", "imports")], [(link["source"], link["target"], link["kind"]) for link in overview["links"]])

    def test_sem_manifesto_o_modulo_e_o_de_sempre(self) -> None:
        root = self._root()
        files = {
            "src/loja/a.ts": "export const a = 1;\n",
            "src/b.ts": "export const b = 1;\n",
            "web/src/c.ts": "export const c = 1;\n",
            "packages/x/y/d.ts": "export const d = 1;\n",
            "LEIAME.md": "# oi\n",
            "scripts/limpa.sh": "echo ok\n",
        }
        _sync(files, root)

        self.assertEqual({path: modules.folder_module(path) for path in files}, _module_of(root))
        self.assertEqual(
            {"src/loja", "src", "web/src", "packages/x", ".", "scripts"}, {item["id"] for item in graph.snapshot(root, _PROJECT)["modules"]}
        )

    def test_manifesto_malformado_nao_derruba_o_sync_e_o_arquivo_cai_na_regra_de_pasta(self) -> None:
        root = self._root()
        stats = rag.sync(root, _PROJECT, [
            _source("apps/x/package.json", "{ isto nao e json"),
            _source("apps/x/a.ts", "export const a = 1;\n"),
            _source("apps/y/y.csproj", "\x01\x02 <<< lixo"),
            _source("apps/y/B.cs", _CS.format("B")),
            _source("apps/z/pyproject.toml", "[project\nname = \n"),
            _source("apps/z/c.py", "x = 1\n"),
            _source("apps/w/pubspec.yaml", "\t: : :\n"),
            _source("apps/w/lib/w.dart", "class W {}\n"),
        ])

        self.assertTrue(stats["valid"])
        found = _module_of(root)
        self.assertEqual("apps/x", found["apps/x/a.ts"])
        self.assertEqual("y", found["apps/y/B.cs"])
        self.assertEqual("apps/z", found["apps/z/c.py"])
        self.assertEqual("apps/w", found["apps/w/lib/w.dart"])

    def test_manifesto_indexado_depois_refaz_o_modulo_de_quem_ja_estava_no_indice(self) -> None:
        root = self._root()
        code = {"svc/Core/A.cs": _CS.format("A"), "svc/Core/B.cs": _CS.format("B"), "svc/Other/C.cs": _CS.format("C")}
        _sync(code, root)
        self.assertEqual({"svc"}, set(_module_of(root).values()))

        _sync({**code, "svc/Core/Core.csproj": "<Project />"}, root)

        found = _module_of(root)
        self.assertEqual(("Core", "Core", "svc"), (found["svc/Core/A.cs"], found["svc/Core/B.cs"], found["svc/Other/C.cs"]))
        self.assertEqual("Core", _query(root, "SELECT module_id FROM nodes WHERE file = ? AND kind = 'file'", "svc/Core/A.cs")[0][0])

    def test_o_resultado_nao_depende_da_ordem_em_que_os_arquivos_chegam(self) -> None:
        files = {
            "a/pkg/package.json": _package("pkg"),
            "a/pkg/x.ts": "export const x = 1;\n",
            "b/Lib/Lib.csproj": "<Project />",
            "b/Lib/y.cs": _CS.format("Y"),
            "c/z.ts": "export const z = 1;\n",
        }
        first, second = self._root(), self._root()
        _sync(files, first)
        _sync(dict(reversed(list(files.items()))), second)

        self.assertEqual(_module_of(first), _module_of(second))
        self.assertEqual("pkg", _module_of(first)["a/pkg/x.ts"])

    def test_editar_o_nome_do_manifesto_muda_o_modulo_e_remover_volta_para_a_pasta(self) -> None:
        root = self._root()
        files = {"web/package.json": _package("um"), "web/a.ts": "export const a = 1;\n", "web/sub/b.ts": "export const b = 1;\n"}
        _sync(files, root)
        self.assertEqual({"um"}, set(_module_of(root).values()))

        _sync({**files, "web/package.json": _package("dois")}, root)
        self.assertEqual({"dois"}, set(_module_of(root).values()))

        stats = rag.sync(root, _PROJECT, [_source(path, text) for path, text in files.items() if path != "web/package.json"])
        self.assertTrue(stats["valid"])
        self.assertEqual({"web/a.ts": "web", "web/sub/b.ts": "web/sub"}, _module_of(root))
        self.assertEqual({"web", "web/sub"}, {module for (module,) in _query(root, "SELECT module_id FROM nodes")})

    def test_editar_o_manifesto_sem_mudar_o_que_ele_declara_nao_mexe_nos_outros(self) -> None:
        root = self._root()
        files = {"web/package.json": _package("um"), "web/a.ts": "export const a = 1;\n"}
        _sync(files, root)
        before = {path: (version, at) for path, version, at in _query(root, "SELECT path, version, indexed_at FROM documents")}

        _sync({**files, "web/package.json": _package("um", version="2.0.0")}, root)

        after = {path: (version, at) for path, version, at in _query(root, "SELECT path, version, indexed_at FROM documents")}
        self.assertEqual(2, after["web/package.json"][0])
        self.assertEqual(before["web/a.ts"], after["web/a.ts"])
        self.assertEqual("um", _module_of(root)["web/a.ts"])

    def test_o_modulo_chega_ao_trecho_da_busca(self) -> None:
        root = self._root()
        _sync({"src/Shop.Api/Shop.Api.csproj": "<Project />", "src/Shop.Api/Controle.cs": "namespace Shop.Api;\npublic class Controle { }\n"}, root)

        hits = rag.symbols(root, _PROJECT, ["controle"])

        self.assertEqual(["Shop.Api"], [hit["module"] for hit in hits])

    def test_o_esquema_oito_antigo_e_recriado_com_a_coluna_do_corte(self) -> None:
        root = self._root()
        path = store.index_file(root, _PROJECT)
        path.parent.mkdir(parents=True)
        old = sqlite3.connect(path)
        old.executescript(
            "CREATE TABLE documents (path TEXT PRIMARY KEY, content_hash TEXT NOT NULL, version INTEGER NOT NULL, language TEXT NOT NULL, "
            "module TEXT NOT NULL, indexed_at TEXT NOT NULL, technologies TEXT NOT NULL DEFAULT ''); PRAGMA user_version = 8;"
        )
        old.close()

        _sync({"a/x.ts": "export const x = 1;\n"}, root)

        self.assertEqual(10, store.SCHEMA_VERSION)
        self.assertIn("edges_dropped", [row[1] for row in _query(root, "PRAGMA table_info(documents)")])


def _many_imports(count: int) -> str:
    return "".join(f"import {{ v{i} }} from 'pacote{i}';\n" for i in range(count)) + "export const x = 1;\n"


class EdgeCut(unittest.TestCase):
    def _root(self) -> str:
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        return directory.name

    def test_o_extrator_conta_as_arestas_que_o_corte_tirou(self) -> None:
        self.assertEqual(0, structure.extract("a.ts", _many_imports(structure.MAX_EDGES - 1)).dropped)
        self.assertEqual(0, structure.extract("a.ts", _many_imports(structure.MAX_EDGES)).dropped)
        found = structure.extract("a.ts", _many_imports(structure.MAX_EDGES + 37))
        self.assertEqual(37, found.dropped)
        self.assertEqual(structure.MAX_EDGES, len(found.edges))

    def test_a_uniao_das_camadas_soma_o_que_cada_uma_cortou(self) -> None:
        found = layers.extract("a.ts", _many_imports(structure.MAX_EDGES + 37))
        self.assertEqual((37, structure.MAX_EDGES), (found.dropped, len(found.edges)))

    def test_o_corte_do_conjunto_de_uma_camada_sem_corte_proprio_tambem_conta(self) -> None:
        text = "".join(f"import 'package:app/f{i}.dart';\n" for i in range(structure.MAX_EDGES + 25))
        found = layers.extract("lib/main.dart", text, (DartExtractor(),))
        self.assertEqual((25, structure.MAX_EDGES), (found.dropped, len(found.edges)))

    def test_o_sinal_fica_no_indice_e_aparece_nas_consultas(self) -> None:
        root = self._root()
        stats = rag.sync(root, _PROJECT, [
            _source("web/src/gerado.ts", _many_imports(structure.MAX_EDGES + 50)),
            _source("web/src/normal.ts", _many_imports(3)),
            _source("web/src/exato.ts", _many_imports(structure.MAX_EDGES)),
        ])

        self.assertEqual(1, stats["edgesCut"])
        self.assertEqual({"web/src/gerado.ts": 50}, graph.cuts(root, _PROJECT, ["web/src/gerado.ts", "web/src/normal.ts", "web/src/exato.ts", "fora.ts"]))
        summary = graph.summary(root, _PROJECT)
        self.assertEqual((1, 50), (summary["edgesCut"], summary["edgesDropped"]))
        overview = {item["id"]: item for item in graph.snapshot(root, _PROJECT)["modules"]}
        self.assertEqual(1, overview["web/src"]["edgesCut"])
        files = {item["path"]: item["edgesDropped"] for item in graph.snapshot(root, _PROJECT, "web/src")["files"]}
        self.assertEqual({"web/src/gerado.ts": 50, "web/src/normal.ts": 0, "web/src/exato.ts": 0}, files)

    def test_o_conjunto_de_arestas_do_arquivo_continua_o_mesmo_e_a_visao_de_compatibilidade_confere(self) -> None:
        root = self._root()
        rag.sync(root, _PROJECT, [_source("a.ts", _many_imports(structure.MAX_EDGES + 50))])

        edges = _query(root, "SELECT target FROM edges WHERE source = 'a.ts' AND kind = 'imports' ORDER BY rowid")
        self.assertEqual([(f"ts:pacote{i}",) for i in range(structure.MAX_EDGES)], edges)
        self.assertEqual(
            [],
            _query(root, "SELECT source, kind, target FROM edges EXCEPT SELECT source, kind, target FROM edges_compat"),
        )
        self.assertEqual(
            [],
            _query(root, "SELECT source, kind, target FROM edges_compat EXCEPT SELECT source, kind, target FROM edges"),
        )

    def test_editar_o_arquivo_abaixo_do_limite_apaga_o_sinal(self) -> None:
        root = self._root()
        rag.sync(root, _PROJECT, [_source("a.ts", _many_imports(structure.MAX_EDGES + 50))])
        self.assertEqual({"a.ts": 50}, graph.cuts(root, _PROJECT, ["a.ts"]))

        stats = rag.sync(root, _PROJECT, [_source("a.ts", _many_imports(structure.MAX_EDGES + 10))])
        self.assertEqual({"a.ts": 10}, graph.cuts(root, _PROJECT, ["a.ts"]))
        self.assertEqual(1, stats["edgesCut"])

        stats = rag.sync(root, _PROJECT, [_source("a.ts", _many_imports(5))])
        self.assertEqual({}, graph.cuts(root, _PROJECT, ["a.ts"]))
        self.assertEqual((0, 0), (stats["edgesCut"], graph.summary(root, _PROJECT)["edgesCut"]))

    def test_arquivo_removido_leva_o_sinal_embora(self) -> None:
        root = self._root()
        rag.sync(root, _PROJECT, [_source("a.ts", _many_imports(structure.MAX_EDGES + 50)), _source("b.ts", _many_imports(2))])

        stats = rag.sync(root, _PROJECT, [_source("b.ts", _many_imports(2))])

        self.assertEqual({}, graph.cuts(root, _PROJECT, ["a.ts", "b.ts"]))
        self.assertEqual(0, stats["edgesCut"])

    def test_os_documentos_do_motor_nao_entram_na_conta_do_resumo(self) -> None:
        root = self._root()
        rag.sync(root, _PROJECT, [_source("a.ts", _many_imports(2))])
        rag.sync(root, _PROJECT, [_source("@activity/abc", "Data: 2026-01-01\nmsg\n")], scope="activity")

        self.assertEqual((0, 0), (graph.summary(root, _PROJECT)["edgesCut"], graph.summary(root, _PROJECT)["edgesDropped"]))

    def test_projeto_sem_indice_nao_tem_corte(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            self.assertEqual({}, graph.cuts(root, _PROJECT, ["a.ts"]))
            self.assertEqual((0, 0), (graph.summary(root, _PROJECT)["edgesCut"], graph.summary(root, _PROJECT)["edgesDropped"]))


if __name__ == "__main__":
    unittest.main()
