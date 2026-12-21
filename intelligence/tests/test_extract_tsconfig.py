"""O alias de importação de TypeScript e JavaScript: o que a camada do ``tsconfig.json`` oferece, a leitura de JSONC, e a ligação feita na
consulta (``knowledge.tsalias`` por ``knowledge.graph``), inclusive pelo índice e pela visão ``edges_compat`` do esquema 6."""

import json
import sqlite3
import tempfile
import unittest

import _paths  # noqa: F401

from knowledge import extract as layers
from knowledge import graph, store, structure
from knowledge import index as rag
from knowledge.extract import tsconfig
from knowledge.extract.tsconfig import TsconfigExtractor

_PROJECT = "p-0123456789ab"


def _source(path: str, text: str) -> dict:
    return {"path": path, "hash": format(abs(hash(path + text)), "x").rjust(64, "0")[:64], "text": text}


def _provides(path: str, text: str) -> set[tuple[str, str]]:
    return set(layers.extract(path, text).provides)


def _related(sources: list[dict], path: str) -> dict:
    with tempfile.TemporaryDirectory() as root:
        rag.sync(root, _PROJECT, sources)
        return graph.related(root, _PROJECT, [path]).get(path, {})


def _import(spec: str) -> str:
    return f"import {{ x }} from '{spec}';\nexport const y = x;\n"


_PATHS_CONFIG = '{"compilerOptions": {"paths": {"@/*": ["./src/*"], "@app/*": ["./src/app/*"], "@config": ["./src/config/index.ts"]}}}'


class JsoncReading(unittest.TestCase):
    def test_tira_comentario_e_virgula_sobrando(self) -> None:
        text = '{\n  // linha\n  "a": [1, 2, /* bloco */ 3,],\n  "b": {"c": "x",},\n}\n'
        self.assertEqual({"a": [1, 2, 3], "b": {"c": "x"}}, json.loads(tsconfig.strip_jsonc(text)))

    def test_comentario_dentro_de_string_fica(self) -> None:
        text = '{"a": "http://x/*y*/,", "b": "\\"//"}'
        self.assertEqual({"a": "http://x/*y*/,", "b": '"//'}, json.loads(tsconfig.strip_jsonc(text)))

    def test_arquivo_ilegivel_so_marca_que_e_uma_configuracao(self) -> None:
        self.assertEqual({(tsconfig.CONFIG, "")}, {row for row in _provides("tsconfig.json", "{ isto nao e json") if row[0].startswith("tsconfig:")})

    def test_marca_de_ordem_de_bytes(self) -> None:
        found = _provides("tsconfig.json", "\ufeff" + '{"compilerOptions": {"baseUrl": "."}}')
        self.assertIn((tsconfig.BASE, ""), found)


class ConfigRows(unittest.TestCase):
    def test_oferece_baseurl_paths_e_extends_resolvidos_contra_a_pasta(self) -> None:
        text = (
            '{"extends": ["./base.json", "../comum"], "compilerOptions": {"baseUrl": "./src", '
            '"paths": {"@/*": ["./*", "../vendor/*"], "@cfg": "./config.ts", "ruim/*/*": ["x"]}}}'
        )
        found = _provides("apps/web/tsconfig.json", text)
        self.assertIn((tsconfig.CONFIG, ""), found)
        self.assertIn((tsconfig.BASE, "apps/web/src"), found)
        self.assertIn((f"{tsconfig.PATHS}@/*", "0:./*"), found)
        self.assertIn((f"{tsconfig.PATHS}@/*", "1:../vendor/*"), found)
        self.assertIn((f"{tsconfig.PATHS}@cfg", "0:./config.ts"), found)
        self.assertIn((tsconfig.EXTENDS, "0:apps/web/base.json"), found)
        self.assertIn((tsconfig.EXTENDS, "1:apps/comum.json"), found)
        self.assertFalse([key for key, _ in found if "ruim" in key], "padrão com dois asteriscos não é válido")

    def test_extends_de_pacote_e_baseurl_fora_do_projeto_ficam_de_fora(self) -> None:
        found = _provides("tsconfig.json", '{"extends": "@tsconfig/node20/tsconfig.json", "compilerOptions": {"baseUrl": ".."}}')
        self.assertFalse([key for key, _ in found if key in (tsconfig.EXTENDS, tsconfig.BASE)])

    def test_continua_oferecendo_o_proprio_caminho_para_quem_importa_o_json(self) -> None:
        self.assertIn(("path:web/tsconfig.json", ""), _provides("web/tsconfig.json", "{}"))
        self.assertIn(("path:web/dados.json", ""), _provides("web/dados.json", "{}"))
        self.assertFalse([key for key, _ in _provides("web/dados.json", '{"compilerOptions": {"baseUrl": "."}}') if key.startswith("tsconfig:")])

    def test_so_as_configuracoes_de_ts_e_js_contam(self) -> None:
        for name, expected in (("tsconfig.json", True), ("jsconfig.json", True), ("tsconfig.app.json", True), ("tsconfig.base.json", True),
                               ("tsconfig.json.bak", False), ("package.json", False), ("mytsconfig.json", False), ("tsconfig.tsbuildinfo", False)):
            with self.subTest(name=name):
                self.assertEqual(expected, tsconfig.is_config(f"a/{name}"))

    def test_a_camada_esta_registrada_e_o_que_a_lexica_devolve_nao_mudou_para_o_json(self) -> None:
        described = {item["name"]: item for item in layers.describe()}
        self.assertEqual({"name": "tsconfig", "version": 1, "languages": ["json"]}, described["tsconfig"])
        self.assertEqual(3, described["lexical"]["version"])
        self.assertEqual("tsconfig", TsconfigExtractor.name)
        self.assertEqual(structure.extract("a/tsconfig.json", "{}"), structure.Relations(provides=[("path:a/tsconfig.json", "")]))

    def test_a_impressao_de_json_muda_com_a_camada_e_a_de_python_nao(self) -> None:
        without = tuple(layer for layer in layers.LAYERS if layer.name != "tsconfig")
        self.assertNotEqual(layers.fingerprint("json"), layers.fingerprint("json", without))
        self.assertEqual(layers.fingerprint("python"), layers.fingerprint("python", without))


