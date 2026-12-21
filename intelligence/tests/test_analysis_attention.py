"""A atenção sobre o grafo em memória: cada sinal com o seu texto, as faixas pelas regras escritas, a ordem estável, os hubs resumidos e nenhum número de probabilidade."""

import itertools
import json
import unittest

import _paths  # noqa: F401
from support_attention import commit, evidence, metrics, project

from contracts import messages
from knowledge.analysis import attention


def _assess(files, edges=(), commits=(), violations=None, modules=None, quality=None) -> dict[str, attention.Attention]:
    found = attention.assess(evidence(project(files, edges, modules), commits, violations, quality=quality))
    return {item.file: item for item in found}


def _names(item: attention.Attention) -> list[str]:
    return [signal.name for signal in item.signals]


def _days(count: int, *files: str, month: str = "2026-12") -> list:
    return [commit(f"{month}-{day:02d}", *files) for day in range(1, count + 1)]


class ClassifyTests(unittest.TestCase):
    def test_a_tabela_de_regras(self) -> None:
        cases = {
            (): attention.LOW,
            (attention.CENTRALITY,): attention.LOW,
            (attention.UNTESTED,): attention.LOW,
            (attention.COCHANGE,): attention.LOW,
            (attention.CYCLE,): attention.MEDIUM,
            (attention.VIOLATION,): attention.MEDIUM,
            (attention.CHURN,): attention.MEDIUM,
            (attention.CENTRALITY, attention.UNTESTED): attention.MEDIUM,
            (attention.COCHANGE, attention.CENTRALITY): attention.MEDIUM,
            (attention.VIOLATION, attention.UNTESTED): attention.HIGH,
            (attention.VIOLATION, attention.COCHANGE): attention.HIGH,
            (attention.CYCLE, attention.CENTRALITY, attention.UNTESTED): attention.HIGH,
            (attention.CHURN, attention.COCHANGE, attention.UNTESTED): attention.HIGH,
            attention.SIGNALS: attention.HIGH,
            (attention.SIZE,): attention.LOW,
            (attention.COMPLEXITY,): attention.LOW,
            (attention.SIZE, attention.COMPLEXITY): attention.LOW,
            (attention.CYCLE, attention.SIZE, attention.COMPLEXITY): attention.MEDIUM,
            (attention.CHURN, attention.COCHANGE, attention.SIZE): attention.MEDIUM,
            (attention.CHURN, attention.COCHANGE, attention.UNTESTED, attention.SIZE): attention.HIGH,
        }
        for names, band in cases.items():
            with self.subTest(names=names):
                self.assertEqual(band, attention.classify(set(names)))

    def test_centralidade_e_falta_de_teste_sozinhas_nunca_chegam_a_faixa_mais_alta(self) -> None:
        for size in range(3):
            for names in itertools.combinations((attention.CENTRALITY, attention.UNTESTED), size):
                self.assertNotEqual(attention.HIGH, attention.classify(set(names)))

    def test_tamanho_e_complexidade_sao_informativos_e_nunca_mudam_a_faixa(self) -> None:
        counted = [name for name in attention.SIGNALS if name not in attention.INFORMATIVE]
        for size in range(len(counted) + 1):
            for names in itertools.combinations(counted, size):
                with self.subTest(names=names):
                    self.assertEqual(attention.classify(set(names)), attention.classify({*names, *attention.INFORMATIVE}))
        self.assertEqual({attention.SIZE, attention.COMPLEXITY}, set(attention.INFORMATIVE))
        self.assertIn("informativos", attention.INFORMATIVE_RULE)

    def test_toda_faixa_e_todo_sinal_tem_o_texto_da_regra(self) -> None:
        self.assertEqual(set(attention.BANDS), set(attention.BAND_RULES))
        self.assertEqual(set(attention.SIGNALS), set(attention.SIGNAL_RULES))
        for text in (*attention.BAND_RULES.values(), *attention.SIGNAL_RULES.values()):
            self.assertTrue(text.strip())

    def test_as_regras_dizem_os_limiares_que_o_codigo_usa(self) -> None:
        rules = attention.SIGNAL_RULES
        self.assertIn(str(attention.HIGH_IN_DEGREE), rules[attention.CENTRALITY])
        self.assertIn(str(attention.HUB_IN_DEGREE), rules[attention.CENTRALITY])
        self.assertIn(str(attention.CHURN_MIN_COMMITS), rules[attention.CHURN])
        self.assertIn("90", rules[attention.CHURN])
        self.assertIn(str(attention.MIN_TOGETHER), rules[attention.COCHANGE])

    def test_o_vocabulario_dos_sinais_e_o_do_contrato(self) -> None:
        self.assertEqual(messages.ATTENTION_SIGNALS, attention.SIGNALS)
        self.assertEqual(("baixa", "média", "alta atenção"), attention.BANDS)


