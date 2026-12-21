"""As ligações de C# que vêm do projeto e não do arquivo: ``global using`` (``knowledge.csproject``), nome totalmente qualificado e método
de extensão, do extrator (``knowledge.structure``) à consulta (``knowledge.graph``), inclusive pelo índice e pela visão ``edges_compat``."""

import sqlite3
import tempfile
import unittest

import _paths  # noqa: F401

from knowledge import graph, store, structure
from knowledge import index as rag
from knowledge.csproject import Globals
from knowledge.structure import EXTENSION_PREFIX, GLOBAL_USING_PREFIX, QUALIFIED_PREFIX

_PROJECT = "p-0123456789ab"

_MONEY = "namespace Shop.Domain;\npublic class Money { }\n"
_CSPROJ = '<Project Sdk="Microsoft.NET.Sdk"></Project>\n'


def _source(path: str, text: str) -> dict:
    return {"path": path, "hash": format(abs(hash(path + text)), "x").rjust(64, "0")[:64], "text": text}


def _related(sources: list[dict], path: str) -> set[str]:
    with tempfile.TemporaryDirectory() as root:
        rag.sync(root, _PROJECT, sources)
        return set(graph.related(root, _PROJECT, [path]).get(path, {}))


def _rows(path: str, text: str) -> structure.Relations:
    return structure.extract(path, text)


def _consumer(path: str) -> dict:
    return _source(path, "namespace Shop.App;\npublic class Service\n{\n    public Money Total { get; set; }\n}\n")


class GlobalUsing(unittest.TestCase):
    def test_o_arquivo_de_globais_oferece_o_namespace_e_nao_vira_aresta_de_tipo(self) -> None:
        rows = _rows("app/Usings.cs", "global using Shop.Domain;\nglobal using static Shop.Domain.MoneyMath;\n")
        self.assertIn((f"{GLOBAL_USING_PREFIX}Shop.Domain", ""), rows.provides)
        self.assertEqual([], [key for key, _ in rows.provides if key == f"{GLOBAL_USING_PREFIX}Shop.Domain.MoneyMath"], "static nao vale como namespace")

    def test_vale_para_todo_arquivo_do_mesmo_projeto(self) -> None:
        sources = [
            _source("app/App.csproj", _CSPROJ),
            _source("app/Usings.cs", "global using Shop.Domain;\n"),
            _source("domain/Money.cs", _MONEY),
            _consumer("app/Orders/Service.cs"),
        ]
        self.assertEqual({"domain/Money.cs"}, _related(sources, "app/Orders/Service.cs"))

    def test_nao_vale_para_outro_projeto(self) -> None:
        sources = [
            _source("app/App.csproj", _CSPROJ),
            _source("tools/Tools.csproj", _CSPROJ),
            _source("app/Usings.cs", "global using Shop.Domain;\n"),
            _source("domain/Money.cs", _MONEY),
            _consumer("tools/Service.cs"),
        ]
        self.assertEqual(set(), _related(sources, "tools/Service.cs"))

    def test_projeto_aninhado_nao_herda_os_globais_do_de_fora(self) -> None:
        sources = [
            _source("app/App.csproj", _CSPROJ),
            _source("app/plugins/Plugins.csproj", _CSPROJ),
            _source("app/Usings.cs", "global using Shop.Domain;\n"),
            _source("domain/Money.cs", _MONEY),
            _consumer("app/plugins/Hook.cs"),
        ]
        self.assertEqual(set(), _related(sources, "app/plugins/Hook.cs"))

    def test_sem_csproj_indexado_nada_se_propaga(self) -> None:
        sources = [_source("app/Usings.cs", "global using Shop.Domain;\n"), _source("domain/Money.cs", _MONEY), _consumer("app/Service.cs")]
        self.assertEqual(set(), _related(sources, "app/Service.cs"))

    def test_sem_o_global_o_tipo_de_outro_namespace_nao_liga(self) -> None:
        sources = [_source("app/App.csproj", _CSPROJ), _source("domain/Money.cs", _MONEY), _consumer("app/Service.cs")]
        self.assertEqual(set(), _related(sources, "app/Service.cs"))

    def test_cada_arquivo_recebe_os_globais_do_projeto_mais_proximo(self) -> None:
        folders = {"a", "a/b"}
        loaded = Globals({"a/Usings.cs": {"X"}, "a/b/Usings.cs": {"Y"}}, folders)
        self.assertEqual({"X"}, loaded.namespaces("a/Service.cs"))
        self.assertEqual({"Y"}, loaded.namespaces("a/b/Service.cs"))
        self.assertEqual(set(), loaded.namespaces("c/Service.cs"))
        self.assertIsNone(loaded.project_of("c/Service.cs"))

    def test_sem_nenhum_global_o_indice_nao_carrega_nada(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, _PROJECT, [_source("app/App.csproj", _CSPROJ), _consumer("app/Service.cs")])
            conn = sqlite3.connect(store.index_file(root, _PROJECT))
            try:
                self.assertIsNone(Globals.load(conn))
            finally:
                conn.close()


