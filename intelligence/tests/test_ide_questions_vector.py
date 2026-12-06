import contextlib
import importlib.util
import io
import os
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import _paths  # noqa: F401

from evaluations import ide_questions as ide
from evaluations import ide_questions_vector as vector

_HAS_NUMPY = importlib.util.find_spec("numpy") is not None
_MODEL_DIR = os.environ.get(vector.MODEL_DIR_ENV, "")
_HAS_MODEL = (
    all(importlib.util.find_spec(name) is not None for name in ("numpy", "onnxruntime", "tokenizers"))
    and bool(_MODEL_DIR)
    and all((Path(_MODEL_DIR) / name).is_file() for name in ("tokenizer.json", vector.DEFAULT_MODEL_FILE))
)


class FusionTests(unittest.TestCase):
    def test_a_nota_de_cada_lista_e_um_sobre_k_mais_a_posicao_e_as_notas_se_somam(self) -> None:
        fused = dict(vector.fuse([["a", "b"], ["b", "c"]], k=60))

        self.assertAlmostEqual(1 / 61, fused["a"])
        self.assertAlmostEqual(1 / 62 + 1 / 61, fused["b"])
        self.assertAlmostEqual(1 / 62, fused["c"])

    def test_quem_aparece_nas_duas_listas_passa_de_quem_so_e_primeiro_numa(self) -> None:
        ranked = [item for item, _ in vector.fuse([["x", "y"], ["z", "y"]])]

        self.assertEqual(["y", "x", "z"], ranked)

    def test_o_empate_se_resolve_pelo_id_como_na_busca(self) -> None:
        self.assertEqual(["a", "b", "c", "d"], [item for item, _ in vector.fuse([["a", "b", "c"], ["b", "a", "d"]])])

    def test_o_k_padrao_e_o_da_busca_de_producao(self) -> None:
        self.assertEqual(60, vector.RRF_K)
        self.assertEqual(vector.retrieval.RRF_K, vector.RRF_K)

    def test_listas_vazias_nao_quebram(self) -> None:
        self.assertEqual([], vector.fuse([[], []]))
        self.assertEqual([("a", 1 / 61)], vector.fuse([["a"], []]))

    def test_no_maximo_dois_trechos_por_arquivo_e_o_limite_conta_so_os_que_ficam(self) -> None:
        paths = {"a#1": "a", "a#2": "a", "a#3": "a", "b#1": "b", "c#1": "c"}

        self.assertEqual(["a#1", "a#2", "b#1"], vector.cap_per_file(["a#1", "a#2", "a#3", "b#1", "c#1"], paths, 3))
        self.assertEqual(["a#1", "a#2", "b#1", "c#1"], vector.cap_per_file(["a#1", "a#2", "a#3", "b#1", "c#1"], paths, 10))


class SignTestTests(unittest.TestCase):
    def test_valores_exatos(self) -> None:
        self.assertEqual(1.0, vector.sign_test(0, 0))
        self.assertEqual(1.0, vector.sign_test(1, 0))
        self.assertEqual(0.5, vector.sign_test(2, 0))
        self.assertEqual(0.0625, vector.sign_test(5, 0))
        self.assertEqual(0.375, vector.sign_test(4, 1))
        self.assertEqual(1.0, vector.sign_test(3, 3))

    def test_nao_depende_da_ordem(self) -> None:
        self.assertEqual(vector.sign_test(6, 1), vector.sign_test(1, 6))


class CompareTests(unittest.TestCase):
    @staticmethod
    def _row(case_id: str, rank: int) -> dict:
        return {"id": case_id, "ranks": {"x": rank}, "hit@5": 1.0 if 0 < rank <= 5 else 0.0}

    def test_resgatado_e_perdido_saem_do_hit_no_cinco(self) -> None:
        rows = {
            "lexical": [self._row("q1", 0), self._row("q2", 1), self._row("q3", 7)],
            "vector": [self._row("q1", 2), self._row("q2", 0), self._row("q3", 9)],
            "hybrid": [self._row("q1", 1), self._row("q2", 1), self._row("q3", 3)],
        }
        result = vector.compare(rows)

        self.assertEqual(["q1", "q3"], result["lexicalFailures"])
        self.assertEqual(["q1"], result["vector"]["rescued"])
        self.assertEqual(["q2"], result["vector"]["lost"])
        self.assertEqual(["q1", "q3"], result["hybrid"]["rescued"])
        self.assertEqual([], result["hybrid"]["lost"])
        self.assertEqual({"q1": [0, 2], "q2": [1, 0], "q3": [7, 9]}, result["vector"]["ranks"])

    def test_sem_vetor_so_diz_onde_a_busca_falha(self) -> None:
        result = vector.compare({"lexical": [self._row("q1", 0)]})

        self.assertEqual({"lexicalFailures": ["q1"]}, result)