class QualitySignalTests(unittest.TestCase):
    def _one(self, found: dict) -> attention.Attention:
        return _assess(["src/a.ts"], quality={"src/a.ts": found})["src/a.ts"]

    def test_o_arquivo_grande_ganha_size_no_limite_e_nao_abaixo(self) -> None:
        at = self._one(metrics(attention.quality.FILE_MAX_CODE_LINES, methods=12))
        below = self._one(metrics(attention.quality.FILE_MAX_CODE_LINES - 1))

        signal = next(item for item in at.signals if item.name == attention.SIZE)
        self.assertEqual(f"{attention.quality.FILE_MAX_CODE_LINES} linhas de código (limite {attention.quality.FILE_MAX_CODE_LINES}); 12 métodos", signal.value)
        self.assertEqual(attention.SIGNAL_RULES[attention.SIZE], signal.rule)
        self.assertEqual([], _names(below))

    def test_cada_medida_de_metodo_dispara_a_complexidade_sozinha_e_o_texto_diz_qual_metodo(self) -> None:
        cases = {
            "linhas": (metrics(longest=("Pedido.Obter", 10, attention.quality.METHOD_MAX_LINES)), "Pedido.Obter (linha 10) tem 100 linhas (limite 100)"),
            "ramificações": (metrics(branches=("f", 3, attention.quality.METHOD_MAX_BRANCHES)), "f (linha 3) tem 20 pontos de decisão (limite 20)"),
            "aninhamento": (metrics(depth=("g", 7, attention.quality.METHOD_MAX_DEPTH)), "g (linha 7) tem 5 níveis de aninhamento (limite 5)"),
        }
        for label, (found, text) in cases.items():
            with self.subTest(label):
                signal = next(item for item in self._one(found).signals if item.name == attention.COMPLEXITY)
                self.assertEqual(text, signal.value)

    def test_uma_unidade_abaixo_do_limite_nao_dispara(self) -> None:
        found = metrics(
            longest=("a", 1, attention.quality.METHOD_MAX_LINES - 1), branches=("b", 2, attention.quality.METHOD_MAX_BRANCHES - 1),
            depth=("c", 3, attention.quality.METHOD_MAX_DEPTH - 1),
        )

        self.assertEqual([], _names(self._one(found)))

    def test_varias_medidas_acima_do_limite_saem_num_so_sinal(self) -> None:
        found = metrics(longest=("f", 1, 150), branches=("f", 1, 30), depth=("f", 1, 6))

        signals = [item for item in self._one(found).signals if item.name == attention.COMPLEXITY]
        self.assertEqual(1, len(signals))
        self.assertEqual(3, signals[0].value.count("f (linha 1)"))

    def test_arquivo_gerado_ou_sem_medida_nao_tem_sinal_de_qualidade(self) -> None:
        self.assertEqual([], _names(self._one(metrics(900, longest=("f", 1, 500), generated=True))))
        self.assertEqual([], _names(_assess(["src/a.ts"])["src/a.ts"]))

    def test_so_tamanho_e_complexidade_deixam_o_arquivo_na_faixa_baixa_mas_listado(self) -> None:
        found = self._one(metrics(900, longest=("f", 1, 500)))

        self.assertEqual(attention.LOW, found.band)
        self.assertEqual([attention.SIZE, attention.COMPLEXITY], _names(found))
        self.assertIn(f"Neste arquivo: {attention.SIZE}, {attention.COMPLEXITY}.", found.rule_text)

    def test_o_informativo_so_desempata_dentro_da_faixa_e_da_contagem_dos_sinais_que_contam(self) -> None:
        cycle = [("src/a.ts", "src/b.ts"), ("src/b.ts", "src/a.ts")]
        found = attention.assess(evidence(project(["src/a.ts", "src/b.ts", "src/c.ts"], cycle), quality={"src/b.ts": metrics(900, longest=("f", 1, 500)), "src/c.ts": metrics(900)}))

        # a e b têm o mesmo sinal que conta (ciclo) e a mesma faixa; b tem mais dois informativos e vem antes. c só tem informativo: faixa baixa, por último.
        self.assertEqual(["src/b.ts", "src/a.ts", "src/c.ts"], [item.file for item in found])
        self.assertEqual([attention.MEDIUM, attention.MEDIUM, attention.LOW], [item.band for item in found])

    def test_teste_nao_entra_mesmo_grande(self) -> None:
        found = _assess(["src/a.test.ts"], quality={"src/a.test.ts": metrics(900)})

        self.assertEqual({}, found)

    def test_as_regras_dizem_os_limiares_que_o_codigo_usa(self) -> None:
        rules = attention.SIGNAL_RULES
        self.assertIn(str(attention.quality.FILE_MAX_CODE_LINES), rules[attention.SIZE])
        for limit in (attention.quality.METHOD_MAX_LINES, attention.quality.METHOD_MAX_BRANCHES, attention.quality.METHOD_MAX_DEPTH):
            self.assertIn(str(limit), rules[attention.COMPLEXITY])


