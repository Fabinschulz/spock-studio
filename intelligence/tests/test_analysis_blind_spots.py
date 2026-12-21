"""Os pontos cegos: a lista fixa por linguagem e a situação real da consulta, sempre presentes."""

import unittest

import _paths  # noqa: F401

from knowledge import graph
from knowledge.analysis import blind_spots
from knowledge.analysis.records import FileFacts

# A redação de ProjectImpact.cs (Mariliz.Application/Context), que a ferramenta passa a ler daqui sem perder texto.
_PROJECT_IMPACT_TEXT = (
    "O mapa liga arquivos por importação, uso do nome (using, namespace, módulo) e convenção de nome de teste, lido do índice: é uma aproximação, não "
    "análise de chamadas. Não vê chamada por reflexão, injeção configurada fora do código, nome montado em texto nem uso entre projetos ou serviços diferentes."
)


def _kinds(spots) -> list[str]:
    return [spot.kind for spot in spots]


def _facts(path: str, language: str, state: str = graph.READ, dropped: int = 0) -> FileFacts:
    return FileFacts(path, state, language, dropped)


class FixedListTests(unittest.TestCase):
    def test_nunca_sai_vazia_nem_sem_nenhum_dado_da_consulta(self) -> None:
        spots = blind_spots.build(blind_spots.Observed())

        self.assertIn(blind_spots.APPROXIMATION, _kinds(spots))
        self.assertIn(blind_spots.BEHAVIOR, _kinds(spots))

    def test_a_frase_do_impacto_de_hoje_segue_inteira(self) -> None:
        detail = {spot.kind: spot.detail for spot in blind_spots.build(blind_spots.Observed())}[blind_spots.APPROXIMATION]

        self.assertEqual(_PROJECT_IMPACT_TEXT, detail)

    def test_so_as_linguagens_presentes_trazem_os_pontos_cegos_delas(self) -> None:
        csharp = blind_spots.build(blind_spots.Observed(seeds=(_facts("A.cs", "csharp"),)))
        typescript = blind_spots.build(blind_spots.Observed(seeds=(_facts("a.ts", "typescript"),)))

        self.assertEqual({"csharp"}, {spot.where for spot in csharp if spot.where})
        self.assertIn(blind_spots.GLOBAL_USING, _kinds(csharp))
        self.assertEqual({"typescript"}, {spot.where for spot in typescript if spot.where})
        self.assertIn(blind_spots.DYNAMIC_IMPORT, _kinds(typescript))
        self.assertNotIn(blind_spots.GLOBAL_USING, _kinds(typescript))

    def test_a_linguagem_dos_alcancados_tambem_conta(self) -> None:
        spots = blind_spots.build(blind_spots.Observed(seeds=(_facts("a.ts", "typescript"),), reached=(_facts("B.java", "java"),)))

        self.assertEqual({"java", "typescript"}, {spot.where for spot in spots if spot.where})


