"""A régua do impacto: trava o que ``reach`` e o 1 salto preveem contra PRs e commits do Spock, por método e por linguagem, e o orçamento de tempo.

Três camadas (``evaluations/impact*.py``):

* a pontuação, a montagem dos casos e o percurso de ponta a ponta num repositório criado no teste, que rodam em qualquer máquina;
* a integridade do gabarito versionado (``datasets/impact-cases.json``): revisões, arquivos de código, sem sobreposição entre semente e verdade;
* o gate sobre o repositório do Spock, que só roda onde as revisões do gabarito existem (um clone raso de CI não as tem) e usa a medição guardada
  em pasta temporária enquanto nada que a afeta mudou (``impact.fingerprint``): a primeira vez leva alguns minutos, um índice acompanhando as bases.

O gate tem duas travas, no estilo de ``test_relations_gate.py``: **piso** (cair abaixo é regressão) e **catraca** (subir mais que ``_RATCHET`` acima do
piso também falha, até o piso acompanhar: a melhora vira número registrado em vez de ficar invisível). O critério de aceite da fase, ``reach`` a 2 ou 3
saltos com recall pelo menos 0,10 acima do 1 salto sem perder precisão (DD-PBI-6), tem o veredito por linguagem declarado em ``_VERDICT``: mudar o
veredito derruba o teste, para a conclusão não mudar sem ninguém ver.
"""

import hashlib
import json
import os
import re
import subprocess
import tempfile
import unittest
from pathlib import Path

import _paths  # noqa: F401

from evaluations import impact, impact_budget, impact_cases, impact_score
from evaluations.impact_cases import Commit
from evaluations.impact_score import UNGRADED, Outcome
from knowledge import graph, store
from knowledge import index as rag

_ROOT = Path(__file__).resolve().parents[2]
_STRENGTHS = ("strong", "probable", "possible")
_LANGUAGE = {".ts": "typescript", ".cs": "csharp", ".py": "python"}

# Quanto acima do piso a medição pode ficar, em fração do piso (mais 0,001 de arredondamento), antes de o gate pedir que o piso suba. A precisão por item
# vale a casa de 0,01, então a catraca é relativa: uma banda absoluta de 0,02 esconderia qualquer ganho dela.
_RATCHET = 0.10

# Pisos por método e recorte, como (recall, precisão), arredondados para baixo na terceira casa: o que a medição de hoje garante.
# Os métodos com sufixo Max rodam com os tetos no máximo do contrato (documento 6, seção 7.2).
_FLOORS: dict[str, dict[str, tuple[float, float]]] = {
    "oneHop": {"all": (0.118, 0.017), "csharp": (0.189, 0.017), "python": (0.071, 0.032), "typescript": (0.053, 0.017)},
    "reach1": {"all": (0.098, 0.026), "csharp": (0.147, 0.027), "python": (0.071, 0.032), "typescript": (0.053, 0.024)},
    "reach2": {"all": (0.156, 0.017), "csharp": (0.206, 0.021), "python": (0.071, 0.013), "typescript": (0.103, 0.013)},
    "reach3": {"all": (0.185, 0.013), "csharp": (0.229, 0.014), "python": (0.071, 0.009), "typescript": (0.134, 0.012)},
    "reach1Max": {"all": (0.118, 0.017), "csharp": (0.189, 0.017), "python": (0.071, 0.032), "typescript": (0.053, 0.017)},
    "reach2Max": {"all": (0.191, 0.009), "csharp": (0.25, 0.011), "python": (0.071, 0.013), "typescript": (0.125, 0.007)},
    "reach3Max": {"all": (0.228, 0.007), "csharp": (0.278, 0.007), "python": (0.071, 0.009), "typescript": (0.165, 0.007)},
}
# O veredito do critério de aceite por recorte, com os tetos padrão e com os tetos no máximo: True atendido, False não atendido, None sem dado
# (poucos casos). Hoje nenhum atende (documento 6, seção 7.2); quem muda o veredito muda a conclusão da fase 4 e tem de decidir isso de olhos abertos.
_VERDICT = {
    "acceptance": {"all": False, "csharp": False, "python": None, "typescript": False},
    "acceptanceMax": {"all": False, "csharp": False, "python": None, "typescript": False},
}