class SignalTests(unittest.TestCase):
    def test_ciclo_entre_arquivos_com_o_tamanho_e_um_exemplo(self) -> None:
        found = _assess(["src/a.ts", "src/b.ts", "src/c.ts"], [("src/a.ts", "src/b.ts"), ("src/b.ts", "src/c.ts"), ("src/c.ts", "src/a.ts")])

        signal = next(item for item in found["src/b.ts"].signals if item.name == attention.CYCLE)
        self.assertIn("grupo de 3 arquivos que dependem uns dos outros em ciclo", signal.value)
        self.assertIn("src/a.ts -> src/b.ts -> src/c.ts -> src/a.ts", signal.value)
        self.assertEqual(attention.SIGNAL_RULES[attention.CYCLE], signal.rule)

    def test_arquivo_fora_do_ciclo_nao_tem_o_sinal(self) -> None:
        found = _assess(["a.ts", "b.ts", "c.ts"], [("a.ts", "b.ts"), ("b.ts", "a.ts"), ("c.ts", "a.ts")])

        self.assertNotIn(attention.CYCLE, _names(found["c.ts"]))

    def test_ciclo_entre_modulos_marca_so_os_arquivos_da_fronteira(self) -> None:
        files = ["core/a.ts", "core/b.ts", "web/c.ts", "web/d.ts"]
        found = _assess(files, [("core/a.ts", "web/c.ts"), ("web/d.ts", "core/b.ts"), ("web/c.ts", "web/d.ts")], modules=None)
        found_cycle = _assess(files, [("core/a.ts", "web/c.ts"), ("web/c.ts", "core/b.ts"), ("core/b.ts", "core/a.ts")])

        # Sem ciclo entre arquivos (a -> c -> d -> b), mas core depende de web e web de core: as pontas são os dois arquivos que cruzam a fronteira.
        self.assertEqual(["core/a.ts", "web/d.ts"], sorted(path for path, item in found.items() if attention.CYCLE in _names(item)))
        self.assertNotIn("arquivos (exemplo", next(signal.value for signal in found["core/a.ts"].signals if signal.name == attention.CYCLE))
        crossing = next(signal for signal in found_cycle["core/a.ts"].signals if signal.name == attention.CYCLE)
        self.assertIn("módulo core faz parte de um grupo de 2 módulos", crossing.value)
        self.assertIn("depende do módulo web", crossing.value)
        self.assertIn("grupo de 3 arquivos", crossing.value)

    def test_dez_dependentes_diretos_sao_centralidade_e_nove_nao(self) -> None:
        # Um concorrente com 30 dependentes fica com o topo de PageRank, então só o número de dependentes decide o caso.
        rivals = [f"src/r{number:02d}.ts" for number in range(30)]
        users = [f"src/u{number:02d}.ts" for number in range(attention.HIGH_IN_DEGREE)]
        rival_edges = [(user, "src/other.ts") for user in rivals]

        ten = _assess(["src/core.ts", "src/other.ts", *rivals, *users], [*rival_edges, *((user, "src/core.ts") for user in users)])
        nine = _assess(["src/core.ts", "src/other.ts", *rivals, *users[:-1]], [*rival_edges, *((user, "src/core.ts") for user in users[:-1])])

        signal = next(item for item in ten["src/core.ts"].signals if item.name == attention.CENTRALITY)
        self.assertEqual(f"{attention.HIGH_IN_DEGREE} dependentes diretos", signal.value)
        self.assertNotIn(attention.CENTRALITY, _names(nine["src/core.ts"]))

    def test_o_topo_de_pagerank_vale_com_poucos_dependentes_mas_nao_com_menos_que_o_minimo(self) -> None:
        few = _assess(["x.ts", "a.ts", "b.ts"], [("a.ts", "x.ts"), ("b.ts", "x.ts")])
        enough = _assess(["x.ts", "a.ts", "b.ts", "c.ts"], [("a.ts", "x.ts"), ("b.ts", "x.ts"), ("c.ts", "x.ts")])

        self.assertNotIn(attention.CENTRALITY, _names(few["x.ts"]))
        signal = next(item for item in enough["x.ts"].signals if item.name == attention.CENTRALITY)
        self.assertIn("PageRank na posição 1 de 4 arquivos ligados", signal.value)

    def test_a_ponte_entre_duas_partes_e_centralidade_mesmo_com_um_dependente(self) -> None:
        found = _assess(["a.ts", "b.ts", "c.ts"], [("a.ts", "b.ts"), ("b.ts", "c.ts")])

        signal = next(item for item in found["b.ts"].signals if item.name == attention.CENTRALITY)
        self.assertIn("ponte entre partes do projeto", signal.value)
        self.assertNotIn(attention.CENTRALITY, _names(found["a.ts"]))

    def test_churn_so_a_partir_do_minimo_de_commits_na_janela(self) -> None:
        enough = _assess(["a.ts"], commits=_days(attention.CHURN_MIN_COMMITS, "a.ts"))
        fewer = _assess(["a.ts"], commits=_days(attention.CHURN_MIN_COMMITS - 1, "a.ts"))

        signal = next(item for item in enough["a.ts"].signals if item.name == attention.CHURN)
        self.assertEqual("alterado 5 vezes em 90 dias (até 2026-12-05)", signal.value)
        self.assertEqual([], _names(fewer["a.ts"]))

    def test_commit_antigo_nao_entra_no_churn(self) -> None:
        old = _days(10, "a.ts", month="2020-01") + [commit("2026-12-01", "z.ts")]

        self.assertNotIn(attention.CHURN, _names(_assess(["a.ts", "z.ts"], commits=old)["a.ts"]))

    def test_mudanca_conjunta_sem_dependencia_direta(self) -> None:
        found = _assess(["a.ts", "b.ts"], commits=_days(attention.MIN_TOGETHER, "a.ts", "b.ts", month="2026-11"))

        signal = next(item for item in found["a.ts"].signals if item.name == attention.COCHANGE)
        self.assertEqual("muda junto de b.ts em 4 de 4 commits, sem dependência direta entre eles", signal.value)
        self.assertIn(attention.COCHANGE, _names(found["b.ts"]))

    def test_quem_ja_depende_um_do_outro_nao_tem_mudanca_conjunta_escondida(self) -> None:
        commits = _days(6, "a.ts", "b.ts")

        self.assertNotIn(attention.COCHANGE, _names(_assess(["a.ts", "b.ts"], [("a.ts", "b.ts")], commits)["a.ts"]))
        self.assertNotIn(attention.COCHANGE, _names(_assess(["a.ts", "b.ts"], [("b.ts", "a.ts")], commits)["a.ts"]))

    def test_par_que_muda_junto_em_menos_da_metade_das_vezes_nao_conta(self) -> None:
        commits = _days(attention.MIN_TOGETHER, "a.ts", "b.ts") + [commit("2026-12-20", "a.ts")] * 5

        self.assertNotIn(attention.COCHANGE, _names(_assess(["a.ts", "b.ts"], commits=commits)["a.ts"]))

    def test_a_mudanca_conjunta_diz_quantos_outros_estao_na_mesma_situacao(self) -> None:
        found = _assess(["a.ts", "b.ts", "c.ts"], commits=_days(5, "a.ts", "b.ts", "c.ts"))

        signal = next(item for item in found["a.ts"].signals if item.name == attention.COCHANGE)
        self.assertIn("(e mais 1 arquivo(s) na mesma situação)", signal.value)

    def test_violacao_de_arquitetura(self) -> None:
        found = _assess(["a.ts", "b.ts"], violations={"a.ts": 2})

        signal = next(item for item in found["a.ts"].signals if item.name == attention.VIOLATION)
        self.assertEqual("contradiz regra de arquitetura em 2 análise(s) registrada(s)", signal.value)
        self.assertEqual([], _names(found["b.ts"]))

    def test_sem_teste_direto_so_para_quem_tem_dependentes(self) -> None:
        edges = [("b.ts", "a.ts")]
        found = _assess(["a.ts", "b.ts"], edges)
        tested = _assess(["a.ts", "b.ts", "tests/a.test.ts"], [*edges, ("tests/a.test.ts", "a.ts", "tests")])

        signal = next(item for item in found["a.ts"].signals if item.name == attention.UNTESTED)
        self.assertEqual("nenhum teste aponta para ele; 1 dependentes diretos", signal.value)
        self.assertEqual([], _names(found["b.ts"]))
        self.assertEqual([], _names(tested["a.ts"]))

    def test_arquivo_de_teste_nao_entra_na_lista(self) -> None:
        found = _assess(["a.ts", "tests/a.test.ts"], [("tests/a.test.ts", "a.ts", "tests")])

        self.assertEqual({"a.ts"}, set(found))


