"""A régua dos pontos de entrada: trava o que o leitor prova hoje contra o gabarito escrito à mão (``evaluations/entry_points.py``).

Três travas, como a régua das relações:
* piso de recall, de precisão e de caminho inteiro por família de framework: cair abaixo é regressão do leitor;
* nada listado fora do gabarito e nada esperado que falte;
* catraca: uma lacuna (``gap``) que passa a ser achada falha o teste até o gabarito ser atualizado.

E uma quarta, que é o que garante um leitor só: a lista que sai do índice é a mesma da leitura dos arquivos juntos (a avaliação do sistema).
"""

import unittest

import _paths  # noqa: F401

from evaluations import entry_points

# recall: do que o gabarito exige; recallWithGaps: contando as lacunas conhecidas como esperadas; pathRecall: das declarações cujo caminho
# o código permite saber, as que saem com o caminho inteiro. Subir um piso é a forma de gravar uma melhoria.
_FLOORS = {
    "react-router": {"recall": 1.0, "recallWithGaps": 1.0, "precision": 1.0, "pathRecall": 1.0},
    "aspnet": {"recall": 1.0, "recallWithGaps": 0.95, "precision": 1.0, "pathRecall": 0.84},
    "nextjs": {"recall": 1.0, "recallWithGaps": 1.0, "precision": 1.0, "pathRecall": 1.0},
    "flutter": {"recall": 1.0, "recallWithGaps": 0.95, "precision": 1.0, "pathRecall": 1.0},
}


def _item(framework: str, path: str | None, file: str = "a.tsx", **extra: object) -> dict:
    return {"framework": framework, "kind": "page", "method": None, "path": path, "resolved": path is not None, "expression": None, "partial": False,
            "file": file, **extra}


class Gate(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.report = entry_points.run_corpus()

    def test_pisos_por_familia(self) -> None:
        self.assertEqual(set(_FLOORS), set(self.report["families"]))
        for family, floors in _FLOORS.items():
            for name, floor in floors.items():
                self.assertGreaterEqual(self.report["families"][family][name], floor, f"{family} {name}")

    def test_nada_fora_do_gabarito_e_nada_faltando(self) -> None:
        for family, numbers in self.report["families"].items():
            self.assertEqual([], numbers["missing"], family)
            self.assertEqual([], numbers["unexpected"], family)
        self.assertEqual([], self.report["frameworksOutsideTheManifest"])

    def test_lacuna_que_passa_a_ser_achada_obriga_a_atualizar_o_gabarito(self) -> None:
        for family, numbers in self.report["families"].items():
            self.assertEqual([], numbers["gapsFound"], f"{family}: tire a lacuna de gap e ponha em expected")

    def test_o_indice_e_a_leitura_dos_arquivos_juntos_dao_a_mesma_lista(self) -> None:
        self.assertTrue(self.report["sameAsJointReading"])


class Ruler(unittest.TestCase):
    """A própria régua: um item a mais derruba a precisão, um a menos o recall, e a lacuna achada aparece."""

    MANIFEST = {
        "families": {"web": ["react-router"]},
        "expected": [
            {"framework": "react-router", "kind": "page", "path": "/a", "file": "a.tsx"},
            {"framework": "react-router", "kind": "page", "path": "/b", "file": "a.tsx"},
            {"framework": "react-router", "kind": "page", "path": "/c/1", "file": "a.tsx", "reads": {"state": "unresolved", "expression": "build(1)"}},
        ],
        "gap": [{"family": "web", "method": None, "path": "/d", "file": "a.tsx", "why": "exemplo"}],
    }

    def test_conta_o_que_falta_o_que_sobra_e_o_caminho_que_nao_veio(self) -> None:
        found = [_item("react-router", "/A"), _item("react-router", None, expression="build(1)"), _item("react-router", "/x"), _item("outro", "/y")]
        report = entry_points.measure(found, self.MANIFEST)
        web = report["families"]["web"]
        self.assertEqual((3, 3, 2), (web["expected"], web["found"], web["matched"]))
        self.assertEqual(["react-router page /b (a.tsx)"], web["missing"])
        self.assertEqual(["react-router page /x (a.tsx)"], web["unexpected"])
        self.assertEqual((0.6667, 0.6667, 0.5), (web["recall"], web["precision"], web["recallWithGaps"]))
        self.assertEqual((3, 1, 0.3333), (web["pathsKnowable"], web["pathsRight"], web["pathRecall"]))
        self.assertEqual(["outro"], report["frameworksOutsideTheManifest"])

    def test_a_lacuna_achada_e_nomeada(self) -> None:
        report = entry_points.measure([_item("react-router", "/d")], self.MANIFEST)
        self.assertEqual(["a.tsx /d"], report["families"]["web"]["gapsFound"])


if __name__ == "__main__":
    unittest.main()
