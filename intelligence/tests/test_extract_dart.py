"""A camada de Dart: as diretivas lidas do texto, o que fica de fora (comentário, string, ``dart:``) e a ligação de ``package:`` ao
arquivo certo pelo ``pubspec.yaml``."""

import tempfile
import unittest

import _paths  # noqa: F401

from knowledge import extract as layers
from knowledge import graph, structure
from knowledge import index as rag
from knowledge.extract.dart import DartExtractor, DartPackageExtractor

_PROJECT = "p-0123456789ab"


def _edges(path: str, text: str) -> set[tuple[str, str]]:
    return set(layers.extract(path, text).edges)


def _source(path: str, text: str) -> dict:
    return {"path": path, "hash": format(abs(hash(path + text)), "x").rjust(64, "0")[:64], "text": text}


def _related(sources: list[dict], path: str) -> dict:
    with tempfile.TemporaryDirectory() as root:
        rag.sync(root, _PROJECT, sources)
        return graph.related(root, _PROJECT, [path]).get(path, {})


class Directives(unittest.TestCase):
    def test_import_export_e_part_relativos(self) -> None:
        text = "import 'a.dart';\nexport '../b/c.dart';\npart 'd.g.dart';\n"
        self.assertEqual(
            {("imports", "path:lib/src/a"), ("imports", "path:lib/b/c"), ("imports", "path:lib/src/d.g")},
            _edges("lib/src/x.dart", text),
        )

    def test_package_vira_a_chave_dart_e_registra_o_escrito_no_escopo(self) -> None:
        found = layers.extract("lib/x.dart", "import 'package:meu_app/src/util.dart' as u;\n")
        self.assertIn(("imports", "dart:src/util"), found.edges)
        self.assertEqual(["package:meu_app/src/util"], found.scopes)

    def test_dart_e_outros_esquemas_ficam_de_fora(self) -> None:
        text = "import 'dart:async';\nimport 'dart:io';\nimport 'http://x.com/a.dart';\nimport 'file:///a.dart';\n"
        self.assertEqual(set(), {edge for edge in _edges("lib/x.dart", text) if edge[0] == "imports"})

    def test_caminho_que_sai_do_projeto_nao_vira_aresta(self) -> None:
        self.assertEqual(set(), {edge for edge in _edges("lib/x.dart", "import '../../fora.dart';\n") if edge[0] == "imports"})

    def test_show_hide_deferred_e_prefixo_nao_atrapalham(self) -> None:
        text = "import 'a.dart' show A, B;\nimport 'b.dart' hide C;\nimport 'c.dart' deferred as c;\nimport 'd.dart' as d show D;\n"
        self.assertEqual({f"path:lib/{name}" for name in "abcd"}, {target for _, target in _edges("lib/x.dart", text)})

    def test_importacao_condicional_liga_todos_os_alvos(self) -> None:
        text = "export 'stub.dart'\n    if (dart.library.io) 'io.dart'\n    if (dart.library.html) 'web.dart';\n"
        self.assertEqual({"path:lib/stub", "path:lib/io", "path:lib/web"}, {target for _, target in _edges("lib/x.dart", text)})

    def test_as_aspas_duplas_e_a_marca_de_ordem_de_bytes_valem(self) -> None:
        self.assertIn(("imports", "path:lib/a"), _edges("lib/x.dart", '\ufeffimport "a.dart";\n'))

    def test_varias_diretivas_na_mesma_linha(self) -> None:
        self.assertEqual({"path:lib/a", "path:lib/b"}, {target for _, target in _edges("lib/x.dart", "import 'a.dart'; import 'b.dart';\n")})