def _language_of(path: str) -> str:
    return _LANGUAGE.get(Path(path).suffix, "other")


def _outcome(case_id: str, truth: set[str], predicted: dict[str, str]) -> Outcome:
    return Outcome(case_id, frozenset(truth), predicted)


class ScoreTests(unittest.TestCase):
    def _summary(self, outcomes: list[Outcome], languages: tuple[str, ...] = ("typescript", "csharp")) -> dict:
        return impact_score.summarize(outcomes, _language_of, languages, _STRENGTHS)

    def test_recall_e_a_media_dos_casos_e_a_precisao_e_por_item(self) -> None:
        found = self._summary([
            _outcome("a", {"x.ts", "y.ts"}, {"x.ts": "strong", "z.ts": "possible"}),
            _outcome("b", {"w.ts"}, {"w.ts": "probable", "u.ts": "strong", "v.ts": "strong"}),
        ])["all"]
        self.assertEqual(0.75, found["recall"])
        self.assertEqual(0.4, found["precision"])
        self.assertEqual(2.5, found["size"])
        self.assertEqual(2, found["hits"])

    def test_o_recall_por_forca_soma_o_recall(self) -> None:
        found = self._summary([_outcome("a", {"x.ts", "y.ts", "z.ts"}, {"x.ts": "strong", "y.ts": "probable", "z.ts": "strong", "k.ts": "possible"})])["all"]
        self.assertEqual(found["recall"], round(sum(found["recallBy"].values()), 4))
        self.assertEqual(round(2 / 3, 4), found["recallBy"]["strong"])
        self.assertEqual(1.0, found["precisionBy"]["strong"])
        self.assertEqual(0.0, found["precisionBy"]["possible"])

    def test_cada_arquivo_conta_na_linguagem_dele(self) -> None:
        found = self._summary([_outcome("a", {"x.ts", "Y.cs"}, {"x.ts": "strong", "Z.cs": "strong"})])
        self.assertEqual(1.0, found["typescript"]["recall"])
        self.assertEqual(0.0, found["csharp"]["recall"])
        self.assertEqual(1.0, found["typescript"]["precision"])
        self.assertEqual(0.0, found["csharp"]["precision"])

    def test_sem_verdade_ou_sem_previsto_a_medida_e_sem_dado_e_nao_zero(self) -> None:
        found = self._summary([_outcome("a", {"x.ts"}, {})])["all"]
        self.assertEqual(0.0, found["recall"])
        self.assertIsNone(found["precision"])
        self.assertIsNone(self._summary([_outcome("a", {"x.ts"}, {})])["csharp"]["recall"])

    def test_o_1_salto_sem_forca_fecha_em_ungraded(self) -> None:
        found = impact_score.summarize([_outcome("a", {"x.ts"}, {"x.ts": UNGRADED, "y.ts": UNGRADED})], _language_of, [], (UNGRADED,))["all"]
        self.assertEqual({UNGRADED: 0.5}, found["precisionBy"])
        self.assertEqual({UNGRADED: 1.0}, found["recallBy"])

    def _acceptance(self, base: tuple[float, float], reach: tuple[float, float], cases: int = 20) -> dict:
        def block(recall: float, precision: float) -> dict:
            return {"all": {"cases": cases, "recall": recall, "precision": precision}}

        methods = {"oneHop": block(*base), "reach2": block(*reach), "reach3": block(*reach)}
        return impact_score.acceptance(methods, ("reach2", "reach3"))["all"]

    def test_aceite_com_ganho_de_recall_e_sem_perder_precisao(self) -> None:
        verdict = self._acceptance((0.20, 0.10), (0.31, 0.09))
        self.assertTrue(verdict["met"])
        self.assertEqual(0.11, verdict["recallGain"])
        self.assertEqual(0.9, verdict["precisionRatio"])

    def test_aceite_falha_com_ganho_pequeno_ou_com_queda_de_precisao(self) -> None:
        self.assertFalse(self._acceptance((0.20, 0.10), (0.29, 0.10))["met"])
        self.assertFalse(self._acceptance((0.20, 0.10), (0.40, 0.05))["met"])
        self.assertTrue(self._acceptance((0.20, 0.10), (0.40, 0.075))["met"])

    def test_a_tolerancia_de_precisao_e_relativa_porque_a_precisao_do_1_salto_e_baixa(self) -> None:
        # 0,018 para 0,007 é uma queda absoluta de 0,011, menor que qualquer tolerância absoluta razoável, e mesmo assim perde 61% da precisão.
        self.assertFalse(self._acceptance((0.12, 0.018), (0.23, 0.007))["met"])

    def test_precisao_zero_no_1_salto_nao_pode_ser_perdida(self) -> None:
        self.assertTrue(self._acceptance((0.10, 0.0), (0.25, 0.01))["met"])

    def test_aceite_sem_casos_suficientes_e_sem_dado(self) -> None:
        self.assertIsNone(self._acceptance((0.2, 0.1), (0.5, 0.1), cases=3)["met"])