class BandTests(unittest.TestCase):
    def test_a_faixa_e_o_texto_da_regra_acompanham_os_sinais(self) -> None:
        found = _assess(["a.ts", "b.ts", "c.ts"], [("a.ts", "b.ts"), ("b.ts", "a.ts"), ("c.ts", "a.ts")], _days(5, "a.ts"))

        item = found["a.ts"]
        self.assertEqual(attention.HIGH, item.band)
        self.assertLessEqual({attention.CYCLE, attention.CHURN, attention.UNTESTED}, set(_names(item)))
        self.assertTrue(item.rule_text.startswith("alta atenção: 3 ou mais sinais"))
        self.assertIn("Neste arquivo: ", item.rule_text)
        self.assertEqual(attention.MEDIUM, found["b.ts"].band)

    def test_violacao_somada_a_um_sinal_e_alta_atencao(self) -> None:
        found = _assess(["a.ts", "b.ts"], [("b.ts", "a.ts")], violations={"a.ts": 1})

        self.assertEqual(attention.HIGH, found["a.ts"].band)
        self.assertEqual(attention.MEDIUM, _assess(["a.ts"], violations={"a.ts": 1})["a.ts"].band)

    def test_arquivo_sem_sinal_e_baixa_e_diz_que_nenhum_vale(self) -> None:
        item = _assess(["a.ts"])["a.ts"]

        self.assertEqual((attention.LOW, ()), (item.band, item.signals))
        self.assertIn("Neste arquivo: nenhum.", item.rule_text)

    def test_um_hub_so_com_centralidade_fica_na_faixa_baixa_ou_media(self) -> None:
        users = [f"u{number:03d}.ts" for number in range(attention.HUB_IN_DEGREE + 1)]
        tested = _assess(["core.ts", "tests/core.test.ts", *users], [*((user, "core.ts") for user in users), ("tests/core.test.ts", "core.ts", "tests")])
        untested = _assess(["core.ts", *users], [(user, "core.ts") for user in users])

        self.assertEqual((attention.LOW, [attention.CENTRALITY]), (tested["core.ts"].band, _names(tested["core.ts"])))
        self.assertEqual(attention.MEDIUM, untested["core.ts"].band)
        self.assertIn(f"hub: acima de {attention.HUB_IN_DEGREE} dependentes", untested["core.ts"].signals[0].value)


