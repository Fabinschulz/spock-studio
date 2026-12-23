"""A travessia reversa sobre arestas em memória: ciclos, diamantes, concentradores, dúvida, força e cortes exatos."""

import unittest

import _paths  # noqa: F401
from support_analysis import edge, incoming_of

from knowledge.analysis import traversal


def _walk(edges, seeds=("s",), depth=3, **options):
    options.setdefault("max_per_depth", 100)
    options.setdefault("max_total", 1000)
    return traversal.walk(list(seeds), incoming_of(*edges), depth=depth, **options)


def _files(found: traversal.Walk) -> list[str]:
    return [item.file for item in found.reached]


class ReachTests(unittest.TestCase):
    def test_a_profundidade_1_e_so_quem_depende_direto(self) -> None:
        found = _walk([edge("a", "s"), edge("b", "s", "uses", "inferred"), edge("c", "a")], depth=1)

        self.assertEqual({"a": 1, "b": 1}, {item.file: item.distance for item in found.reached})
        self.assertEqual({"a": "imports", "b": "uses"}, {item.file: item.kind for item in found.reached})

    def test_cada_arquivo_sai_com_a_menor_distancia_e_o_caminho_da_semente_ate_ele(self) -> None:
        found = _walk([edge("a", "s"), edge("b", "a"), edge("c", "b"), edge("c", "s")])

        by_file = {item.file: item for item in found.reached}
        self.assertEqual(1, by_file["c"].distance)
        self.assertEqual(("s", "c"), by_file["c"].path)
        self.assertEqual(("s", "a", "b"), by_file["b"].path)
        self.assertEqual(2, len(by_file["b"].hops))
        self.assertEqual(["s", "a"], [hop.target for hop in by_file["b"].hops])
        self.assertEqual(["a", "b"], [hop.source for hop in by_file["b"].hops])

    def test_um_ciclo_nao_repete_arquivo_nem_devolve_a_semente(self) -> None:
        found = _walk([edge("a", "s"), edge("b", "a"), edge("s", "b")], depth=6)

        self.assertEqual(["a", "b"], _files(found))

    def test_um_diamante_sai_uma_vez_pelo_caminho_mais_firme(self) -> None:
        found = _walk([edge("x", "s", "uses", "inferred"), edge("y", "s"), edge("z", "x"), edge("z", "y")])

        reached = {item.file: item for item in found.reached}
        self.assertEqual(["y", "x", "z"], _files(found))
        self.assertEqual(("s", "y", "z"), reached["z"].path)
        self.assertEqual(("strong", "extracted"), (reached["z"].strength, reached["z"].path_confidence))

    def test_a_distancia_vale_mais_que_a_forca_do_caminho(self) -> None:
        found = _walk([edge("a", "s", "uses", "inferred"), edge("b", "s"), edge("c", "b"), edge("a", "c")])

        reached = {item.file: item for item in found.reached}
        self.assertEqual((1, "probable"), (reached["a"].distance, reached["a"].strength))

    def test_uma_aresta_inferida_rebaixa_o_caminho_inteiro_e_o_que_vem_antes_continua_forte(self) -> None:
        found = _walk([edge("a", "s"), edge("b", "a", "uses", "inferred"), edge("c", "b")])

        reached = {item.file: item for item in found.reached}
        self.assertEqual("strong", reached["a"].strength)
        self.assertEqual(("probable", "inferred"), (reached["b"].strength, reached["b"].path_confidence))
        self.assertEqual(("probable", "inferred"), (reached["c"].strength, reached["c"].path_confidence))

    def test_a_declared_conta_como_firme(self) -> None:
        found = _walk([edge("a", "s", "uses", "declared")], depth=1)

        self.assertEqual("strong", found.reached[0].strength)

    def test_aresta_ambigua_entra_como_possivel_com_os_candidatos_e_nao_e_atravessada(self) -> None:
        found = _walk([edge("a", "s", "imports", "ambiguous", candidates=("s", "t")), edge("b", "a")])

        self.assertEqual(["a"], _files(found))
        item = found.reached[0]
        self.assertEqual(("possible", "ambiguous"), (item.strength, item.path_confidence))
        self.assertEqual((("s", "t"), 2), (item.candidates, item.candidates_total))

    def test_a_aresta_firme_do_mesmo_salto_vence_a_ambigua(self) -> None:
        found = _walk([edge("a", "s", "imports", "ambiguous", candidates=("s", "t")), edge("a", "s", "uses", "inferred"), edge("b", "a")])

        self.assertEqual(["a", "b"], _files(found))
        self.assertEqual("probable", found.reached[0].strength)
        self.assertEqual((), found.reached[0].candidates)

    def test_quem_chegou_pela_duvida_nao_abre_caminho_para_o_que_depende_dele(self) -> None:
        found = _walk([edge("a", "s", "imports", "ambiguous", candidates=("s", "t")), edge("b", "a"), edge("b", "t")], seeds=("s",))

        self.assertEqual(["a"], _files(found))

    def test_broken_nao_e_atravessada(self) -> None:
        self.assertEqual([], _files(_walk([edge("a", "s", "uses", "broken")])))

    def test_o_piso_de_confianca_corta_o_que_esta_abaixo(self) -> None:
        edges = [edge("a", "s"), edge("b", "s", "uses", "inferred"), edge("c", "s", "imports", "ambiguous", candidates=("s", "t"))]

        self.assertEqual(["a"], _files(_walk(edges, floor="extracted")))
        self.assertEqual(["a", "b"], _files(_walk(edges, floor="inferred")))
        self.assertEqual(["a", "b", "c"], _files(_walk(edges)))

    def test_o_filtro_de_tipo_olha_o_tipo_com_que_a_relacao_aparece(self) -> None:
        edges = [edge("a", "s"), edge("b", "s", "uses", "inferred"), edge("t", "s", "tests", "inferred")]

        self.assertEqual(["a"], _files(_walk(edges, kinds=("imports",))))
        self.assertEqual(["t"], _files(_walk(edges, kinds=("tests",))))

    def test_varias_sementes_valem_a_menor_distancia_e_nenhuma_sai_como_alcancada(self) -> None:
        found = _walk([edge("s2", "s"), edge("a", "s"), edge("a2", "s2"), edge("b", "a2")], seeds=("s", "s2"))

        reached = {item.file: item for item in found.reached}
        self.assertEqual({"a", "a2", "b"}, set(reached))
        self.assertEqual(("s2", "a2"), reached["a2"].path)
        self.assertEqual(("s", "a"), reached["a"].path)

    def test_a_ordem_e_salto_depois_forca_depois_nome(self) -> None:
        found = _walk([edge("z", "s"), edge("m", "s", "uses", "inferred"), edge("b", "s"), edge("k", "z")])

        self.assertEqual(["b", "z", "m", "k"], _files(found))

    def test_a_evidencia_acompanha_cada_aresta_do_caminho(self) -> None:
        found = _walk([edge("a", "s", lines=(3, 4)), edge("b", "a", lines=(9, 9)), edge("c", "b")])

        evidence = {item.file: [(hop.evidence.file, hop.evidence.start_line) if hop.evidence else None for hop in item.hops] for item in found.reached}
        self.assertEqual([("a", 3), ("b", 9)], evidence["b"])
        self.assertEqual([("a", 3), ("b", 9), None], evidence["c"])

    def test_sem_dependentes_o_resultado_e_vazio_e_sem_corte(self) -> None:
        found = _walk([edge("a", "x")])

        self.assertEqual((), found.reached)
        self.assertEqual((0, ()), (found.cut.omitted, found.cut.by_depth))

    def test_a_profundidade_para_a_busca_sem_pedir_o_salto_seguinte(self) -> None:
        asked: list[str] = []
        lookup = incoming_of(edge("a", "s"), edge("b", "a"), edge("c", "b"))

        def spy(path: str):
            asked.append(path)
            return lookup(path)

        traversal.walk(["s"], spy, depth=2, max_per_depth=10, max_total=10)

        self.assertEqual(["s", "a"], asked)