def _log(*commits: tuple[str, str, dict[str, str]]) -> str:
    return "".join(f"@@{sha} {parent}\n" + "".join(f"{status}\t{path}\n" for path, status in files.items()) + "\n" for sha, parent, files in commits)


class CaseBuildingTests(unittest.TestCase):
    def test_le_o_log_do_git_com_o_estado_de_cada_arquivo(self) -> None:
        commits = impact_cases.parse_log(_log(("a1", "p0", {"src/A.cs": "M", "src/B.cs": "A"}), ("a2", "a1", {"src/C.cs": "D"})))
        self.assertEqual(["a1", "a2"], [commit.sha for commit in commits])
        self.assertEqual("p0", commits[0].parent)
        self.assertEqual({"src/A.cs": "M", "src/B.cs": "A"}, commits[0].files)

    def test_pr_sementes_do_primeiro_commit_e_verdade_do_resto(self) -> None:
        commits = [
            Commit("c1", "base", {"src/A.cs": "M", "docs/x.md": "M"}),
            Commit("c2", "c1", {"src/B.cs": "M", "src/A.cs": "M", "src/Novo.cs": "A"}),
            Commit("c3", "c2", {"src/Novo.cs": "M", "src/D.ts": "M"}),
        ]
        case = impact_cases.pull_request_case(7, commits)
        self.assertEqual(("pr-7", "pr", "base", ("src/A.cs",), ("src/B.cs", "src/D.ts")), (case.id, case.kind, case.base, case.seeds, case.truth))

    def test_pr_de_um_commit_so_nao_tem_o_que_prever(self) -> None:
        self.assertIsNone(impact_cases.pull_request_case(1, [Commit("c1", "base", {"src/A.cs": "M", "src/B.cs": "M"})]))

    def test_pr_cujo_primeiro_commit_so_cria_arquivos_nao_tem_semente(self) -> None:
        commits = [Commit("c1", "base", {"src/Novo.cs": "A"}), Commit("c2", "c1", {"src/B.cs": "M"})]
        self.assertIsNone(impact_cases.pull_request_case(1, commits))

    def test_pr_grande_demais_sai(self) -> None:
        files = {f"src/F{index}.cs": "M" for index in range(impact_cases.PR_CODE_FILES[1] + 1)}
        self.assertIsNone(impact_cases.pull_request_case(1, [Commit("c1", "base", {"src/A.cs": "M"}), Commit("c2", "c1", files)]))

    def test_gerados_e_dados_do_medidor_nao_entram(self) -> None:
        for path in ("desktop/ui/src/env.d.ts", "src/Model.g.cs", "src/Migrations/001.cs", "intelligence/evaluations/datasets/ide-project/files/A.cs"):
            self.assertFalse(impact_cases.is_code(path), path)
        for path in ("runtime/Mariliz.Core/A.cs", "desktop/ui/src/app.tsx", "intelligence/knowledge/graph.py"):
            self.assertTrue(impact_cases.is_code(path), path)

    def test_commit_como_proxy_pede_2_a_30_arquivos_existentes(self) -> None:
        self.assertIsNone(impact_cases.commit_case(Commit("c1", "p", {"src/A.cs": "M"})))
        self.assertIsNone(impact_cases.commit_case(Commit("c1", "p", {"src/A.cs": "M", "src/B.cs": "A"})))
        self.assertIsNone(impact_cases.commit_case(Commit("c1", "p", {f"src/F{index}.cs": "M" for index in range(31)})))
        self.assertIsNotNone(impact_cases.commit_case(Commit("c1", "p", {"src/A.cs": "M", "src/B.cs": "D"})))

    def test_a_semente_do_commit_e_estavel_e_a_verdade_e_o_resto(self) -> None:
        commit = Commit("abc123", "p", {f"src/F{index}.cs": "M" for index in range(6)})
        first, second = impact_cases.commit_case(commit), impact_cases.commit_case(commit)
        self.assertEqual(first, second)
        self.assertEqual(sorted(commit.files), sorted([*first.seeds, *first.truth]))
        self.assertEqual(1, len(first.seeds))

    def test_o_recorte_espacado_nao_depende_de_onde_a_lista_comeca(self) -> None:
        self.assertEqual([0, 2, 5, 7], impact_cases.spread(list(range(10)), 4))
        self.assertEqual([1, 2], impact_cases.spread([1, 2], 5))
        self.assertEqual([], impact_cases.spread([], 0))