class OrderTests(unittest.TestCase):
    def _project(self):
        files = ["src/a.ts", "src/b.ts", "src/c.ts", "src/d.ts", "src/e.ts", "src/f.ts"]
        edges = [("src/a.ts", "src/b.ts"), ("src/b.ts", "src/a.ts"), ("src/c.ts", "src/a.ts"), ("src/e.ts", "src/d.ts")]
        return evidence(project(files, edges), _days(5, "src/a.ts") + _days(5, "src/d.ts", month="2026-11"), {"src/f.ts": 1})

    def test_ordem_pela_faixa_depois_pelos_sinais_e_em_empate_pelo_caminho(self) -> None:
        found = attention.assess(self._project())

        bands = [attention.BANDS.index(item.band) for item in found]
        self.assertEqual(sorted(bands, reverse=True), bands)
        self.assertEqual("src/a.ts", found[0].file)
        self.assertEqual(["src/f.ts"], [item.file for item in found if item.band == attention.MEDIUM and attention.VIOLATION in _names(item)])

    def test_o_mesmo_resultado_em_toda_chamada(self) -> None:
        self.assertEqual(attention.assess(self._project()), attention.assess(self._project()))

    def test_a_ordem_nao_depende_da_ordem_em_que_os_arquivos_chegam(self) -> None:
        files = ["src/a.ts", "src/b.ts", "src/c.ts", "src/d.ts"]
        edges = [("src/a.ts", "src/b.ts"), ("src/b.ts", "src/a.ts"), ("src/c.ts", "src/a.ts")]

        forward = attention.assess(evidence(project(files, edges), _days(5, "src/a.ts")))
        backward = attention.assess(evidence(project(reversed(files), reversed(edges)), _days(5, "src/a.ts")))
        self.assertEqual(forward, backward)