class CutTests(unittest.TestCase):
    def _hub(self, count: int, deeper: bool = False) -> list:
        edges = [edge(f"d{n:02d}", "s") for n in range(count)]
        if deeper:
            edges += [edge(f"e{n:02d}", f"d{n:02d}") for n in range(count)]
        return edges

    def test_o_teto_por_salto_corta_os_ultimos_e_conta_o_que_cortou(self) -> None:
        found = _walk(self._hub(10), max_per_depth=4)

        self.assertEqual(["d00", "d01", "d02", "d03"], _files(found))
        self.assertEqual(((1, 6),), found.cut.by_depth)
        self.assertEqual((0, 6), (found.cut.by_total, found.cut.omitted))

    def test_o_corte_tira_primeiro_os_mais_fracos(self) -> None:
        edges = [edge(f"a{n}", "s", "uses", "inferred") for n in range(3)] + [edge("z", "s")]

        found = _walk(edges, max_per_depth=2)

        self.assertEqual(["z", "a0"], _files(found))
        self.assertEqual(((1, 2),), found.cut.by_depth)

    def _mixed(self, production: int, tests: int) -> list:
        return [edge(f"a{n:02d}", "s", "uses", "inferred") for n in range(production)] + [edge(f"z{n:02d}", "s", "tests", "inferred") for n in range(tests)]

    def test_um_decimo_das_vagas_e_dos_testes_mesmo_que_o_nome_deles_venha_por_ultimo(self) -> None:
        found = _walk(self._mixed(30, 10), max_per_depth=20)

        self.assertEqual([*(f"a{n:02d}" for n in range(18)), "z00", "z01"], _files(found))
        self.assertEqual((((1, 20),), 20), (found.cut.by_depth, found.cut.omitted))

    def test_a_reserva_e_um_minimo_e_nao_limita_os_testes_que_ja_entravam(self) -> None:
        edges = [edge(f"b{n:02d}", "s", "tests", "inferred") for n in range(15)] + [edge(f"c{n:02d}", "s", "uses", "inferred") for n in range(30)]

        self.assertEqual([*(f"b{n:02d}" for n in range(15)), *(f"c{n:02d}" for n in range(5))], _files(_walk(edges, max_per_depth=20)))
        self.assertEqual(["a00", "a01", "a02", *(f"z{n:02d}" for n in range(17))], _files(_walk(self._mixed(3, 30), max_per_depth=20)))
        self.assertEqual([*(f"a{n:02d}" for n in range(19)), "z00"], _files(_walk(self._mixed(30, 1), max_per_depth=20)))

    def test_o_teto_total_tambem_guarda_as_vagas_dos_testes(self) -> None:
        edges = [edge("d", "s")] + [edge(f"a{n:02d}", "d") for n in range(30)] + [edge(f"z{n:02d}", "d", "tests") for n in range(5)]

        found = _walk(edges, max_total=21)

        self.assertEqual(["d", *(f"a{n:02d}" for n in range(18)), "z00", "z01"], _files(found))
        self.assertEqual((15, 15), (found.cut.by_total, found.cut.omitted))

    def test_o_teto_total_para_a_travessia_e_conta_o_que_viu_e_nao_mostrou(self) -> None:
        found = _walk(self._hub(5, deeper=True), max_total=7)

        self.assertEqual(7, len(found.reached))
        self.assertEqual(((), 3, 3), (found.cut.by_depth, found.cut.by_total, found.cut.omitted))

    def test_o_que_o_corte_por_salto_deixou_fora_nao_volta_em_outro_salto(self) -> None:
        edges = self._hub(6) + [edge("d05", "d00")]

        found = _walk(edges, max_per_depth=5)

        self.assertEqual(["d00", "d01", "d02", "d03", "d04"], _files(found))
        self.assertEqual(((1, 1),), found.cut.by_depth)

    def test_os_dois_cortes_somam_no_omitted(self) -> None:
        found = _walk(self._hub(10, deeper=True), max_per_depth=4, max_total=6)

        self.assertEqual(((1, 6),), found.cut.by_depth)
        # Quatro no primeiro salto cabem; do segundo, quatro candidatos (um por filho mantido) e só dois cabem.
        self.assertEqual(6, len(found.reached))
        self.assertEqual(2, found.cut.by_total)
        self.assertEqual(6 + 2, found.cut.omitted)

    def test_sem_corte_nada_e_omitido(self) -> None:
        found = _walk(self._hub(4), max_per_depth=4, max_total=4)

        self.assertEqual(4, len(found.reached))
        self.assertEqual(0, found.cut.omitted)

    def test_um_concentrador_nao_traz_o_projeto_inteiro(self) -> None:
        edges = [edge(f"a{n:03d}", "s") for n in range(500)] + [edge(f"b{n:03d}", f"a{n:03d}") for n in range(500)]

        found = _walk(edges, depth=6, max_per_depth=50, max_total=80)

        self.assertEqual(80, len(found.reached))
        self.assertEqual(((1, 450),), found.cut.by_depth)
        self.assertEqual(20, found.cut.by_total)
        self.assertEqual(2, max(item.distance for item in found.reached))


if __name__ == "__main__":
    unittest.main()
