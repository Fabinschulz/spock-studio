import tempfile
import unittest

import _paths  # noqa: F401

from knowledge import chunking, retrieval
from knowledge import index as rag

PROJECT = "p-aaaaaaaaaaaa"
# Os dois cortes que existiam antes: o texto parava em 24.000 caracteres e o arquivo em 80 trechos.
OLD_TEXT_CUT = 24_000
OLD_CHUNK_CAP = 80
FILLER = "O frete da encomenda depende do peso, da faixa de CEP e da transportadora escolhida no carrinho."


def _source(path: str, text: str, digest: str = "a") -> dict:
    return {"path": path, "hash": digest * 64, "text": text}


def _markdown(sections: int, last: str) -> str:
    body = "".join(f"## Passo {n}\n\n{FILLER} {FILLER} {FILLER}\n\n" for n in range(sections))
    return f"# Guia da loja\n\n{body}## Estorno\n\n{last}\n"


def _csharp(members: int, last: str) -> str:
    methods = "".join(
        f"    /// <summary>Calcula a faixa {n} do frete.</summary>\n    public decimal Faixa{n}(decimal peso)\n    {{\n"
        f"        // {FILLER}\n        return peso * {n}m;\n    }}\n\n"
        for n in range(members)
    )
    return f"namespace Loja;\n\npublic class Tabela\n{{\n{methods}    // {last}\n    public void EstornarBoleto()\n    {{\n    }}\n}}\n"


def _typescript(constants: int, last: str) -> str:
    lines = "".join(f"export const FAIXA_{n} = {n}; // {FILLER}\n" for n in range(constants))
    return f"{lines}// {last}\nexport const PRAZO_DO_ESTORNO = 3;\n"


def _plain(paragraphs: int, last: str) -> str:
    return "".join(f"{FILLER} {FILLER} Registro {n}.\n\n" for n in range(paragraphs)) + f"{last}\n"


class WholeFileTests(unittest.TestCase):
    def test_a_resposta_no_fim_de_um_arquivo_longo_e_achada(self) -> None:
        answer = "O estorno do boleto vencido leva tres dias uteis depois do pedido."
        files = {
            "docs/guia.md": _markdown(1200, answer),
            "src/Tabela.cs": _csharp(1500, answer),
            "src/faixas.ts": _typescript(2800, answer),
            "notas/atendimento.txt": _plain(1700, answer),
        }
        for path, text in files.items():
            with self.subTest(path=path), tempfile.TemporaryDirectory() as root:
                pieces = chunking.chunk(path, text)
                position = next(number for number, piece in enumerate(pieces) if answer in piece.body)
                self.assertLessEqual(len(text), rag.MAX_TEXT_CHARS)
                self.assertGreater(text.index(answer), OLD_TEXT_CUT * 10)
                self.assertGreater(position, OLD_CHUNK_CAP * 10)

                stats = rag.sync(root, PROJECT, [_source(path, text)])
                hits = retrieval.search(root, PROJECT, "quanto tempo leva o estorno do boleto vencido?")

                self.assertEqual(stats["truncated"], 0)
                self.assertEqual(stats["chunks"], len(pieces))
                self.assertEqual(hits[0]["filePath"], path)
                self.assertEqual(hits[0]["chunkId"], f"{path}#{pieces[position].anchor}")

    def test_mudar_o_comeco_nao_troca_o_id_dos_trechos_do_fim(self) -> None:
        answer = "O estorno do boleto vencido leva tres dias uteis depois do pedido."
        longer = "\n\n".join(f"Paragrafo novo {n} sobre a embalagem. {FILLER} {FILLER}" for n in range(40))
        markdown = _markdown(300, answer)
        csharp = _csharp(300, answer)
        cases = {
            # A seção nova é longa a ponto de virar várias partes: os sufixos de parte dela não podem deslocar os ids do resto.
            "docs/guia.md": (markdown, markdown.replace("# Guia da loja\n\n", f"# Guia da loja\n\n## Embalagem\n\n{longer}\n\n", 1)),
            "src/Tabela.cs": (csharp, csharp.replace("public class Tabela\n{\n", "public class Tabela\n{\n    public void Embalar()\n    {\n    }\n\n", 1)),
        }
        for path, (before, after) in cases.items():
            with self.subTest(path=path), tempfile.TemporaryDirectory() as root:
                old = [piece.anchor for piece in chunking.chunk(path, before)]
                new = [piece.anchor for piece in chunking.chunk(path, after)]
                self.assertGreater(len(old), OLD_CHUNK_CAP)
                self.assertGreater(len(new), len(old))
                self.assertEqual(new[-250:], old[-250:])

                rag.sync(root, PROJECT, [_source(path, before)])
                first = retrieval.search(root, PROJECT, "estorno do boleto vencido")[0]
                changed = rag.sync(root, PROJECT, [_source(path, after, "b")])
                second = retrieval.search(root, PROJECT, "estorno do boleto vencido")[0]

                self.assertEqual(second["chunkId"], first["chunkId"])
                self.assertEqual(second["documentVersion"], 2)
                # A troca apaga os trechos antigos do documento sem deixar sobra na busca.
                self.assertEqual(changed["chunks"], len(new))
                self.assertTrue(changed["valid"])

    def test_arquivo_patologico_para_no_teto_de_trechos_e_conta_como_cortado(self) -> None:
        lines = "\n\n".join(f"item{n}" for n in range(chunking.MAX_CHUNKS + 500))
        with tempfile.TemporaryDirectory() as root:
            stats = rag.sync(root, PROJECT, [
                _source("notas/linhas.txt", lines),
                _source("docs/guia.md", _markdown(200, "Fim do guia."), "b"),
            ])
            first = rag.lexical(root, PROJECT, "item0")
            beyond = rag.lexical(root, PROJECT, f"item{chunking.MAX_CHUNKS + 499}")

        self.assertLessEqual(len(lines), rag.MAX_TEXT_CHARS)
        self.assertEqual(stats["truncated"], 1)
        self.assertEqual(stats["chunks"], chunking.MAX_CHUNKS + 202)
        self.assertEqual(first[0]["chunkId"], "notas/linhas.txt#p:1")
        self.assertEqual(beyond, [])

    def test_nome_repetido_milhares_de_vezes_ganha_ids_distintos_e_em_ordem(self) -> None:
        text = "".join(f"## Exemplo\n\nCaso {n} do exemplo.\n\n" for n in range(3000))

        anchors = [piece.anchor for piece in chunking.chunk("docs/exemplos.md", text)]

        self.assertEqual(anchors[:3], ["h:exemplo", "h:exemplo~2", "h:exemplo~3"])
        self.assertEqual(anchors[-1], "h:exemplo~3000")
        self.assertEqual(len(set(anchors)), 3000)

    def test_o_texto_alem_do_teto_de_caracteres_fica_de_fora(self) -> None:
        tail = "O estorno do boleto vencido leva tres dias uteis."
        text = _plain(2200, tail)
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, [_source("notas/atendimento.txt", text)])
            hits = rag.lexical(root, PROJECT, "estorno boleto vencido")
            kept = rag.lexical(root, PROJECT, "Registro 1000")

        self.assertGreater(len(text), rag.MAX_TEXT_CHARS)
        self.assertEqual(hits, [])
        self.assertEqual(kept[0]["filePath"], "notas/atendimento.txt")


if __name__ == "__main__":
    unittest.main()
