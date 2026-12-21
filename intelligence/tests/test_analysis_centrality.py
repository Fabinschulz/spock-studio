"""Grau, PageRank e betweenness aproximado em Python puro: valores conhecidos de grafos pequenos, invariantes e comparação com contas feitas por outro caminho."""

import random
import unittest
from collections import deque

import _paths  # noqa: F401

from knowledge.analysis import centrality, digraph


def _graph(nodes: str, *edges: str) -> digraph.Digraph:
    return digraph.build(list(nodes), [(item[0], item[1]) for item in edges])


def _random_graph(rng: random.Random, count: int, density: float) -> digraph.Digraph:
    names = [f"n{node:03d}" for node in range(count)]
    return digraph.build(names, [(a, b) for a in names for b in names if a != b and rng.random() < density])


def _reference_pagerank(graph: digraph.Digraph, damping: float = 0.85) -> list[float]:
    """A conta direta: a mesma definição, iterada até a diferença sumir, sem a tolerância do motor."""
    count = len(graph)
    rank = [1 / count] * count
    for _ in range(2000):
        fresh = [(1 - damping) / count] * count
        for node in range(count):
            targets = graph.successors[node]
            for target in targets or range(count):
                fresh[target] += damping * rank[node] / (len(targets) or count)
        rank = fresh
    return rank


def _brute_force_betweenness(graph: digraph.Digraph, sources: tuple[int, ...]) -> list[float]:
    """Contagem de caminhos mínimos por pares (origem, destino), sem Brandes: a definição, para conferir a versão que acumula."""
    count = len(graph)
    distance: dict[int, list[int]] = {}
    paths: dict[int, list[int]] = {}
    for source in range(count):
        dist, sigma = [-1] * count, [0] * count
        dist[source], sigma[source] = 0, 1
        queue = deque([source])
        while queue:
            node = queue.popleft()
            for nxt in graph.successors[node]:
                if dist[nxt] < 0:
                    dist[nxt] = dist[node] + 1
                    queue.append(nxt)
                if dist[nxt] == dist[node] + 1:
                    sigma[nxt] += sigma[node]
        distance[source], paths[source] = dist, sigma
    total = [0.0] * count
    for source in sources:
        for target in range(count):
            if target == source or distance[source][target] < 0:
                continue
            for node in range(count):
                if node in (source, target) or distance[source][node] < 0 or distance[node][target] < 0:
                    continue
                if distance[source][node] + distance[node][target] == distance[source][target]:
                    total[node] += paths[source][node] * paths[node][target] / paths[source][target]
    return [value * count / len(sources) for value in total]


class PageRankTests(unittest.TestCase):
    def test_dois_nos_em_cadeia_batem_com_a_solucao_algebrica(self) -> None:
        # a -> b: r_b = 0,925 / 1,425 e r_a = 1 - r_b (a massa de b, que não depende de ninguém, é repartida por igual).
        found = centrality.pagerank(_graph("ab", "ab"))

        self.assertAlmostEqual(0.350877, found.scores[0], places=4)
        self.assertAlmostEqual(0.649123, found.scores[1], places=4)

    def test_um_ciclo_simetrico_reparte_igual(self) -> None:
        found = centrality.pagerank(_graph("abc", "ab", "bc", "ca"))

        for score in found.scores:
            self.assertAlmostEqual(1 / 3, score, places=6)

    def test_quem_muitos_usam_tem_o_maior_valor(self) -> None:
        found = centrality.pagerank(_graph("habcde", "ah", "bh", "ch", "dh", "eh", "ab"))

        # Nós em ordem de caminho: a, b, c, d, e, h. O hub h recebe de todos; b recebe só de a.
        order = centrality.positions(found.scores)
        self.assertEqual(1, order[5])

    def test_a_soma_e_um_mesmo_com_nos_sem_dependencia_e_isolados(self) -> None:
        rng = random.Random(7)
        for _ in range(30):
            graph = _random_graph(rng, rng.randint(1, 25), rng.random() * 0.2)
            self.assertAlmostEqual(1.0, sum(centrality.pagerank(graph).scores), places=9)

    def test_confere_com_a_iteracao_sem_tolerancia(self) -> None:
        rng = random.Random(11)
        for _ in range(10):
            graph = _random_graph(rng, 20, 0.12)
            found = centrality.pagerank(graph)
            for score, expected in zip(found.scores, _reference_pagerank(graph), strict=True):
                self.assertAlmostEqual(expected, score, delta=1e-4)

    def test_converge_dentro_do_teto_e_diz_quantas_iteracoes_levou(self) -> None:
        found = centrality.pagerank(_random_graph(random.Random(5), 60, 0.05))

        self.assertTrue(found.converged)
        self.assertLess(found.iterations, centrality.MAX_ITERATIONS)

    def test_no_teto_de_iteracoes_sem_convergir_a_resposta_diz_que_nao_convergiu(self) -> None:
        found = centrality.pagerank(_random_graph(random.Random(5), 60, 0.05), max_iterations=1)

        self.assertFalse(found.converged)
        self.assertEqual(1, found.iterations)
        self.assertAlmostEqual(1.0, sum(found.scores), places=9)

    def test_o_mesmo_grafo_da_o_mesmo_resultado(self) -> None:
        graph = _random_graph(random.Random(9), 40, 0.08)

        self.assertEqual(centrality.pagerank(graph), centrality.pagerank(graph))

    def test_grafo_vazio(self) -> None:
        self.assertEqual(centrality.PageRank((), 0, True), centrality.pagerank(digraph.build([], [])))