class Traps(unittest.TestCase):
    def test_comentario_de_linha_nao_e_diretiva(self) -> None:
        text = "// import 'velho.dart';\n/// import 'doc.dart';\nimport 'real.dart'; // import 'depois.dart';\n"
        self.assertEqual({"path:lib/real"}, {target for _, target in _edges("lib/x.dart", text)})

    def test_comentario_de_bloco_aninhado_nao_e_diretiva(self) -> None:
        text = "/* import 'a.dart';\n/* import 'b.dart'; */\nimport 'c.dart';\n*/\nimport 'd.dart';\n"
        self.assertEqual({"path:lib/d"}, {target for _, target in _edges("lib/x.dart", text)})

    def test_diretiva_dentro_de_string_nao_conta(self) -> None:
        text = (
            "import 'real.dart';\n"
            "const triplo = '''\nimport 'no_texto.dart';\n''';\n"
            'const duplo = """\nexport "outro.dart";\n""";\n'
            "const cru = r\"import 'cru.dart';\";\n"
            "const url = 'http://exemplo.com/a.dart'; // import 'x.dart';\n"
        )
        self.assertEqual({"path:lib/real"}, {target for _, target in _edges("lib/x.dart", text)})

    def test_interpolacao_com_aspas_e_chaves_nao_desalinha_o_resto(self) -> None:
        text = "import 'a.dart';\nfinal s = 'x ${mapa['chave']} ${f({'k': \"v\"})} y';\n"
        self.assertEqual({"path:lib/a"}, {target for _, target in _edges("lib/x.dart", text)})

    def test_string_simples_aberta_nao_engole_o_arquivo(self) -> None:
        text = "import 'a.dart';\nfinal s = 'sem fim;\nimport 'b.dart';\n"
        self.assertIn("path:lib/b", {target for _, target in _edges("lib/x.dart", text)})

    def test_identificador_part_ou_import_no_codigo_nao_conta(self) -> None:
        text = "import 'a.dart';\nvoid f() {\n  final part = 'b.dart';\n  var import = 'c.dart';\n}\n"
        self.assertEqual({"path:lib/a"}, {target for _, target in _edges("lib/x.dart", text)})


class PartOf(unittest.TestCase):
    def test_part_of_com_uri_liga_ao_dono(self) -> None:
        self.assertIn(("imports", "path:lib/model"), _edges("lib/model.g.dart", "part of 'model.dart';\n"))

    def test_part_of_pelo_nome_da_biblioteca(self) -> None:
        owner = layers.extract("lib/model.dart", "library modelo.pedido;\npart 'model.g.dart';\n")
        self.assertIn(("dartlib:modelo.pedido", ""), owner.provides)
        self.assertIn(("imports", "dartlib:modelo.pedido"), layers.extract("lib/model.g.dart", "part of modelo.pedido;\n").edges)

    def test_part_of_nao_e_lido_como_part(self) -> None:
        self.assertEqual(
            [("imports", "path:lib/model")], layers.extract("lib/model.g.dart", "part of 'model.dart';\n").edges
        )


class Provides(unittest.TestCase):
    def test_arquivo_oferece_o_proprio_caminho_e_o_caminho_sob_lib_com_a_pasta_do_pacote(self) -> None:
        provided = set(layers.extract("packages/nucleo/lib/src/a.dart", "").provides)
        self.assertLessEqual({("path:packages/nucleo/lib/src/a", ""), ("dart:src/a", "packages/nucleo"), ("name:a", "")}, provided)

    def test_na_raiz_a_pasta_do_pacote_e_vazia(self) -> None:
        self.assertIn(("dart:a", ""), layers.extract("lib/a.dart", "").provides)

    def test_arquivo_fora_de_lib_nao_e_importavel_por_package(self) -> None:
        self.assertFalse([key for key, _ in layers.extract("bin/tool.dart", "").provides if key.startswith("dart:")])

    def test_teste_leva_a_aresta_de_nome(self) -> None:
        self.assertIn(("tests", "name:carrinho"), layers.extract("test/carrinho_test.dart", "").edges)

    def test_pubspec_oferece_o_nome_do_pacote_com_a_pasta(self) -> None:
        text = "# app\nname: meu_app\ndescription: x\ndependencies:\n  name: nao_e_este\n"
        self.assertEqual(
            [("dartpkg:meu_app", "apps/mobile"), ("manifest:module", "meu_app")], layers.extract("apps/mobile/pubspec.yaml", text).provides
        )
        self.assertEqual(
            [("dartpkg:meu_app", ""), ("manifest:module", "meu_app")], layers.extract("pubspec.yaml", 'name: "meu_app"  # nome\n').provides
        )

    def test_outro_yaml_nao_oferece_nada(self) -> None:
        self.assertEqual(structure.Relations(), layers.extract("config/app.yaml", "name: meu_app\n"))


class Generated(unittest.TestCase):
    def test_registrador_gerado_com_centenas_de_imports_cai_no_corte(self) -> None:
        text = "".join(f"import 'package:app/plugins/p{i}.dart';\n" for i in range(900))
        found = layers.extract("lib/generated_plugin_registrant.dart", text)
        self.assertEqual(structure.MAX_EDGES, len(found.edges))

    def test_arquivo_gerado_tem_so_o_part_of(self) -> None:
        text = "// GENERATED CODE - DO NOT MODIFY BY HAND\npart of 'pedido.dart';\n\nPedido _$PedidoFromJson(Map<String, dynamic> json) => Pedido();\n"
        self.assertEqual([("imports", "path:lib/pedido")], layers.extract("lib/pedido.g.dart", text).edges)


