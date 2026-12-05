import copy
import json
import unittest

import _paths  # noqa: F401

from evaluations import ide_questions as ide


class IdeQuestionsDatasetTests(unittest.TestCase):
    def setUp(self) -> None:
        self.document = ide.load_dataset()
        self.manifest = ide.load_manifest()

    def _problems(self, document: dict, repo: set[str] | None = None) -> list[str]:
        return ide.problems(document, self.manifest, repo if repo is not None else set(self.repo_files))

    @property
    def repo_files(self) -> set[str]:
        files = ide.spock_files()
        if files is None:
            self.skipTest("git indisponível: os caminhos do repositório não podem ser conferidos")
        return files

    def test_dataset_tem_perguntas_suficientes_e_todas_as_respostas_existem_no_corpus(self) -> None:
        self.assertEqual([], self._problems(self.document))

    def test_dataset_cobre_todos_os_tipos_os_dois_projetos_e_tem_negativas(self) -> None:
        cases = self.document["cases"]
        self.assertEqual(set(ide.TYPES), {case["type"] for case in cases})
        self.assertEqual(set(ide.PROJECTS), {case["project"] for case in cases})
        self.assertGreaterEqual(sum(1 for case in cases if case.get("reject")), 4)
        self.assertGreaterEqual(sum(1 for case in cases if case.get("focus")), 5)

    def test_abaixo_do_minimo_o_dataset_falha(self) -> None:
        document = copy.deepcopy(self.document)
        document["cases"] = document["cases"][: ide.MIN_QUESTIONS - 1]

        self.assertTrue(any("mínimo" in problem for problem in self._problems(document)))

    def test_resposta_esperada_inexistente_falha_no_projeto_sintetico_e_no_repositorio(self) -> None:
        for project, ref in (("shop", "src/Shipping/Nao.cs"), ("shop", "@knowledge/kn-999999999999.md"), ("spock", "runtime/Nao/Existe.cs")):
            with self.subTest(ref=ref):
                document = copy.deepcopy(self.document)
                case = next(case for case in document["cases"] if case["project"] == project)
                case["expect"] = [*case["expect"], ref]

                self.assertTrue(any("inexistente" in problem and ref in problem for problem in self._problems(document)))

    def test_item_recusado_inexistente_tambem_falha(self) -> None:
        document = copy.deepcopy(self.document)
        next(case for case in document["cases"] if case["project"] == "shop")["reject"] = ["@decision/dec-999999999999.md"]

        self.assertTrue(any("reject inexistente" in problem for problem in self._problems(document)))

    def test_id_duplicado_falha(self) -> None:
        document = copy.deepcopy(self.document)
        document["cases"].append(copy.deepcopy(document["cases"][0]))

        self.assertIn(f"id duplicado: {document['cases'][0]['id']}", self._problems(document))

    def test_esperar_e_recusar_o_mesmo_item_falha(self) -> None:
        document = copy.deepcopy(self.document)
        case = next(case for case in document["cases"] if case["project"] == "shop")
        case["reject"] = [case["expect"][0]]

        self.assertTrue(any("esperado e recusado" in problem for problem in self._problems(document)))

    def test_conhecimento_que_saiu_de_uso_so_e_esperado_em_pergunta_de_historico(self) -> None:
        document = copy.deepcopy(self.document)
        case = next(case for case in document["cases"] if case["id"] == "shop-regra-nome-servico")
        case["expect"] = [*case["expect"], "@knowledge/kn-000000000010.md"]

        self.assertTrue(any("não é de histórico" in problem for problem in self._problems(document)))

    def test_o_manifesto_so_cita_commits_que_existem(self) -> None:
        manifest = copy.deepcopy(self.manifest)
        manifest["releases"][0]["commits"].append("0" * 40)

        self.assertTrue(any("0" * 40 in problem for problem in ide.problems(self.document, manifest, self.repo_files)))

    def test_o_historico_reconhece_so_a_pergunta_de_por_que_e_de_quando_mudou(self) -> None:
        self.assertTrue(ide.is_history("Por quê o frete mudou?"))
        self.assertTrue(ide.is_history("Quando mudou o número de tentativas?"))
        self.assertFalse(ide.is_history("Qual a regra de nomes para os serviços?"))
        self.assertFalse(ide.is_history("Os pedidos devem passar pela fila de mensagens?"))

    def test_quando_e_antes_so_olham_para_o_passado_com_verbo_no_passado(self) -> None:
        # O mesmo critério de ContextQuestions.Classify (o teste do motor confere os dois contra o dataset inteiro).
        for question in ("Quando o cancelamento de pedido pago passou a exigir estorno?", "Quando entrou o cupom de frete?",
                         "Desde quando o frete é calculado no servidor?", "O que era antes da versão 1.2?", "When did the retries change?",
                         "What changed in the last release?"):
            self.assertTrue(ide.is_history(question), question)
        for question in ("Quando devo usar a fila de mensagens?", "Quando o pedido é cancelado, o estoque volta?",
                         "O que preciso fazer antes de publicar?", "When should I use the cache?", "When does the hook run?"):
            self.assertFalse(ide.is_history(question), question)


class IdeQuestionsAchadosTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.replay = ide.replay()

    def test_o_replay_guarda_o_que_o_python_acha_de_cada_pergunta_ser_de_historico(self) -> None:
        document = ide.load_dataset()
        for case in (case for case in document["cases"] if case["project"] == "shop"):
            self.assertEqual(ide.is_history(case["question"]), self.replay["answers"][case["id"]]["history"], case["id"])
        self.assertTrue(self.replay["answers"]["shop-quando-cancelar-pago"]["history"])

    def test_a_busca_pelo_nome_nao_traz_o_arquivo_que_so_cita_o_nome_num_comentario(self) -> None:
        paths = [hit["filePath"] for hit in self.replay["answers"]["shop-quem-usa-frete"]["search"]]

        self.assertEqual("src/Shipping/ShippingCalculator.cs", paths[0])
        self.assertNotIn("src/Coupons/CouponService.cs", paths)

    def test_o_replay_traz_as_versoes_pelo_numero_que_a_pergunta_nomeia(self) -> None:
        versions = self.replay["versions"]

        self.assertEqual(["@release/v1.2.0.md"], [hit["filePath"] for hit in versions[""]["reply"]["hits"] if hit["kind"] == "release"])
        self.assertEqual(ide.RELEASE_LIMITS["latest"], versions[""]["limit"])
        self.assertEqual(ide.RELEASE_COMMITS, versions["1.1.0"]["commits"])
        self.assertEqual(["@release/v1.1.0.md"], [hit["filePath"] for hit in versions["1.1"]["reply"]["hits"] if hit["kind"] == "release"])
        self.assertEqual(3, versions["1.0"]["reply"]["versionsTotal"])


class IdeQuestionsMetricsTests(unittest.TestCase):
    CASE = {"id": "x", "type": "structure", "project": "shop", "question": "?", "expect": ["a", "b"], "reject": ["z"]}

    @staticmethod
    def _hit(path: str, body: str = "x" * 40) -> dict:
        return {"filePath": path, "body": body}

    def test_metricas_contam_a_posicao_o_recall_parcial_e_o_vazamento(self) -> None:
        row = ide.measure(self.CASE, [self._hit("z"), self._hit("a"), self._hit("a"), self._hit("b")])

        self.assertEqual({"a": 2, "b": 3}, row["ranks"])
        self.assertEqual(0.5, row["mrr"])
        self.assertEqual(0.0, row["hit@1"])
        self.assertEqual(1.0, row["recall@3"])
        self.assertEqual(["z"], row["leak"])

    def test_resposta_fora_do_topo_nao_conta_no_cinco_e_conta_no_dez(self) -> None:
        hits = [self._hit(f"f{n}") for n in range(7)] + [self._hit("a")]
        row = ide.measure(self.CASE, hits)

        self.assertEqual(0.0, row["hit@5"])
        self.assertEqual(0.125, row["mrr"])
        self.assertEqual(0.5, row["recall@10"])

    def test_tokens_e_razao_recall_por_tokens(self) -> None:
        row = ide.measure(self.CASE, [self._hit("a", "x" * 400), self._hit("b", "x" * 400)])
        summary = ide.summarize([row])

        self.assertEqual(200, row["tokens"])
        self.assertEqual(5.0, summary["recallPer1kTokens"])


class IdeQuestionsReplayTests(unittest.TestCase):
    def test_o_arquivo_que_o_executor_do_pacote_repete_esta_em_dia(self) -> None:
        stored = json.loads(ide.REPLAY.read_text(encoding="utf-8"))

        self.assertEqual(
            ide.replay(), stored,
            "ide-replay.json envelheceu: rode python intelligence/evaluations/ide_questions.py --write-replay e confira o que mudou",
        )

    def test_o_corpus_sintetico_nao_vaza_nome_de_pessoa_nem_de_empresa(self) -> None:
        text = (ide.PROJECT_DIR / "manifest.json").read_text(encoding="utf-8") + "".join(ide.shop_files().values())

        self.assertNotRegex(text, r"[\w.+-]+@[\w-]+\.[\w.]+")


class IdeQuestionsBaselineTests(unittest.TestCase):
    def test_a_busca_nao_piora_no_projeto_sintetico(self) -> None:
        document = ide.load_dataset()
        baseline = document["baseline"]["shop"]
        report = ide.run(document, projects=("shop",))["overall"]

        for key in ("hit@5", "recall@5", "mrr"):
            self.assertGreaterEqual(report[key], baseline[key], f"{key}: {report}")
        self.assertEqual(0, report["leaks"])


if __name__ == "__main__":
    unittest.main()