class Resolution(unittest.TestCase):
    def test_teste_ao_lado_de_src_acha_o_arquivo_pelo_alias_do_tsconfig(self) -> None:
        sources = [
            _source("tsconfig.json", _PATHS_CONFIG),
            _source("src/lib/format.ts", "export const format = 1;\n"),
            _source("tests/format.test.ts", _import("@/lib/format")),
        ]
        self.assertEqual({"src/lib/format.ts": "tests"}, _related(sources, "tests/format.test.ts"))

    def test_padrao_com_outro_prefixo_e_padrao_exato(self) -> None:
        sources = [
            _source("tsconfig.json", _PATHS_CONFIG),
            _source("src/app/store.ts", "export const store = 1;\n"),
            _source("src/config/index.ts", "export const config = 1;\n"),
            _source("tests/a.ts", _import("@app/store") + _import("@config")),
        ]
        self.assertEqual({"src/app/store.ts", "src/config/index.ts"}, set(_related(sources, "tests/a.ts")))

    def test_o_padrao_de_maior_prefixo_vence(self) -> None:
        config = '{"compilerOptions": {"paths": {"@app/*": ["./a/*"], "@app/ui/*": ["./b/*"]}}}'
        sources = [
            _source("tsconfig.json", config), _source("a/ui/botao.ts", "export const a = 1;\n"), _source("b/botao.ts", "export const b = 1;\n"),
            _source("src/x.ts", _import("@app/ui/botao")),
        ]
        self.assertEqual({"b/botao.ts"}, set(_related(sources, "src/x.ts")))

    def test_alvos_na_ordem_escrita_e_so_o_que_existe(self) -> None:
        config = '{"compilerOptions": {"paths": {"*": ["./tipos/*", "./src/*"]}}}'
        sources = [_source("tsconfig.json", config), _source("src/util.ts", "export const u = 1;\n"), _source("app.ts", _import("util"))]
        self.assertEqual({"src/util.ts"}, set(_related(sources, "app.ts")))

    def test_baseurl_liga_o_import_sem_ponto(self) -> None:
        sources = [
            _source("tsconfig.json", '{"compilerOptions": {"baseUrl": "./src"}}'),
            _source("src/utils/dates.ts", "export const d = 1;\n"),
            _source("src/app.ts", _import("utils/dates")),
        ]
        self.assertEqual({"src/utils/dates.ts"}, set(_related(sources, "src/app.ts")))

    def test_sem_baseurl_o_pacote_npm_nao_liga_a_pasta_de_mesmo_nome(self) -> None:
        sources = [
            _source("tsconfig.json", _PATHS_CONFIG),
            _source("lodash/index.ts", "export const compact = 1;\n"),
            _source("src/app.ts", _import("lodash") + _import("react")),
        ]
        self.assertEqual({}, _related(sources, "src/app.ts"))

    def test_alias_que_nao_casa_com_nenhum_padrao_nao_liga(self) -> None:
        sources = [_source("tsconfig.json", _PATHS_CONFIG), _source("src/shared/theme.ts", "export const t = 1;\n"), _source("src/app.ts", _import("@shared/theme"))]
        self.assertEqual({}, _related(sources, "src/app.ts"))

    def test_o_tsconfig_mais_proximo_vale_e_o_de_cima_nao_entra(self) -> None:
        sources = [
            _source("tsconfig.json", '{"compilerOptions": {"paths": {"@/*": ["./raiz/*"]}}}'),
            _source("web/tsconfig.json", '{"compilerOptions": {"paths": {"@/*": ["./src/*"]}}}'),
            _source("raiz/x.ts", "export const a = 1;\n"),
            _source("web/src/x.ts", "export const b = 1;\n"),
            _source("web/tests/x.test.ts", _import("@/x")),
        ]
        self.assertEqual({"web/src/x.ts"}, set(_related(sources, "web/tests/x.test.ts")))

    def test_se_um_padrao_casou_a_regra_de_src_nao_entra(self) -> None:
        sources = [
            _source("tsconfig.json", '{"compilerOptions": {"paths": {"@/*": ["./app/*"]}}}'),
            _source("src/x.ts", "export const a = 1;\n"),
            _source("src/y.ts", _import("@/x")),
        ]
        self.assertEqual({}, _related(sources, "src/y.ts"))

    def test_sem_tsconfig_a_regra_de_src_continua(self) -> None:
        sources = [
            _source("web/src/servico/frete.ts", "export const f = 1;\n"),
            _source("web/src/pedido/tela.tsx", _import("@/servico/frete") + _import("~/servico/frete")),
            _source("web/tests/tela.test.ts", _import("@/servico/frete")),
        ]
        self.assertEqual({"web/src/servico/frete.ts"}, set(_related(sources, "web/src/pedido/tela.tsx")))
        self.assertEqual({}, _related(sources, "web/tests/tela.test.ts"))

    def test_tsconfig_sem_o_padrao_do_alias_tambem_cai_na_regra_de_src(self) -> None:
        sources = [
            _source("tsconfig.json", '{"compilerOptions": {"strict": true}}'),
            _source("src/lib/a.ts", "export const a = 1;\n"),
            _source("src/pedido/tela.ts", _import("@/lib/a")),
        ]
        self.assertEqual({"src/lib/a.ts"}, set(_related(sources, "src/pedido/tela.ts")))

    def test_extends_relativo_herda_baseurl_e_paths(self) -> None:
        sources = [
            _source("tsconfig.base.json", '{"compilerOptions": {"baseUrl": ".", "paths": {"@core/*": ["packages/core/*"]}}}'),
            _source("apps/web/tsconfig.json", '{"extends": "../../tsconfig.base"}'),
            _source("packages/core/clock.ts", "export const now = 1;\n"),
            _source("apps/web/src/page.ts", _import("@core/clock")),
        ]
        self.assertEqual({"packages/core/clock.ts"}, set(_related(sources, "apps/web/src/page.ts")))

    def test_a_configuracao_de_baixo_vence_a_herdada(self) -> None:
        sources = [
            _source("tsconfig.base.json", '{"compilerOptions": {"paths": {"@/*": ["./velho/*"]}}}'),
            _source("tsconfig.json", '{"extends": "./tsconfig.base.json", "compilerOptions": {"paths": {"@/*": ["./novo/*"]}}}'),
            _source("velho/x.ts", "export const a = 1;\n"),
            _source("novo/x.ts", "export const b = 1;\n"),
            _source("app/y.ts", _import("@/x")),
        ]
        self.assertEqual({"novo/x.ts"}, set(_related(sources, "app/y.ts")))

    def test_ciclo_de_extends_nao_trava(self) -> None:
        sources = [
            _source("a/tsconfig.json", '{"extends": "../b/tsconfig.json"}'),
            _source("b/tsconfig.json", '{"extends": "../a/tsconfig.json", "compilerOptions": {"baseUrl": "."}}'),
            _source("a/x.ts", _import("y")),
            _source("a/y.ts", "export const y = 1;\n"),
        ]
        self.assertEqual({}, _related(sources, "a/x.ts"))

    def test_javascript_e_jsconfig(self) -> None:
        sources = [
            _source("jsconfig.json", '{"compilerOptions": {"paths": {"#lib/*": ["./lib/*"]}}}'),
            _source("lib/soma.js", "export const soma = 1;\n"),
            _source("app/main.jsx", _import("#lib/soma")),
        ]
        self.assertEqual({"lib/soma.js"}, set(_related(sources, "app/main.jsx")))

    def test_import_com_consulta_na_url_liga_ao_arquivo(self) -> None:
        sources = [_source("tsconfig.json", _PATHS_CONFIG), _source("src/lib/logo.ts", "export default 1;\n"), _source("t/a.ts", _import("@/lib/logo?raw"))]
        self.assertEqual({"src/lib/logo.ts"}, set(_related(sources, "t/a.ts")))

    def test_arquivo_alvo_indexado_depois_passa_a_ser_ligado_sem_reindexar_quem_importa(self) -> None:
        importer = _source("tests/a.test.ts", _import("@/lib/a"))
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, _PROJECT, [_source("tsconfig.json", _PATHS_CONFIG), importer])
            self.assertEqual({}, graph.related(root, _PROJECT, [importer["path"]]).get(importer["path"], {}))
            rag.sync(root, _PROJECT, [_source("tsconfig.json", _PATHS_CONFIG), importer, _source("src/lib/a.ts", "export const a = 1;\n")])
            self.assertEqual({"src/lib/a.ts"}, set(graph.related(root, _PROJECT, [importer["path"]])[importer["path"]]))