def _git(root: Path, *args: str) -> str:
    return subprocess.run(["git", "-C", str(root), *args], check=True, capture_output=True, text=True).stdout.strip()


class PipelineTests(unittest.TestCase):
    """O percurso inteiro num repositório criado aqui: gabarito montado do git, índice por base, os quatro métodos e o relatório."""

    @classmethod
    def setUpClass(cls) -> None:
        cls._folder = tempfile.TemporaryDirectory()
        cls.root = Path(cls._folder.name) / "repo"
        cls.root.mkdir()
        for command in (["init", "-q", "-b", "main"], ["config", "user.email", "t@t"], ["config", "user.name", "t"], ["config", "commit.gpgsign", "false"]):
            _git(cls.root, *command)
        # a importa b, b importa c, c importa d: a distância a partir de d cresce de c (1 salto) até a (3 saltos).
        cls._write({"src/d.ts": "export const d = 1;\n", "src/c.ts": "import { d } from './d';\nexport const c = d;\n",
                    "src/b.ts": "import { c } from './c';\nexport const b = c;\n", "src/a.ts": "import { b } from './b';\nexport const a = b;\n",
                    "src/solo.ts": "export const solo = 1;\n"})
        _git(cls.root, "add", "."), _git(cls.root, "commit", "-q", "-m", "base")
        cls._pull_request("um", [{"src/d.ts": "export const d = 2;\n"}, {"src/c.ts": "import { d } from './d';\nexport const c = d + 1;\n",
                                  "src/b.ts": "import { c } from './c';\nexport const b = c + 1;\n", "src/a.ts": "import { b } from './b';\nexport const a = b + 1;\n"}], 1)
        cls._pull_request("dois", [{"src/c.ts": "import { d } from './d';\nexport const c = d + 5;\n"},
                                   {"src/b.ts": "import { c } from './c';\nexport const b = c + 5;\n", "src/solo.ts": "export const solo = 2;\n"}], 2)
        cls.pinned = _git(cls.root, "rev-parse", "HEAD")
        cls.dataset = Path(cls._folder.name) / "cases.json"
        impact_cases.save(impact_cases.build(cls.root, cls.pinned, pull_requests=5, commits=0), cls.dataset)
        cls.report = impact.run(cls.root, cls.dataset)

    @classmethod
    def tearDownClass(cls) -> None:
        cls._folder.cleanup()

    @classmethod
    def _write(cls, files: dict[str, str]) -> None:
        for path, text in files.items():
            (cls.root / path).parent.mkdir(parents=True, exist_ok=True)
            (cls.root / path).write_text(text, encoding="utf-8")

    @classmethod
    def _pull_request(cls, name: str, commits: list[dict[str, str]], number: int) -> None:
        _git(cls.root, "checkout", "-q", "-b", name)
        for index, files in enumerate(commits):
            cls._write(files)
            _git(cls.root, "add", "."), _git(cls.root, "commit", "-q", "-m", f"{name} {index}")
        _git(cls.root, "checkout", "-q", "main")
        _git(cls.root, "merge", "-q", "--no-ff", name, "-m", f"Merge pull request #{number} from fork/{name}")

    def test_o_gabarito_monta_os_dois_prs_com_a_base_anterior_a_cada_um(self) -> None:
        _, cases = impact_cases.load(self.dataset)
        found = {case.id: case for case in cases}
        self.assertEqual({"pr-1", "pr-2"}, set(found))
        self.assertEqual(("src/d.ts",), found["pr-1"].seeds)
        self.assertEqual(("src/a.ts", "src/b.ts", "src/c.ts"), found["pr-1"].truth)
        self.assertEqual(("src/c.ts",), found["pr-2"].seeds)
        self.assertEqual(("src/b.ts", "src/solo.ts"), found["pr-2"].truth)
        self.assertNotEqual(found["pr-1"].base, found["pr-2"].base)

    def test_todos_os_metodos_medem_cada_caso(self) -> None:
        self.assertEqual(2, self.report["cases"]["measured"])
        self.assertEqual(set(impact.METHODS), set(self.report["methods"]))

    def test_o_1_salto_acha_so_o_dependente_direto_e_reach_acha_mais_fundo(self) -> None:
        recall = {method: scopes["all"]["recall"] for method, scopes in self.report["methods"].items()}
        # PR 1: de d os dependentes diretos são c (1 de 3); PR 2: de c é b (1 de 2). Em 2 saltos o PR 1 acha c e b, em 3 acha também a.
        self.assertEqual(round((1 / 3 + 1 / 2) / 2, 4), recall["oneHop"])
        self.assertEqual(recall["oneHop"], recall["reach1"])
        self.assertEqual(round((2 / 3 + 1 / 2) / 2, 4), recall["reach2"])
        self.assertEqual(round((1.0 + 1 / 2) / 2, 4), recall["reach3"])

    def test_o_que_reach_acha_vem_com_forca_nomeada_e_nenhum_numero_de_probabilidade(self) -> None:
        by_strength = self.report["methods"]["reach3"]["all"]["recallBy"]
        self.assertEqual(set(_STRENGTHS), set(by_strength))
        self.assertGreater(by_strength["strong"], 0)
        self.assertNotIn("probability", json.dumps(self.report).lower())

    def test_pouco_caso_deixa_o_veredito_do_aceite_sem_dado(self) -> None:
        self.assertIsNone(self.report["acceptance"]["all"]["met"])

    def test_o_relatorio_diz_o_limite_da_co_alteracao(self) -> None:
        self.assertTrue(any("proxy" in limit for limit in self.report["limits"]))

    def test_o_relatorio_diz_a_versao_do_extrator_e_do_esquema_que_mediu(self) -> None:
        self.assertRegex(self.report["extractorRevision"], r"^[0-9a-f]{12}$")
        self.assertEqual(store.SCHEMA_VERSION, self.report["schemaVersion"])

    def test_a_medicao_guardada_so_vale_para_o_mesmo_codigo_e_gabarito(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            cache = Path(folder)
            first = impact.run_cached(self.root, self.dataset, cache)
            self.assertEqual(1, len(list(cache.glob("*.json"))))
            self.assertEqual(first, impact.run_cached(self.root, self.dataset, cache))
            self.assertEqual(1, len(list(cache.glob("*.json"))))

    def test_o_historico_recebe_recall_e_precisao_por_metodo(self) -> None:
        flat = impact.metrics_for_history(self.report)
        self.assertEqual(self.report["methods"]["reach3"]["all"]["recall"], flat["reach3.all.recall"])
        self.assertIn("acceptance.all", flat)


class DatasetTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.text = impact.dataset_path().read_text(encoding="utf-8")
        cls.document, cls.cases = impact_cases.load(impact.dataset_path())

    def test_o_gabarito_esta_fixado_numa_revisao_e_cada_caso_tem_uma_base(self) -> None:
        self.assertEqual(impact_cases.SCHEMA, self.document["schema"])
        self.assertRegex(self.document["pinned"], r"^[0-9a-f]{40}$")
        for case in self.cases:
            self.assertRegex(case.base, r"^[0-9a-f]{40}$", case.id)

    def test_tem_prs_e_commits_em_numero_para_medir(self) -> None:
        kinds = [case.kind for case in self.cases]
        self.assertGreaterEqual(kinds.count("pr"), 30)
        self.assertGreaterEqual(kinds.count("commit"), 30)
        self.assertEqual(len(self.cases), len({case.id for case in self.cases}))

    def test_semente_e_verdade_nao_se_sobrepoem_e_sao_codigo_do_repositorio(self) -> None:
        for case in self.cases:
            self.assertTrue(case.seeds and case.truth, case.id)
            self.assertEqual(set(), set(case.seeds) & set(case.truth), case.id)
            self.assertEqual(sorted(set(case.truth)), list(case.truth), case.id)
            for path in (*case.seeds, *case.truth):
                self.assertTrue(impact_cases.is_code(path), f"{case.id}: {path}")
                self.assertFalse(path.startswith(("/", ".")) or ":" in path, f"{case.id}: {path}")

    def test_um_commit_tem_uma_semente_e_o_pr_pode_ter_varias(self) -> None:
        for case in self.cases:
            if case.kind == "commit":
                self.assertEqual(1, len(case.seeds), case.id)

    def test_sem_travessao_sem_texto_de_arquivo_e_sem_dado_de_fora_do_repositorio(self) -> None:
        self.assertNotIn("\u2014", self.text)
        self.assertNotIn("\u2013", self.text)
        for case in self.document["cases"]:
            self.assertEqual({"id", "kind", "base", "seeds", "truth"}, set(case))
        self.assertEqual({"schema", "description", "pinned", "rules", "cases"}, set(self.document))


def _pinned_available() -> bool:
    return impact.pinned_available(_ROOT, impact.dataset_path())


@unittest.skipUnless(_pinned_available(), "as revisões do gabarito do impacto não existem neste clone (clone raso)")
class RepositoryGateTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.report = impact.run_cached(_ROOT, impact.dataset_path())

    def test_nenhum_caso_do_gabarito_ficou_sem_o_que_medir(self) -> None:
        self.assertEqual([], self.report["cases"]["skipped"])

    def test_pisos_e_catraca_por_metodo_e_linguagem(self) -> None:
        problems = []
        for method, scopes in _FLOORS.items():
            for scope, floors in scopes.items():
                for metric, floor in zip(("recall", "precision"), floors, strict=True):
                    value = self.report["methods"][method][scope][metric]
                    if value is None or value < floor:
                        problems.append(f"{method} {scope} {metric}: {value} abaixo do piso {floor}")
                    elif value > floor * (1 + _RATCHET) + 0.001:
                        problems.append(f"{method} {scope} {metric}: {value} passou do piso {floor} em mais de {_RATCHET:.0%}: suba o piso")
        self.assertEqual([], problems)

    def test_os_pisos_cobrem_todos_os_metodos_e_recortes_medidos(self) -> None:
        measured = {method: set(scopes) for method, scopes in self.report["methods"].items()}
        self.assertEqual(measured, {method: set(scopes) for method, scopes in _FLOORS.items()})

    def test_o_veredito_do_aceite_por_linguagem_e_o_declarado(self) -> None:
        found = {key: {scope: verdict["met"] for scope, verdict in self.report[key].items()} for key in _VERDICT}
        self.assertEqual(_VERDICT, found)

    def test_reach_a_1_salto_reproduz_o_1_salto_de_hoje(self) -> None:
        """Com os tetos no máximo do contrato, a profundidade 1 devolve os dependentes de ``graph.users``; com os padrão (100 por salto contra os 200 de hoje) devolve menos."""
        one_hop, reach_one = self.report["methods"]["oneHop"], self.report["methods"]["reach1Max"]
        for scope, found in one_hop.items():
            self.assertEqual((found["recall"], found["precision"]), (reach_one[scope]["recall"], reach_one[scope]["precision"]), scope)

    def test_a_medicao_diz_o_limite_da_co_alteracao(self) -> None:
        self.assertTrue(any("proxy" in limit for limit in self.report["limits"]))


class BudgetTests(unittest.TestCase):
    def test_o_projeto_sintetico_e_metade_csharp_metade_typescript_e_repete_igual(self) -> None:
        first = impact_budget.synthetic_sources(400)
        self.assertEqual(first, impact_budget.synthetic_sources(400))
        self.assertEqual(400, len({item["path"] for item in first}))
        self.assertEqual(200, sum(item["path"].endswith(".ts") for item in first))
        self.assertEqual(200, sum(item["path"].endswith(".cs") for item in first))
        for item in first:
            self.assertEqual(hashlib.sha256(item["text"].encode()).hexdigest(), item["hash"])

    def test_o_projeto_sintetico_passa_pelo_esquema_real_e_tem_concentradores(self) -> None:
        sources = impact_budget.synthetic_sources(600)
        with tempfile.TemporaryDirectory() as index_root:
            rag.sync(index_root, impact_budget.PROJECT, sources)
            self.assertGreater(graph.stats(index_root, impact_budget.PROJECT)["edges"], 600)
            seeds = impact_budget.pick_seeds(index_root, [item["path"] for item in sources])
            self.assertGreaterEqual(len(seeds), 2 * impact_budget.HUBS_PER_LANGUAGE)
            degree = max(len(entry["dependents"]) for entry in graph.users(index_root, impact_budget.PROJECT, seeds).values())
            self.assertGreaterEqual(degree, 20)
            timings = impact_budget.measure(index_root, seeds[:3], runs=1)
        self.assertEqual({"1", "2", "3"}, set(timings))

    def test_o_p95_e_a_posicao_do_percentil_e_o_orcamento_aponta_quem_passou(self) -> None:
        self.assertEqual(96.0, impact_budget.percentile([float(value) for value in range(1, 101)], 0.95))
        self.assertEqual(5.0, impact_budget.percentile([5.0, 7.0, 1.0], 0.5))
        self.assertEqual(["profundidade 3: p95 900.0 ms acima do orçamento de 800 ms"],
                         impact_budget.budget_exceeded({"1": {"p95": 5.0}, "3": {"p95": 900.0}}, {1: 100, 3: 800}))
        self.assertEqual([], impact_budget.budget_exceeded({"1": {"p95": 5.0}}, {1: 100, 3: 800}))

    @unittest.skipUnless(os.environ.get("SPOCK_IMPACT_BUDGET") == "1", "mede 10.000 arquivos (alguns minutos): SPOCK_IMPACT_BUDGET=1")
    def test_reach_cabe_no_orcamento_em_10_mil_arquivos_e_no_spock(self) -> None:
        pinned = json.loads(impact.dataset_path().read_text(encoding="utf-8"))["pinned"]
        with_spock = _pinned_available()
        report = impact_budget.run(spock_root=_ROOT if with_spock else None, spock_rev=pinned if with_spock else None)
        self.assertGreaterEqual(report["synthetic"]["files"], impact_budget.FILES)
        self.assertEqual([], impact_budget.budget_exceeded(report["synthetic"]["timingMs"]))
        if with_spock:
            self.assertEqual([], impact_budget.budget_exceeded(report["spock"]["timingMs"]))

    def test_o_orcamento_esta_preenchido_para_toda_profundidade(self) -> None:
        self.assertEqual(set(impact_budget.DEPTHS), set(impact_budget.BUDGET_MS))
        self.assertTrue(all(limit > 0 for limit in impact_budget.BUDGET_MS.values()))


class RuleTests(unittest.TestCase):
    def test_as_fontes_do_medidor_nao_tem_travessao(self) -> None:
        for name in ("impact.py", "impact_cases.py", "impact_score.py", "impact_budget.py"):
            text = (_ROOT / "intelligence" / "evaluations" / name).read_text(encoding="utf-8")
            self.assertIsNone(re.search("[\u2014\u2013]", text), name)


if __name__ == "__main__":
    unittest.main()