class DatasetTests(unittest.TestCase):
    def test_o_dataset_da_ide_tem_os_dois_projetos_e_o_executor_os_le(self) -> None:
        document = ide.load_dataset()
        found = vector.corpora(document, ide.PROJECTS, ide.REPO)

        self.assertEqual(["shop", "spock"], [corpus.name for corpus in found])
        self.assertEqual(34, len(found[0].cases))
        self.assertEqual(8, len(found[1].cases))
        self.assertEqual(tuple(ide.load_manifest()["stacks"]), found[0].technologies)

    def test_o_shop_embute_os_mesmos_trechos_do_indice_lexical(self) -> None:
        corpus = vector.corpora(ide.load_dataset(), ("shop",), ide.REPO)[0]
        files, activity = corpus.sources()
        with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as root:
            vector.rag.sync(root, corpus.project_id, files)
            vector.rag.sync(root, corpus.project_id, activity, scope="activity")
            chunks = vector.read_chunks(root, corpus.project_id)

        self.assertEqual(sorted(chunks.ids), chunks.ids)
        self.assertTrue(any(path.startswith(vector.ACTIVITY) for path in chunks.paths))
        self.assertTrue(all(chunk_id.startswith(path + "#") for chunk_id, path in zip(chunks.ids, chunks.paths, strict=True)))

    def test_o_trecho_embutido_e_o_corpo_ou_o_caminho_e_o_corpo(self) -> None:
        self.assertEqual("corpo", vector.passage_text("a.cs", "corpo", "body"))
        self.assertEqual("a.cs\ncorpo", vector.passage_text("a.cs", "corpo", "path"))

    def test_a_busca_lexical_do_executor_e_a_do_executor_lexical(self) -> None:
        document = ide.load_dataset()
        corpus = vector.corpora(document, ("shop",), ide.REPO)
        report = vector.run(corpus, None, ("lexical",))["methods"]["lexical"]["overall"]
        expected = ide.run(document, projects=("shop",))["overall"]

        for key in ("recall@1", "recall@3", "recall@5", "recall@10", "hit@1", "hit@3", "hit@5", "hit@10", "mrr", "tokens", "leaks"):
            self.assertEqual(expected[key], report[key], key)


class WithoutDependenciesTests(unittest.TestCase):
    """Os testes do CI não têm onnx: o módulo importa e quem pede o vetor recebe uma mensagem clara."""

    def test_o_modulo_importa_sem_importar_as_dependencias_pesadas(self) -> None:
        self.assertIn("evaluations.ide_questions_vector", sys.modules)
        source = Path(vector.__file__).read_text(encoding="utf-8")
        top_level = [line for line in source.splitlines() if line.startswith(("import ", "from "))]
        self.assertFalse([line for line in top_level if any(name in line for name in ("numpy", "onnxruntime", "tokenizers"))])

    def test_sem_onnxruntime_a_mensagem_diz_o_que_instalar(self) -> None:
        with mock.patch.dict(sys.modules, {"onnxruntime": None}):
            with self.assertRaises(vector.VectorUnavailable) as caught:
                vector.load_runtime()

        message = str(caught.exception)
        self.assertIn("onnxruntime", message)
        self.assertIn("requirements.lock", message)
        self.assertIn("--model-dir", message)

    def test_sem_a_pasta_do_modelo_a_falha_e_clara(self) -> None:
        with tempfile.TemporaryDirectory() as empty:
            with self.assertRaises(vector.VectorUnavailable) as caught:
                vector.Embedder(empty)

        self.assertTrue("tokenizer.json" in str(caught.exception) or "onnxruntime" in str(caught.exception))

    def test_o_executor_pede_o_vetor_sem_dependencias_e_sai_com_dois(self) -> None:
        errors = io.StringIO()
        with mock.patch.dict(sys.modules, {"onnxruntime": None}), contextlib.redirect_stderr(errors):
            code = vector.main(["--projects", "shop", "--methods", "vector"])

        self.assertEqual(2, code)
        self.assertIn("onnxruntime", errors.getvalue())

    def test_a_avaliacao_do_vetor_sem_modelo_falha_com_a_mensagem(self) -> None:
        corpus = vector.corpora(ide.load_dataset(), ("shop",), ide.REPO)[0]

        with self.assertRaises(vector.VectorUnavailable):
            vector.evaluate(corpus, None, ("hybrid",))

    def test_metodo_desconhecido_sai_com_dois(self) -> None:
        errors = io.StringIO()
        with contextlib.redirect_stderr(errors):
            code = vector.main(["--methods", "lexical,magico"])

        self.assertEqual(2, code)
        self.assertIn("magico", errors.getvalue())

    def test_a_busca_lexical_roda_sem_modelo_e_sem_dependencias(self) -> None:
        output = io.StringIO()
        with mock.patch.dict(sys.modules, {"onnxruntime": None}), contextlib.redirect_stdout(output):
            code = vector.main(["--projects", "shop", "--methods", "lexical", "--json"])

        self.assertEqual(0, code)
        self.assertIn('"lexical"', output.getvalue())


