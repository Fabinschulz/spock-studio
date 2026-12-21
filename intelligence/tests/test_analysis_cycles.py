"""Os ciclos de dependência: Tarjan iterativo sobre o grafo em memória, conferido contra uma busca de alcançabilidade e em grafos fundos demais para a recursão."""

import random
import sys
import unittest

import _paths  # noqa: F401
from support_attention import project

from knowledge.analysis import cycles, digraph


def _graph(nodes: str, *edges: str) -> digraph.Digraph:
    return digraph.build(list(nodes), [(item[0], item[1]) for item in edges])


def _sets(found: cycles.Cycles) -> list[tuple[str, ...]]:
    return [component.nodes for component in found.components]


def _reference_components(count: int, edges: set[tuple[int, int]]) -> set[frozenset[int]]:
    """Dois nós estão no mesmo componente quando cada um alcança o outro; só os componentes cíclicos (dois nós ou mais, ou com laço) interessam."""
    reach = [{node} for node in range(count)]
    changed = True
    while changed:
        changed = False
        for source, target in edges:
            before = len(reach[source])
            reach[source] |= reach[target]
            changed |= len(reach[source]) != before
    found = set()
    for node in range(count):
        group = frozenset(other for other in range(count) if other in reach[node] and node in reach[other])
        if len(group) > 1 or (node, node) in edges:
            found.add(group)
    return found


class FindTests(unittest.TestCase):
    def test_um_ciclo_simples_e_o_exemplo_o_percorre_todo(self) -> None:
        found = cycles.find(_graph("abcd", "ab", "bc", "ca", "cd"))

        self.assertEqual([("a", "b", "c")], _sets(found))
        self.assertEqual(3, found.components[0].size)
        self.assertEqual(("a", "b", "c"), found.components[0].example)

    def test_grafo_sem_ciclo_nao_tem_componente(self) -> None:
        self.assertEqual([], _sets(cycles.find(_graph("abc", "ab", "bc", "ac"))))

    def test_um_no_que_depende_de_si_mesmo_e_um_ciclo_de_um(self) -> None:
        found = cycles.find(_graph("abc", "aa", "ab"))

        self.assertEqual([("a",)], _sets(found))
        self.assertEqual(("a",), found.components[0].example)

    def test_um_no_sozinho_sem_laco_nao_e_ciclo(self) -> None:
        self.assertEqual([], _sets(cycles.find(_graph("a"))))

    def test_varios_componentes_saem_do_maior_para_o_menor_e_em_empate_pelo_caminho(self) -> None:
        found = cycles.find(_graph("abcdefghi", "ab", "ba", "cd", "de", "ec", "fg", "gf", "hh", "ah"))

        self.assertEqual([("c", "d", "e"), ("a", "b"), ("f", "g"), ("h",)], _sets(found))

    def test_dois_ciclos_que_dividem_um_no_sao_um_componente(self) -> None:
        found = cycles.find(_graph("abcde", "ab", "ba", "bc", "cd", "db", "de"))

        self.assertEqual([("a", "b", "c", "d")], _sets(found))

    def test_o_exemplo_e_um_ciclo_curto_dentro_do_componente(self) -> None:
        # a -> b -> c -> d -> a é longo; a -> c -> a é curto e passa pelo mesmo nó de partida.
        found = cycles.find(_graph("abcd", "ab", "bc", "cd", "da", "ac", "ca"))

        self.assertEqual(("a", "c"), found.components[0].example)

    def test_cada_no_sabe_o_componente_a_que_pertence(self) -> None:
        found = cycles.find(_graph("abcd", "ab", "ba", "cd"))

        self.assertEqual(("a", "b"), found.of("a").nodes)
        self.assertIsNone(found.of("c"))
        self.assertIsNone(found.of("fora"))

    def test_o_resultado_nao_depende_da_ordem_das_arestas(self) -> None:
        edges = ["ab", "bc", "ca", "cd", "de", "ed", "ee"]
        shuffled = list(edges)
        random.Random(3).shuffle(shuffled)

        self.assertEqual(cycles.find(_graph("abcde", *edges)), cycles.find(_graph("abcde", *shuffled)))

    def test_confere_com_a_alcancabilidade_em_grafos_aleatorios_pequenos(self) -> None:
        rng = random.Random(20261221)
        for round_ in range(150):
            count = rng.randint(1, 12)
            edges = {(rng.randrange(count), rng.randrange(count)) for _ in range(rng.randint(0, 3 * count))}
            graph = digraph.build([f"n{node:02d}" for node in range(count)], [(f"n{a:02d}", f"n{b:02d}") for a, b in edges])
            found = cycles.find(graph)
            with self.subTest(round=round_):
                self.assertEqual(_reference_components(count, edges), {frozenset(int(name[1:]) for name in component.nodes) for component in found.components})
                for component in found.components:
                    example = component.example
                    self.assertTrue(set(example) <= set(component.nodes))
                    self.assertEqual(len(example), len(set(example)))
                    for source, target in zip(example, example[1:] + example[:1], strict=True):
                        self.assertIn(graph.nodes.index(target), graph.successors[graph.nodes.index(source)])