class HubTests(unittest.TestCase):
    def test_os_hubs_saem_resumidos_com_o_corte_dito(self) -> None:
        users = [f"u{number:03d}.ts" for number in range(attention.HUB_IN_DEGREE + 2)]
        edges = [(user, f"hub{number:02d}.ts") for user in users for number in range(attention.MAX_HUBS_LISTED + 3)]
        found = attention.hubs(evidence(project([*users, *(f"hub{number:02d}.ts" for number in range(attention.MAX_HUBS_LISTED + 3))], edges)))

        self.assertEqual(attention.HUB_IN_DEGREE, found.threshold)
        self.assertEqual(attention.MAX_HUBS_LISTED + 3, found.total)
        self.assertEqual(attention.MAX_HUBS_LISTED, len(found.listed))
        self.assertEqual(attention.HUB_IN_DEGREE + 2, found.listed[0][1])

    def test_sem_hub_nada_e_listado(self) -> None:
        found = attention.hubs(evidence(project(["a.ts", "b.ts"], [("a.ts", "b.ts")])))

        self.assertEqual((0, ()), (found.total, found.listed))


class NoProbabilityTests(unittest.TestCase):
    def test_nenhum_campo_e_numerico_e_o_texto_nao_fala_em_nota(self) -> None:
        files = ["src/a.ts", "src/b.ts", "src/c.ts"]
        found = attention.assess(evidence(project(files, [("src/a.ts", "src/b.ts"), ("src/b.ts", "src/a.ts"), ("src/c.ts", "src/b.ts")]), _days(6, "src/b.ts"), {"src/b.ts": 1}))

        for item in found:
            self.assertIsInstance(item.band, str)
            for signal in item.signals:
                self.assertEqual((str, str, str), (type(signal.name), type(signal.value), type(signal.rule)))
        text = json.dumps([[item.rule_text, [(signal.value, signal.rule) for signal in item.signals]] for item in found], ensure_ascii=False).lower()
        for word in ("probabilit", "score", "likelihood", "chance", "nota "):
            self.assertNotIn(word, text)


if __name__ == "__main__":
    unittest.main()
