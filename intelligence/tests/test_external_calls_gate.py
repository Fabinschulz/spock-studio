"""A régua das bordas: trava o que o leitor de chamadas externas prova hoje contra o gabarito escrito à mão (``evaluations/external_calls.py``).

Os pisos foram fixados antes da primeira medida (roteiro da fase 5, entrega 5.3). Três travas, como a régua dos pontos de entrada:
* piso de recall, de precisão e de caminho certo por família de linguagem: cair abaixo é regressão do leitor;
* nada listado fora do gabarito e nada esperado que falte;
* catraca: uma lacuna (``gap``) que passa a ser achada falha o teste até o gabarito ser atualizado.

E uma quarta, que é o que garante um leitor só: a lista que sai do índice é a mesma da leitura dos arquivos juntos.
"""

import unittest

import _paths  # noqa: F401

from evaluations import external_calls

# recall: do que o gabarito exige; recallWithGaps: contando as lacunas conhecidas como esperadas; pathRecall: das chamadas cujo caminho o
# código permite saber, as que saem com o caminho certo. Subir um piso é a forma de gravar uma melhoria.
_FLOORS = {
    "typescript": {"recall": 1.0, "recallWithGaps": 0.92, "precision": 1.0, "pathRecall": 0.95},
    "dart": {"recall": 1.0, "recallWithGaps": 0.96, "precision": 1.0, "pathRecall": 1.0},
    "csharp": {"recall": 1.0, "recallWithGaps": 0.90, "precision": 1.0, "pathRecall": 1.0},
}


def _item(path: str | None, file: str = "a.ts", **extra: object) -> dict:
    return {"method": "GET", "called": "get", "host": None, "path": path, "resolved": path is not None, "expression": None, "partial": False, "file": file, **extra}


class Gate(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.report = external_calls.run_corpus()

    def test_pisos_por_familia(self) -> None:
        self.assertEqual(set(_FLOORS), set(self.report["families"]))
        for family, floors in _FLOORS.items():
            for name, floor in floors.items():
                self.assertGreaterEqual(self.report["families"][family][name], floor, f"{family} {name}")

    def test_nada_fora_do_gabarito_e_nada_faltando(self) -> None:
        for family, numbers in self.report["families"].items():
            self.assertEqual([], numbers["missing"], family)
            self.assertEqual([], numbers["unexpected"], family)
        self.assertEqual([], self.report["languagesOutsideTheManifest"])

    def test_lacuna_que_passa_a_ser_achada_obriga_a_atualizar_o_gabarito(self) -> None:
        for family, numbers in self.report["families"].items():
            self.assertEqual([], numbers["gapsFound"], f"{family}: tire a lacuna de gap e ponha em expected")

    def test_o_indice_e_a_leitura_dos_arquivos_juntos_dao_a_mesma_lista(self) -> None:
        self.assertTrue(self.report["sameAsJointReading"])


class Ruler(unittest.TestCase):
    """A própria régua: um item a mais derruba a precisão, um a menos o recall, e a lacuna achada aparece."""

    MANIFEST = {
        "families": {"web": ["typescript"]},
        "expected": [
            {"language": "typescript", "method": "GET", "path": "/a", "file": "a.ts"},
            {"language": "typescript", "method": "GET", "path": "/b", "file": "a.ts"},
            {"language": "typescript", "method": "GET", "path": "/c/1", "file": "a.ts", "reads": {"state": "unresolved", "expression": "build(1)"}},
            {"language": "typescript", "method": None, "called": "remove", "host": "x.test", "path": "/d", "partial": True, "file": "a.ts"},
        ],
        "gap": [{"family": "web", "method": None, "path": "/e", "file": "a.ts", "why": "exemplo"}],
    }

    def test_conta_o_que_falta_o_que_sobra_e_o_caminho_que_nao_veio(self) -> None:
        found = [
            _item("/a"), _item(None, expression="build(1)"), _item("/x"), _item("/y", file="b.py"),
            _item("/d", method=None, called="remove", host="x.test", partial=True),
        ]
        report = external_calls.measure(found, self.MANIFEST)
        web = report["families"]["web"]
        self.assertEqual((4, 4, 3), (web["expected"], web["found"], web["matched"]))
        self.assertEqual(["GET /b (a.ts)"], web["missing"])
        self.assertEqual(["GET /x (a.ts)"], web["unexpected"])
        self.assertEqual((0.75, 0.75, 0.6), (web["recall"], web["precision"], web["recallWithGaps"]))
        self.assertEqual((4, 2, 0.5), (web["pathsKnowable"], web["pathsRight"], web["pathRecall"]))
        self.assertEqual(["b.py"], report["languagesOutsideTheManifest"])

    def test_o_verbo_escrito_nao_casa_com_o_verbo_deduzido(self) -> None:
        report = external_calls.measure([_item("/d", method="DELETE", called="remove", host="x.test", partial=True)], self.MANIFEST)
        self.assertIn("(remove) ~x.test/d (a.ts)", report["families"]["web"]["missing"])

    def test_a_lacuna_achada_e_nomeada(self) -> None:
        report = external_calls.measure([_item("/e")], self.MANIFEST)
        self.assertEqual(["a.ts /e"], report["families"]["web"]["gapsFound"])


if __name__ == "__main__":
    unittest.main()