class QualifiedName(unittest.TestCase):
    _USE = "namespace Shop.App;\npublic class Service\n{\n    public object Make() => new Shop.Domain.Money();\n}\n"

    def test_o_extrator_cita_o_tipo_e_o_namespace_inteiros(self) -> None:
        rows = _rows("app/Service.cs", self._USE)
        self.assertIn((structure.USES, f"{QUALIFIED_PREFIX}Shop.Domain.Money"), rows.edges)

    def test_o_tipo_oferece_o_nome_totalmente_qualificado(self) -> None:
        self.assertIn((f"{QUALIFIED_PREFIX}Shop.Domain.Money", ""), _rows("domain/Money.cs", _MONEY).provides)

    def test_liga_sem_using_nenhum(self) -> None:
        sources = [_source("domain/Money.cs", _MONEY), _source("app/Service.cs", self._USE)]
        self.assertEqual({"domain/Money.cs"}, _related(sources, "app/Service.cs"))

    def test_comentario_e_texto_nao_ligam(self) -> None:
        text = 'namespace Shop.App;\n// veja Shop.Domain.Money\npublic class Doc { string s = "Shop.Domain.Money"; }\n'
        sources = [_source("domain/Money.cs", _MONEY), _source("app/Doc.cs", text)]
        self.assertEqual(set(), _related(sources, "app/Doc.cs"))

    def test_namespace_de_fora_do_projeto_nao_vira_aresta(self) -> None:
        text = "namespace Shop.App;\npublic class Clock { public System.Collections.Generic.List<int> Items = new(); }\n"
        edges = [target for _, target in _rows("app/Clock.cs", text).edges if target.startswith(QUALIFIED_PREFIX)]
        self.assertEqual([], edges)