class BetweennessTests(unittest.TestCase):
    def test_o_no_do_meio_de_uma_cadeia_intermedia_o_unico_caminho(self) -> None:
        self.assertEqual((0.0, 1.0, 0.0), centrality.betweenness(_graph("abc", "ab", "bc")))

    def test_dois_caminhos_iguais_dividem_o_credito(self) -> None:
        found = centrality.betweenness(_graph("abcd", "ab", "ac", "bd", "cd"))

        self.assertEqual((0.0, 0.5, 0.5, 0.0), found)

    def test_com_todos_os_nos_como_pivo_e_o_valor_exato(self) -> None:
        rng = random.Random(13)
        for _ in range(12):
            graph = _random_graph(rng, rng.randint(2, 14), 0.2)
            expected = _brute_force_betweenness(graph, tuple(range(len(graph))))
            for value, exact in zip(centrality.betweenness(graph, pivots=len(graph)), expected, strict=True):
                self.assertAlmostEqual(exact, value, places=9)

    def test_com_pivos_fixos_e_a_soma_dos_pivos_na_escala_do_total(self) -> None:
        graph = _random_graph(random.Random(17), 30, 0.1)
        pivots = centrality.pivot_nodes(len(graph), 10)

        expected = _brute_force_betweenness(graph, pivots)
        for value, exact in zip(centrality.betweenness(graph, pivots=10), expected, strict=True):
            self.assertAlmostEqual(exact, value, places=9)

    def test_a_ponte_unica_entre_dois_grupos_lidera_no_exato_e_no_aproximado(self) -> None:
        left = [(a, b) for a in "abcd" for b in "abcd" if a != b]
        right = [(a, b) for a in "efgh" for b in "efgh" if a != b]
        graph = digraph.build(list("abcdefghz"), [*left, *right, ("d", "z"), ("z", "e"), ("e", "z"), ("z", "d")])

        exact = centrality.betweenness(graph, pivots=len(graph))
        approximate = centrality.betweenness(graph, pivots=5)
        bridge = graph.nodes.index("z")
        self.assertEqual(1, centrality.positions(exact)[bridge])
        self.assertEqual(1, centrality.positions(approximate)[bridge])

    def test_o_mesmo_indice_da_os_mesmos_pivos_e_os_mesmos_numeros(self) -> None:
        graph = _random_graph(random.Random(19), 50, 0.06)

        self.assertEqual(centrality.pivot_nodes(50, 10), centrality.pivot_nodes(50, 10))
        self.assertEqual(centrality.betweenness(graph, pivots=10), centrality.betweenness(graph, pivots=10))

    def test_os_pivos_sao_distintos_estao_no_grafo_e_cobrem_todo_ele_quando_pedem_mais_que_os_nos(self) -> None:
        for count, wanted in ((100, 10), (7, 3), (1000, 100), (101, 100)):
            chosen = centrality.pivot_nodes(count, wanted)
            self.assertEqual(wanted, len(chosen))
            self.assertEqual(len(chosen), len(set(chosen)))
            self.assertTrue(all(0 <= node < count for node in chosen))
        self.assertEqual(tuple(range(5)), centrality.pivot_nodes(5, 100))

    def test_a_semente_so_desloca_a_amostra(self) -> None:
        self.assertNotEqual(centrality.pivot_nodes(100, 10, seed=1), centrality.pivot_nodes(100, 10, seed=2))
        self.assertEqual(10, len(centrality.pivot_nodes(100, 10, seed=2)))

    def test_grafo_vazio(self) -> None:
        self.assertEqual((), centrality.betweenness(digraph.build([], [])))


class ProfileTests(unittest.TestCase):
    def test_grau_de_entrada_e_de_saida_e_posicoes(self) -> None:
        found = centrality.profile(_graph("abcd", "ad", "bd", "cd", "ab"))

        self.assertEqual((0, 1, 0, 3), found.in_degree)
        self.assertEqual((2, 1, 1, 0), found.out_degree)
        self.assertEqual(1, found.pagerank_position[3])
        self.assertEqual(sorted(found.pagerank_position), list(range(1, 5)))
        self.assertEqual(4, found.pivots)

    def test_empate_de_posicao_e_desfeito_pelo_indice(self) -> None:
        self.assertEqual((1, 2, 3), centrality.positions((0.5, 0.5, 0.1)))

    def test_pivos_nunca_passam_do_numero_de_nos(self) -> None:
        self.assertEqual(3, centrality.profile(_graph("abc", "ab")).pivots)


class ScaleTests(unittest.TestCase):
    def test_dez_mil_nos_com_ciclos_terminam_com_os_invariantes(self) -> None:
        rng = random.Random(23)
        names = [f"f{node:05d}" for node in range(10_000)]
        edges = [(names[node], names[rng.randrange(node)]) for node in range(1, 10_000) for _ in range(3)]
        edges += [(names[rng.randrange(10_000)], names[rng.randrange(10_000)]) for _ in range(500)]
        graph = digraph.build(names, edges)

        found = centrality.profile(graph)

        self.assertTrue(found.pagerank.converged)
        self.assertAlmostEqual(1.0, sum(found.pagerank.scores), places=6)
        self.assertEqual(100, found.pivots)
        self.assertEqual(10_000, len(found.betweenness))


if __name__ == "__main__":
    unittest.main()