class SituationTests(unittest.TestCase):
    def test_semente_fora_do_indice_e_dita_pelo_arquivo(self) -> None:
        spots = blind_spots.build(blind_spots.Observed(seeds=(FileFacts("novo.ts", graph.NOT_INDEXED),)))

        found = [spot for spot in spots if spot.kind == blind_spots.NOT_INDEXED]
        self.assertEqual(["novo.ts"], [spot.where for spot in found])

    def test_linguagem_sem_extrator_vale_para_a_semente_e_para_o_projeto(self) -> None:
        seed = FileFacts("main.go", graph.UNMAPPED, "text", 0, "go")

        spots = blind_spots.build(blind_spots.Observed(seeds=(seed,), unmapped=(("go", 2), ("ruby", 1))))

        self.assertEqual(["main.go"], [spot.where for spot in spots if spot.kind == blind_spots.NO_EXTRACTOR])
        project = [spot for spot in spots if spot.kind == blind_spots.UNMAPPED_LANGUAGES]
        self.assertEqual(1, len(project))
        self.assertIn("go: 2, ruby: 1", project[0].detail)

    def test_arestas_cortadas_saem_por_arquivo_e_no_total_do_projeto(self) -> None:
        spots = blind_spots.build(blind_spots.Observed(
            seeds=(_facts("a.cs", "csharp", dropped=7),), reached=(_facts("b.cs", "csharp"), _facts("c.cs", "csharp", dropped=1)),
            dropped_files=3, dropped_edges=40,
        ))

        cut = [spot for spot in spots if spot.kind == blind_spots.EDGES_CUT]
        self.assertEqual(["a.cs", "c.cs", None], [spot.where for spot in cut])
        self.assertIn("3 arquivo(s)", cut[-1].detail)
        self.assertIn("40", cut[-1].detail)

    def test_dependentes_cortados_pelo_indice_dizem_o_teto(self) -> None:
        spots = blind_spots.build(blind_spots.Observed(dependents_cut=("src/base.ts",)))

        found = [spot for spot in spots if spot.kind == blind_spots.DEPENDENTS_CUT]
        self.assertEqual(["src/base.ts"], [spot.where for spot in found])
        self.assertIn(str(graph.MAX_INCOMING), found[0].detail)

    def test_mapa_velho_so_e_dito_quando_o_disco_foi_conferido(self) -> None:
        unchecked = blind_spots.build(blind_spots.Observed())
        checked = blind_spots.build(blind_spots.Observed(disk_checked=True, stale=("a.ts",)))

        self.assertIn(blind_spots.STALE_UNCHECKED, _kinds(unchecked))
        self.assertNotIn(blind_spots.STALE_UNCHECKED, _kinds(checked))
        self.assertEqual(["a.ts"], [spot.where for spot in checked if spot.kind == blind_spots.STALE_MAP])

    def test_a_lista_inteira_e_a_parte_do_indice_seguida_da_parte_do_disco(self) -> None:
        observed = blind_spots.Observed(
            seeds=(_facts("a.ts", "typescript"),), dependents_cut=("src/base.ts",), ambiguous=1, disk_checked=True, stale=("a.ts", "b.ts"),
        )

        self.assertEqual(blind_spots.build(observed), (*blind_spots.from_graph(observed), *blind_spots.from_disk(observed.stale, observed.disk_checked)))

    def test_a_parte_do_indice_nao_depende_do_disco(self) -> None:
        base = blind_spots.Observed(seeds=(_facts("a.ts", "typescript"),))
        moved = blind_spots.Observed(seeds=(_facts("a.ts", "typescript"),), disk_checked=True, stale=("a.ts",))

        self.assertEqual(blind_spots.from_graph(base), blind_spots.from_graph(moved))
        self.assertEqual([blind_spots.STALE_UNCHECKED], _kinds(blind_spots.from_disk((), False)))
        self.assertEqual([], list(blind_spots.from_disk((), True)))

    def test_chave_ambigua_e_contada(self) -> None:
        spots = blind_spots.build(blind_spots.Observed(ambiguous=2))

        found = [spot for spot in spots if spot.kind == blind_spots.AMBIGUOUS_EDGES]
        self.assertEqual(1, len(found))
        self.assertIn("2 dependente(s)", found[0].detail)

    def test_uma_situacao_com_centenas_de_arquivos_sai_cortada_com_a_contagem(self) -> None:
        files = tuple(f"src/f{n:03d}.ts" for n in range(blind_spots.MAX_WHERE + 5))

        spots = blind_spots.build(blind_spots.Observed(disk_checked=True, stale=files))

        self.assertEqual(blind_spots.MAX_WHERE, len([spot for spot in spots if spot.kind == blind_spots.STALE_MAP]))
        more = [spot for spot in spots if spot.kind == blind_spots.MORE]
        self.assertEqual(1, len(more))
        self.assertIn("Mais 5 arquivo(s)", more[0].detail)

    def test_nenhum_texto_tem_travessao(self) -> None:
        spots = blind_spots.build(blind_spots.Observed(
            seeds=(FileFacts("a.go", graph.UNMAPPED, "text", 1, "go"), FileFacts("b.cs", graph.READ, "csharp", 1), FileFacts("c.ts", graph.NOT_INDEXED)),
            reached=(_facts("d.py", "python"), _facts("E.java", "java"), _facts("f.js", "javascript"), _facts("g.kt", "kotlin")),
            stale=("x",), dependents_cut=("y",), unmapped=(("go", 1),), dropped_files=1, dropped_edges=1, ambiguous=1,
        ))

        for spot in spots:
            self.assertNotIn("\u2014", spot.detail)
            self.assertNotIn("\u2013", spot.detail)
            self.assertTrue(spot.detail)


if __name__ == "__main__":
    unittest.main()