class Linking(unittest.TestCase):
    def _project(self) -> list[dict]:
        return [
            _source("pubspec.yaml", "name: meu_app\n"),
            _source("lib/main.dart", "import 'package:meu_app/src/util.dart';\nimport 'ui/tela.dart';\nimport 'package:outro/src/util.dart';\n"),
            _source("lib/src/util.dart", "int dobro(int x) => x * 2;\n"),
            _source("lib/ui/tela.dart", "import '../src/util.dart';\npart 'tela.g.dart';\n"),
            _source("lib/ui/tela.g.dart", "part of 'tela.dart';\n"),
            _source("test/util_test.dart", "import 'package:meu_app/src/util.dart';\n"),
        ]

    def test_package_liga_ao_arquivo_do_pacote_e_relativo_liga_pelo_caminho(self) -> None:
        related = _related(self._project(), "lib/main.dart")
        self.assertEqual({"lib/src/util.dart", "lib/ui/tela.dart"}, set(related))

    def test_part_liga_nos_dois_sentidos(self) -> None:
        self.assertIn("lib/ui/tela.g.dart", _related(self._project(), "lib/ui/tela.dart"))
        self.assertIn("lib/ui/tela.dart", _related(self._project(), "lib/ui/tela.g.dart"))

    def test_teste_do_arquivo_e_marcado_como_teste(self) -> None:
        self.assertEqual("tests", _related(self._project(), "test/util_test.dart")["lib/src/util.dart"])

    def test_sem_pubspec_o_package_nao_liga(self) -> None:
        sources = [source for source in self._project() if source["path"] != "pubspec.yaml"]
        self.assertEqual({"lib/ui/tela.dart"}, set(_related(sources, "lib/main.dart")))

    def test_mesmo_caminho_em_dois_pacotes_liga_ao_do_nome_escrito(self) -> None:
        sources = [
            _source("packages/a/pubspec.yaml", "name: pacote_a\n"),
            _source("packages/b/pubspec.yaml", "name: pacote_b\n"),
            _source("packages/a/lib/src/util.dart", "int a = 1;\n"),
            _source("packages/b/lib/src/util.dart", "int b = 2;\n"),
            _source("apps/m/pubspec.yaml", "name: app\n"),
            _source("apps/m/lib/main.dart", "import 'package:pacote_b/src/util.dart';\n"),
        ]
        self.assertEqual({"packages/b/lib/src/util.dart"}, set(_related(sources, "apps/m/lib/main.dart")))

    def test_quem_depende_do_arquivo(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, _PROJECT, self._project())
            users = graph.dependents(root, _PROJECT, "lib/src/util.dart")
        self.assertEqual({"lib/main.dart", "lib/ui/tela.dart", "test/util_test.dart"}, set(users))

    def test_o_arquivo_dart_e_mapeado_para_o_painel(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, _PROJECT, self._project())
            entry = graph.of_files(root, _PROJECT, ["lib/main.dart"])[0]
        self.assertEqual(graph.READ, entry["state"])


class Registry(unittest.TestCase):
    def test_a_camada_esta_registrada_com_nome_versao_e_linguagem(self) -> None:
        described = {item["name"]: item for item in layers.describe()}
        self.assertEqual({"name": "dart", "version": 1, "languages": ["dart"]}, described["dart"])
        self.assertEqual({"name": "dart-package", "version": 1, "languages": ["yaml"]}, described["dart-package"])

    def test_dart_nao_esta_mais_entre_os_nao_mapeados(self) -> None:
        self.assertNotIn("dart", structure.UNMAPPED_EXTENSIONS)
        self.assertIn("dart", structure.MAPPED_LANGUAGES)

    def test_a_impressao_de_dart_muda_so_com_a_camada_dart(self) -> None:
        bumped = (*[layer for layer in layers.LAYERS if layer.name != "dart"], _Bumped())
        self.assertNotEqual(layers.fingerprint("dart"), layers.fingerprint("dart", bumped))
        self.assertEqual(layers.fingerprint("csharp"), layers.fingerprint("csharp", bumped))

    def test_extratores_expostos(self) -> None:
        self.assertEqual("dart", DartExtractor.name)
        self.assertEqual("dart-package", DartPackageExtractor.name)


class _Bumped:
    name, version, languages = "dart", 2, frozenset({"dart"})

    def extract(self, path: str, text: str) -> structure.Relations:
        return structure.Relations()


if __name__ == "__main__":
    unittest.main()
