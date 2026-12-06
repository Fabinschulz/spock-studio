import copy
import json
import tempfile
import unittest
from pathlib import Path

import _paths  # noqa: F401

from evaluations import ide_questions_external as external

TRACKED = {"src/a.cs", "src/b.cs", "docs/adr/0001.md", "logo.png"}
INDEXABLE = {"src/a.cs", "src/b.cs", "docs/adr/0001.md"}


def _document() -> dict:
    return {
        "schema": external.SCHEMA,
        "project": {"name": "meu-projeto", "stacks": ["dotnet"]},
        "cases": [
            {"id": "onde-fica-a", "type": "structure", "question": "Onde fica a classe A?", "expect": ["src/a.cs"]},
            {"id": "quem-usa-b", "type": "impact", "question": "Quem usa a classe B?", "expect": ["src/a.cs"], "reject": ["src/b.cs"],
             "focus": "src/b.cs", "note": "texto livre"},
        ],
    }


class ExternalDatasetTests(unittest.TestCase):
    def _problems(self, document: object, tracked=TRACKED, indexable=INDEXABLE) -> list[str]:
        return external.problems(document, tracked, indexable)

    def _with_case(self, **changes) -> list[str]:
        document = _document()
        document["cases"][0].update(changes)
        return self._problems(document)

    def test_um_arquivo_bem_formado_nao_tem_problema(self) -> None:
        self.assertEqual([], self._problems(_document()))

    def test_o_modelo_do_repositorio_esta_bem_formado_e_vale_para_o_projeto_sintetico(self) -> None:
        document = external.load(external.TEMPLATE)

        self.assertEqual(2, len(document["cases"]))
        self.assertEqual([], external.problems(document, None, None))

    def test_o_modelo_confere_contra_os_arquivos_do_projeto_sintetico(self) -> None:
        tracked = external.tracked_files(external.TEMPLATE_ROOT)
        if tracked is None:
            self.skipTest("git indisponível")

        self.assertEqual([], external.validate(external.TEMPLATE, external.TEMPLATE_ROOT))

    def test_pergunta_mal_formada_e_apontada(self) -> None:
        for changes, expected in (
            ({"question": ""}, "pergunta vazia"),
            ({"question": "?!"}, "não tem texto"),
            ({"type": "magia"}, "tipo desconhecido"),
            ({"id": "Com Espaço"}, "id precisa ter"),
            ({"expect": []}, "expect precisa ser uma lista"),
            ({"expect": "src/a.cs"}, "expect precisa ser uma lista"),
            ({"reject": "src/b.cs"}, "reject precisa ser uma lista"),
            ({"expect": [3]}, "não é texto"),
            ({"esperado": ["src/a.cs"]}, "campo desconhecido 'esperado'"),
            ({"note": 3}, "note precisa ser texto"),
        ):
            with self.subTest(changes=changes):
                self.assertTrue(any(expected in problem for problem in self._with_case(**changes)), self._with_case(**changes))

    def test_tipos_que_dependem_do_projeto_sintetico_sao_recusados(self) -> None:
        for kind in external.NOT_APPLICABLE:
            with self.subTest(kind=kind):
                self.assertTrue(any("projeto sintético" in problem for problem in self._with_case(type=kind)))

    def test_resposta_esperada_que_nao_existe_no_projeto_e_apontada(self) -> None:
        problems = self._with_case(expect=["src/nao-existe.cs"])

        self.assertTrue(any("inexistente no projeto" in problem and "src/nao-existe.cs" in problem for problem in problems))

    def test_arquivo_que_o_git_tem_e_o_indice_nao_le_tem_mensagem_propria(self) -> None:
        problems = self._with_case(expect=["logo.png"])

        self.assertTrue(any("o índice não o lê" in problem and "logo.png" in problem for problem in problems))

    def test_o_recusado_e_o_foco_tambem_precisam_existir(self) -> None:
        self.assertTrue(any("reject inexistente" in problem for problem in self._with_case(reject=["src/x.cs"])))
        self.assertTrue(any("focus inexistente" in problem for problem in self._with_case(focus="src/x.cs")))

    def test_documento_virtual_do_motor_e_caminho_fora_do_formato_sao_recusados(self) -> None:
        self.assertTrue(any("documento virtual" in problem for problem in self._with_case(expect=["@knowledge/kn-1.md"])))
        for ref in ("src\\a.cs", "/src/a.cs", "../src/a.cs"):
            with self.subTest(ref=ref):
                self.assertTrue(any("caminho relativo" in problem for problem in self._with_case(expect=[ref])))

    def test_id_repetido_e_pergunta_repetida_sao_apontados(self) -> None:
        document = _document()
        document["cases"].append(copy.deepcopy(document["cases"][0]))
        problems = self._problems(document)

        self.assertIn("id repetido: onde-fica-a", problems)
        self.assertTrue(any("pergunta repetida" in problem for problem in problems))

    def test_esperar_e_recusar_o_mesmo_arquivo_e_apontado(self) -> None:
        self.assertTrue(any("esperado e recusado" in problem for problem in self._with_case(reject=["src/a.cs"])))

    def test_expect_com_arquivo_repetido_e_apontado(self) -> None:
        self.assertTrue(any("expect repete" in problem for problem in self._with_case(expect=["src/a.cs", "src/a.cs"])))

    def test_forma_do_arquivo(self) -> None:
        for mutate, expected in (
            (lambda d: d.update(schema="outro"), "schema deve ser"),
            (lambda d: d.update(cases=[]), "ao menos uma pergunta"),
            (lambda d: d.update(cases="x"), "ao menos uma pergunta"),
            (lambda d: d.update(project="x"), "project precisa ser um objeto"),
            (lambda d: d["project"].update(name=" "), "project.name vazio"),
            (lambda d: d["project"].update(stacks=["Dot Net"]), "project.stacks"),
            (lambda d: d["project"].update(raiz="C:/x"), "campo desconhecido em project"),
            (lambda d: d.update(extra=1), "campo desconhecido no topo"),
            (lambda d: d["cases"].append("x"), "precisa ser um objeto"),
        ):
            document = _document()
            mutate(document)
            with self.subTest(expected=expected):
                self.assertTrue(any(expected in problem for problem in self._problems(document)), self._problems(document))

    def test_o_que_nao_e_objeto_nao_quebra(self) -> None:
        self.assertEqual(1, len(self._problems([])))

    def test_sem_a_pasta_so_a_forma_e_conferida(self) -> None:
        document = _document()
        document["cases"][0]["expect"] = ["qualquer/coisa.cs"]

        self.assertEqual([], external.problems(document, None, None))

    def test_o_validador_le_arquivo_e_recusa_pasta_que_nao_e_git(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "perguntas.json"
            path.write_text(json.dumps(_document()), encoding="utf-8")
            plain = Path(folder) / "sem-git"
            plain.mkdir()
            (plain / "a.cs").write_text("class A {}", encoding="utf-8")

            self.assertEqual([], external.validate(path, None))
            self.assertTrue(any("não é um repositório git" in problem for problem in external.validate(path, plain)))
            self.assertTrue(any("não consegui ler" in problem for problem in external.validate(Path(folder) / "nao-existe.json", None)))
            path.write_text("{", encoding="utf-8")
            self.assertTrue(any("não consegui ler" in problem for problem in external.validate(path, None)))


if __name__ == "__main__":
    unittest.main()
