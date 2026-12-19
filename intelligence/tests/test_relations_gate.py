"""A régua do mapa de relações: trava o que o detector prova hoje, por linguagem, e obriga o gabarito a acompanhar cada mudança.

Duas medições (``evaluations/relations.py``): o corpus de fixtures, que roda em qualquer máquina, e o repositório do Spock numa
revisão fixa, que só roda onde essa revisão existe (um clone raso de CI não a tem).

Três travas:
* piso por linguagem de recall e precisão: cair abaixo é regressão do extrator;
* nada achado fora do gabarito, nada esperado que falte, nenhuma armadilha pega;
* catraca: uma lacuna (``gap``) que passa a ser achada, ou um erro conhecido (``wrong``) que deixa de acontecer, falha o teste até
  o gabarito ser atualizado. Assim a melhora vira número registrado em vez de ficar invisível.
"""

import json
import unittest
from pathlib import Path

import _paths  # noqa: F401

from evaluations import relations
from evaluations.project_recall import revision_exists

_ROOT = Path(__file__).resolve().parents[2]

# Pisos do corpus. recall: do que o gabarito exige; recallWithGaps: contando as lacunas conhecidas como esperadas (a medida
# honesta de quanto da realidade o extrator enxerga). Subir um piso é a forma de gravar uma melhoria.
_CORPUS_FLOORS = {
    "csharp": {"recall": 1.0, "recallWithGaps": 0.84, "precision": 0.98},
    "java": {"recall": 1.0, "recallWithGaps": 0.16, "precision": 1.0},
    "javascript": {"recall": 1.0, "recallWithGaps": 1.0, "precision": 1.0},
    "kotlin": {"recall": 1.0, "recallWithGaps": 0.5, "precision": 1.0},
    "python": {"recall": 1.0, "recallWithGaps": 0.81, "precision": 0.93},
    "typescript": {"recall": 1.0, "recallWithGaps": 0.80, "precision": 0.92},
}
_REAL_FLOORS = {
    "csharp": {"recall": 0.99, "recallWithGaps": 0.97, "precision": 0.99},
    "python": {"recall": 0.99, "recallWithGaps": 0.99, "precision": 0.99},
    "typescript": {"recall": 0.99, "recallWithGaps": 0.97, "precision": 0.99},
}


def _problems(report: dict) -> list[str]:
    found = []
    for case in report["cases"]:
        for label, key in (
            ("faltou", "missing"), ("achado fora do gabarito", "unexpected"), ("armadilha pega", "rejectedFound"),
            ("lacuna agora achada: mova de gap para uses", "gapsFoundPaths"),
            ("invisivel agora achado: mova de blind para uses", "blindFoundPaths"),
            ("erro conhecido sumiu: tire de wrong", "wrongGonePaths"),
        ):
            found.extend(f"{case['id']}: {label}: {path}" for path in case[key])
    return found


class _GateCase(unittest.TestCase):
    def _check_floors(self, report: dict, floors: dict) -> None:
        for language, expected in floors.items():
            measured = report["byLanguage"][language]
            for metric, floor in expected.items():
                self.assertGreaterEqual(measured[metric], floor, f"{language} {metric}: {measured[metric]} abaixo do piso {floor}")


class CorpusGateTests(_GateCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.report = relations.run_corpus()

    def test_o_corpus_cobre_varias_linguagens_e_muitos_casos(self) -> None:
        self.assertGreaterEqual(self.report["caseCount"], 100)
        self.assertGreaterEqual(len([name for name, totals in self.report["byLanguage"].items() if totals["expected"] >= 2]), 5)

    def test_cada_caso_bate_com_o_gabarito(self) -> None:
        self.assertEqual([], _problems(self.report))

    def test_pisos_por_linguagem(self) -> None:
        self._check_floors(self.report, _CORPUS_FLOORS)

    def test_as_fontes_do_corpus_nao_tem_travessao(self) -> None:
        for source in relations.corpus_sources():
            self.assertNotIn("\u2014", source["text"], source["path"])
            self.assertNotIn("\u2013", source["text"], source["path"])


def _pinned_revision_available() -> bool:
    revision = json.loads(relations._DATASET.read_text(encoding="utf-8")).get("revision")
    return bool(revision) and (_ROOT / ".git").exists() and revision_exists(_ROOT, revision)


@unittest.skipUnless(_pinned_revision_available(), "a revisão fixada do gabarito não existe neste clone (clone raso)")
class RepositoryGateTests(_GateCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.report = relations.run(_ROOT)

    def test_cada_caso_bate_com_o_gabarito(self) -> None:
        self.assertEqual([], _problems(self.report))

    def test_pisos_por_linguagem(self) -> None:
        self._check_floors(self.report, _REAL_FLOORS)

    def test_o_gabarito_esta_fixado_numa_revisao(self) -> None:
        self.assertRegex(self.report["revision"], r"^[0-9a-f]{40}$")


if __name__ == "__main__":
    unittest.main()