class Incoming(unittest.TestCase):
    def _project(self) -> list[dict]:
        return [
            _source("tsconfig.json", _PATHS_CONFIG),
            _source("src/lib/format.ts", "export const format = 1;\n"),
            _source("src/config/index.ts", "export const config = 1;\n"),
            _source("src/main.ts", _import("@/lib/format") + _import("@config")),
            _source("tests/format.test.ts", _import("@/lib/format")),
            _source("tests/main.test.ts", _import("@/main")),
        ]

    def test_quem_depende_do_arquivo_inclui_o_teste_que_importa_pelo_alias(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, _PROJECT, self._project())
            self.assertEqual(["src/main.ts", "tests/format.test.ts"], sorted(graph.dependents(root, _PROJECT, "src/lib/format.ts")))
            self.assertEqual(["tests/format.test.ts"], graph.dependents(root, _PROJECT, "src/lib/format.ts", graph.TESTS))
            self.assertEqual(["src/main.ts"], graph.dependents(root, _PROJECT, "src/config/index.ts"))
            self.assertEqual(["tests/main.test.ts"], graph.pairs(root, _PROJECT, "src/main.ts"))

    def test_o_painel_do_arquivo_e_o_do_modulo_veem_o_mesmo(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, _PROJECT, self._project())
            entry = graph.of_files(root, _PROJECT, ["src/lib/format.ts"])[0]
            around = graph.around(root, _PROJECT, "src/lib")
        self.assertEqual({"src/main.ts", "tests/format.test.ts"}, {item["file"] for item in entry["dependents"]["items"]})
        self.assertEqual({"src/main.ts", "tests/format.test.ts"}, {item["path"] for item in around["relations"] if item["direction"] == graph.IN})

    def test_candidato_que_nao_liga_de_verdade_nao_vira_dependente(self) -> None:
        sources = [*self._project(), _source("src/outro.ts", _import("@/lib/nao-existe") + _import("lodash"))]
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, _PROJECT, sources)
            self.assertNotIn("src/outro.ts", graph.dependents(root, _PROJECT, "src/lib/format.ts"))

    def test_pasta_de_mesmo_nome_do_pacote_nao_ganha_dependentes(self) -> None:
        sources = [_source("tsconfig.json", _PATHS_CONFIG), _source("lodash/index.ts", "export const c = 1;\n"), _source("src/a.ts", _import("lodash"))]
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, _PROJECT, sources)
            self.assertEqual([], graph.dependents(root, _PROJECT, "lodash/index.ts"))


