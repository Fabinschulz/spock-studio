import json
import unittest

import _paths  # noqa: F401

from evaluations import ide_questions, project_recall

_DATASET = json.loads(project_recall._HELDOUT.read_text(encoding="utf-8"))


class HeldoutDatasetTests(unittest.TestCase):
    def test_cada_pergunta_tem_os_dois_idiomas_e_um_conjunto(self) -> None:
        for case in _DATASET["cases"]:
            with self.subTest(case["id"]):
                self.assertIn(case["split"], {"tune", "validate"})
                self.assertTrue(case["query"].strip() and case["queryEn"].strip())
                self.assertNotEqual(case["query"], case["queryEn"])
                self.assertTrue(case["expect"])

    def test_os_ids_nao_repetem_e_os_dois_conjuntos_tem_o_mesmo_tamanho(self) -> None:
        ids = [case["id"] for case in _DATASET["cases"]]
        self.assertEqual(len(ids), len(set(ids)))
        splits = [case["split"] for case in _DATASET["cases"]]
        self.assertEqual(splits.count("tune"), splits.count("validate"))

    def test_os_arquivos_esperados_existem_no_repositorio(self) -> None:
        files = ide_questions.spock_files()
        if files is None:
            self.skipTest("sem git neste ambiente")
        for case in _DATASET["cases"]:
            for path in case["expect"]:
                self.assertIn(path, files, f"{case['id']}: {path}")

    def test_o_resumo_de_um_conjunto_conta_acerto_e_concordancia(self) -> None:
        rows = [
            {"pt": {"rank": 1, "top": ["a"]}, "en": {"rank": 1, "top": ["a"]}, "top1Same": True, "overlapAt5": 1},
            {"pt": {"rank": 0, "top": ["b"]}, "en": {"rank": 2, "top": ["c", "a"]}, "top1Same": False, "overlapAt5": 0},
        ]
        summary = project_recall._heldout_summary(rows)
        self.assertEqual(summary["ptRecallAt5"], 0.5)
        self.assertEqual(summary["enRecallAt5"], 1.0)
        self.assertEqual(summary["enMrr"], 0.75)
        self.assertEqual(summary["top1Same"], 0.5)
        self.assertEqual(summary["overlapAt5"], 0.5)


if __name__ == "__main__":
    unittest.main()