class ExtensionMethod(unittest.TestCase):
    _PROVIDER = "namespace Shop.Text;\npublic static class SlugExtensions\n{\n    public static string ToSlug(this string value) => value;\n}\n"
    _CONSUMER = "using Shop.Text;\nnamespace Shop.App;\npublic class Page\n{\n    public string Make(string name) { return name.ToSlug(); }\n}\n"

    def test_o_metodo_de_extensao_oferece_o_tipo_do_receptor(self) -> None:
        self.assertIn((f"{EXTENSION_PREFIX}string.ToSlug", "Shop.Text"), _rows("text/SlugExtensions.cs", self._PROVIDER).provides)

    def test_metodo_comum_nao_e_extensao(self) -> None:
        text = "namespace Shop.Text;\npublic static class Plain\n{\n    public static string ToSlug(string value) => value;\n}\n"
        self.assertEqual([], [key for key, _ in _rows("text/Plain.cs", text).provides if key.startswith(EXTENSION_PREFIX)])

    def test_receptor_tipado_cita_o_metodo(self) -> None:
        self.assertIn((structure.USES, f"{EXTENSION_PREFIX}string.ToSlug"), _rows("app/Page.cs", self._CONSUMER).edges)

    def test_liga_ao_unico_provedor_com_o_namespace_a_vista(self) -> None:
        sources = [_source("text/SlugExtensions.cs", self._PROVIDER), _source("app/Page.cs", self._CONSUMER)]
        self.assertEqual({"text/SlugExtensions.cs"}, _related(sources, "app/Page.cs"))

    def test_sem_o_namespace_a_vista_nao_liga(self) -> None:
        text = self._CONSUMER.replace("using Shop.Text;\n", "")
        sources = [_source("text/SlugExtensions.cs", self._PROVIDER), _source("app/Page.cs", text)]
        self.assertEqual(set(), _related(sources, "app/Page.cs"))

    def test_dois_provedores_a_vista_e_ambiguo_e_nao_liga(self) -> None:
        other = self._PROVIDER.replace("SlugExtensions", "LegacySlug")
        sources = [_source("text/SlugExtensions.cs", self._PROVIDER), _source("text/LegacySlug.cs", other), _source("app/Page.cs", self._CONSUMER)]
        self.assertEqual(set(), _related(sources, "app/Page.cs"))

    def test_provedor_fora_de_vista_nao_desfaz_a_ambiguidade_contra_quem_ve(self) -> None:
        other = self._PROVIDER.replace("Shop.Text", "Shop.Elsewhere").replace("SlugExtensions", "LegacySlug")
        sources = [_source("text/SlugExtensions.cs", self._PROVIDER), _source("else/LegacySlug.cs", other), _source("app/Page.cs", self._CONSUMER)]
        self.assertEqual({"text/SlugExtensions.cs"}, _related(sources, "app/Page.cs"))

    def test_receptor_sem_tipo_declarado_nao_cita_nada(self) -> None:
        text = "using Shop.Text;\nnamespace Shop.App;\npublic class Page\n{\n    public string Make() { var name = Get(); return name.ToSlug(); }\n}\n"
        self.assertEqual([], [target for _, target in _rows("app/Page.cs", text).edges if target.startswith(EXTENSION_PREFIX)])


class Mirror(unittest.TestCase):
    def test_edges_compat_continua_igual_a_edges_com_as_chaves_novas(self) -> None:
        sources = [
            _source("app/App.csproj", _CSPROJ),
            _source("app/Usings.cs", "global using Shop.Domain;\n"),
            _source("domain/Money.cs", _MONEY),
            _source("text/SlugExtensions.cs", ExtensionMethod._PROVIDER),
            _source("app/Page.cs", ExtensionMethod._CONSUMER),
            _source("app/Service.cs", QualifiedName._USE),
            _consumer("app/Orders/Service.cs"),
        ]
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, _PROJECT, sources)
            conn = sqlite3.connect(store.index_file(root, _PROJECT))
            try:
                table = sorted(conn.execute("SELECT source, kind, target FROM edges"))
                compat = sorted(conn.execute("SELECT source, kind, target FROM edges_compat"))
                nodes = {key for key, in conn.execute("SELECT id FROM nodes")}
            finally:
                conn.close()
        self.assertEqual(table, compat)
        self.assertIn(("app/Page.cs", structure.USES, f"{EXTENSION_PREFIX}string.ToSlug"), table)
        self.assertIn(("app/Service.cs", structure.USES, f"{QUALIFIED_PREFIX}Shop.Domain.Money"), table)
        self.assertFalse([key for key in nodes if key.startswith((GLOBAL_USING_PREFIX, QUALIFIED_PREFIX, EXTENSION_PREFIX))], "as chaves novas nao viram nos")


if __name__ == "__main__":
    unittest.main()
