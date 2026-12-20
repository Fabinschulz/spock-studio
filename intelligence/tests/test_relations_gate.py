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
import subprocess
import tempfile
import unittest
from pathlib import Path

import _paths  # noqa: F401

from evaluations import relations
from evaluations.project_recall import project_sources, revision_exists
from knowledge import graph
from knowledge import index as rag

_ROOT = Path(__file__).resolve().parents[2]

# Pisos do corpus. recall: do que o gabarito exige; recallWithGaps: contando as lacunas conhecidas como esperadas (a medida
# honesta de quanto da realidade o extrator enxerga). Subir um piso é a forma de gravar uma melhoria.
_CORPUS_FLOORS = {
    "csharp": {"recall": 1.0, "recallWithGaps": 0.84, "precision": 0.98},
    "dart": {"recall": 1.0, "recallWithGaps": 1.0, "precision": 1.0},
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

    def test_dart_tem_recall_total_e_as_armadilhas_nao_pegam(self) -> None:
        dart = self.report["byLanguage"]["dart"]
        self.assertGreaterEqual(dart["expected"], 15)
        self.assertEqual(1.0, dart["recall"])
        self.assertEqual(1.0, dart["precision"])
        self.assertEqual(0, dart["rejected"])
        traps = [case for case in self.report["cases"] if case["language"] == "dart" and case["id"].startswith("uses:") and "notes" in case["id"]]
        self.assertEqual(1, len(traps))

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


class RevisionReadTests(unittest.TestCase):
    def _repository(self, folder: str) -> Path:
        root = Path(folder)
        for command in (["init", "-q"], ["config", "user.email", "t@t"], ["config", "user.name", "t"], ["config", "commit.gpgsign", "false"]):
            subprocess.run(["git", "-C", folder, *command], check=True, capture_output=True)
        return root

    def test_le_a_revisao_e_tira_a_marca_de_ordem_de_bytes(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            root = self._repository(folder)
            (root / "A.cs").write_bytes(b"\xef\xbb\xbfusing Shop.Domain;\nclass A {}\n")
            subprocess.run(["git", "-C", folder, "add", "."], check=True, capture_output=True)
            subprocess.run(["git", "-C", folder, "commit", "-q", "-m", "um"], check=True, capture_output=True)
            revision = subprocess.run(["git", "-C", folder, "rev-parse", "HEAD"], check=True, capture_output=True, text=True).stdout.strip()
            (root / "A.cs").write_text("class Mudou {}\n", encoding="utf-8")
            pinned = project_sources(root, rev=revision)
            live = project_sources(root)
        self.assertEqual("using Shop.Domain;\nclass A {}\n", pinned[0]["text"])
        self.assertEqual("class Mudou {}\n", live[0]["text"])

    def test_arquivo_com_marca_de_ordem_de_bytes_mantem_o_primeiro_using(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            root = self._repository(folder)
            (root / "Domain.cs").write_text("namespace Shop.Domain;\npublic class Money {}\n", encoding="utf-8")
            (root / "Use.cs").write_bytes(b"\xef\xbb\xbfusing Shop.Domain;\nnamespace Shop.App;\npublic class Use { Money m; }\n")
            subprocess.run(["git", "-C", folder, "add", "."], check=True, capture_output=True)
            subprocess.run(["git", "-C", folder, "commit", "-q", "-m", "um"], check=True, capture_output=True)
            sources = project_sources(root, rev="HEAD")
            with tempfile.TemporaryDirectory() as index_root:
                rag.sync(index_root, "p-0123456789ab", sources)
                related = graph.related(index_root, "p-0123456789ab", ["Use.cs"])
        self.assertIn("Domain.cs", related["Use.cs"])


if __name__ == "__main__":
    unittest.main()