class DeepGraphTests(unittest.TestCase):
    def test_uma_cadeia_de_20_mil_nos_fechada_em_ciclo_nao_estoura_a_pilha(self) -> None:
        size = 20_000
        names = [f"f{node:05d}" for node in range(size)]
        graph = digraph.build(names, [(names[node], names[(node + 1) % size]) for node in range(size)])
        limit = sys.getrecursionlimit()
        sys.setrecursionlimit(100)
        try:
            found = cycles.find(graph)
        finally:
            sys.setrecursionlimit(limit)

        self.assertEqual(1, len(found.components))
        self.assertEqual(size, found.components[0].size)
        self.assertEqual(size, len(found.components[0].example))

    def test_uma_cadeia_sem_ciclo_de_20_mil_nos_nao_acha_nada(self) -> None:
        names = [f"f{node:05d}" for node in range(20_000)]

        self.assertEqual([], _sets(cycles.find(digraph.build(names, zip(names, names[1:], strict=False)))))


class DependencyGraphTests(unittest.TestCase):
    def test_so_imports_e_uses_formam_ciclo_e_os_testes_ficam_de_fora(self) -> None:
        graph = project(
            ["a.ts", "b.ts", "c.ts", "tests/a.test.ts"],
            [("a.ts", "b.ts"), ("b.ts", "a.ts", "tests"), ("c.ts", "a.ts", "uses", "inferred"), ("tests/a.test.ts", "a.ts", "tests")],
        )

        self.assertEqual([], _sets(cycles.find(digraph.dependencies(graph))))

    def test_relacao_ambigua_ou_quebrada_nao_forma_ciclo(self) -> None:
        graph = project(["a.ts", "b.ts"], [("a.ts", "b.ts"), ("b.ts", "a.ts", "imports", "ambiguous")])
        broken = project(["a.ts", "b.ts"], [("a.ts", "b.ts"), ("b.ts", "a.ts", "uses", "broken")])

        self.assertEqual([], _sets(cycles.find(digraph.dependencies(graph))))
        self.assertEqual([], _sets(cycles.find(digraph.dependencies(broken))))

    def test_uma_aresta_repetida_ou_para_fora_do_projeto_vale_uma_ou_nenhuma(self) -> None:
        graph = digraph.build(["a", "b"], [("a", "b"), ("a", "b"), ("a", "fora")])

        self.assertEqual(1, graph.edge_count)

    def test_ciclo_entre_modulos_so_conta_a_fronteira(self) -> None:
        graph = project(
            ["core/a.ts", "core/b.ts", "web/c.ts", "web/d.ts"],
            [("core/a.ts", "core/b.ts"), ("core/b.ts", "web/c.ts"), ("web/c.ts", "web/d.ts"), ("web/d.ts", "core/a.ts")],
        )

        self.assertEqual([("core/a.ts", "core/b.ts", "web/c.ts", "web/d.ts")], _sets(cycles.find(digraph.dependencies(graph))))
        modules = cycles.find(digraph.between_modules(graph))
        self.assertEqual([("core", "web")], _sets(modules))
        self.assertEqual(("core", "web"), modules.components[0].example)

    def test_dependencia_de_um_so_sentido_entre_modulos_nao_e_ciclo(self) -> None:
        graph = project(["core/a.ts", "web/c.ts"], [("web/c.ts", "core/a.ts")])

        self.assertEqual([], _sets(cycles.find(digraph.between_modules(graph))))


if __name__ == "__main__":
    unittest.main()