@unittest.skipUnless(_HAS_NUMPY, "numpy não instalado")
class VectorSearchTests(unittest.TestCase):
    def _search(self, paths: list[str], technologies: list[frozenset[str]], wanted: tuple[str, ...], vectors: list[list[float]]):
        import numpy as np

        ids = [f"{path}#{at}" for at, path in enumerate(paths)]
        order = sorted(range(len(ids)), key=lambda at: ids[at])
        chunks = vector.Chunks([ids[at] for at in order], [paths[at] for at in order], ["" for _ in paths], [technologies[at] for at in order])
        matrix = np.asarray([vectors[at] for at in order], dtype=np.float32)
        return vector.VectorSearch(chunks, matrix, wanted, np), np

    def test_ordena_por_cosseno_e_empata_pelo_id(self) -> None:
        search, np = self._search(
            ["a", "b", "c"], [frozenset()] * 3, (), [[1.0, 0.0], [0.0, 1.0], [1.0, 0.0]],
        )

        self.assertEqual(["a#0", "c#2", "b#1"], search.rank(np.asarray([1.0, 0.0], dtype=np.float32)))

    def test_commit_fica_de_fora_como_na_busca_lexical(self) -> None:
        search, np = self._search(["@activity/abc.md", "src/a.cs"], [frozenset()] * 2, (), [[1.0, 0.0], [0.5, 0.5]])

        self.assertEqual(["src/a.cs#1"], search.rank(np.asarray([1.0, 0.0], dtype=np.float32)))

    def test_o_filtro_de_stack_tira_o_documento_de_outra_stack_e_deixa_o_sem_marca(self) -> None:
        search, np = self._search(
            ["react.md", "dotnet.md", "livre.md"], [frozenset({"react"}), frozenset({"dotnet"}), frozenset()], ("dotnet",),
            [[1.0, 0.0], [0.9, 0.1], [0.8, 0.2]],
        )

        self.assertEqual(["dotnet.md#1", "livre.md#2"], search.rank(np.asarray([1.0, 0.0], dtype=np.float32)))

    def test_o_topo_limita_a_lista(self) -> None:
        search, np = self._search(["a", "b", "c"], [frozenset()] * 3, (), [[1.0, 0.0], [0.9, 0.1], [0.8, 0.2]])

        self.assertEqual(2, len(search.rank(np.asarray([1.0, 0.0], dtype=np.float32), top=2)))


@unittest.skipUnless(_HAS_MODEL, f"sem o modelo: indique a pasta com {vector.MODEL_DIR_ENV} (e as dependências opcionais)")
class ModelTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.embedder = vector.Embedder(_MODEL_DIR, vector.DEFAULT_MODEL_FILE)

    def test_vetores_de_384_dimensoes_normalizados(self) -> None:
        import numpy as np

        out = self.embedder.embed(["um texto", "outro texto bem maior que o primeiro"], vector.PASSAGE_PREFIX)

        self.assertEqual((2, vector.DIMENSION), out.shape)
        np.testing.assert_allclose(np.linalg.norm(out, axis=1), 1.0, atol=1e-4)

    def test_o_exemplo_da_ficha_do_modelo_a_pergunta_fica_mais_perto_do_trecho_certo(self) -> None:
        queries = self.embedder.embed(["how much protein should a female eat", "南瓜的家常做法"], vector.QUERY_PREFIX)
        passages = self.embedder.embed([
            "As a general guideline, the CDC's average requirement of protein for women ages 19 to 70 is 46 grams per day.",
            "1.清炒南瓜丝 原料:嫩南瓜半个 调料:葱、盐、白糖、鸡精",
        ], vector.PASSAGE_PREFIX)
        scores = queries @ passages.T

        self.assertGreater(scores[0, 0], scores[0, 1])
        self.assertGreater(scores[1, 1], scores[1, 0])

    def test_a_ordem_dos_textos_nao_muda_o_vetor_de_cada_um(self) -> None:
        import numpy as np

        texts = ["a" * 10, "b" * 400, "c" * 50]
        together = self.embedder.embed(texts, vector.PASSAGE_PREFIX, batch_size=2)
        alone = np.vstack([self.embedder.embed([text], vector.PASSAGE_PREFIX) for text in texts])

        np.testing.assert_allclose(together, alone, atol=1e-3)


if __name__ == "__main__":
    unittest.main()