class EdgesCompat(unittest.TestCase):
    def test_a_visao_continua_igual_a_edges_com_as_chaves_novas(self) -> None:
        sources = [
            _source("tsconfig.json", _PATHS_CONFIG),
            _source("src/lib/format.ts", "export const format = 1;\n"),
            _source("tests/format.test.ts", _import("@/lib/format") + _import("react") + _import("./local")),
            _source("src/main.ts", _import("@app/store") + _import("@/lib/format") + _import("@/lib/format")),
        ]
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, _PROJECT, sources)
            conn = sqlite3.connect(store.index_file(root, _PROJECT))
            try:
                table = sorted(conn.execute("SELECT source, kind, target FROM edges"))
                compat = sorted(conn.execute("SELECT source, kind, target FROM edges_compat"))
                keys = {key for key, in conn.execute("SELECT key FROM provides WHERE key LIKE 'tsconfig:%'")}
            finally:
                conn.close()
        self.assertEqual(table, compat)
        self.assertIn(("tests/format.test.ts", "imports", "ts:@/lib/format"), table)
        self.assertIn(("tests/format.test.ts", "imports", "ts:react"), table)
        self.assertEqual(1, table.count(("src/main.ts", "imports", "ts:@/lib/format")))
        self.assertIn(tsconfig.CONFIG, keys)
        self.assertIn(f"{tsconfig.PATHS}@/*", keys)


if __name__ == "__main__":
    unittest.main()
