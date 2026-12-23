"""O fecho de um arquivo sobre arestas em memória: a origem, a ordem, o que não entra e os tetos."""

import unittest
from unittest import mock

import _paths  # noqa: F401
from support_analysis import edge, outgoing_of

from knowledge.analysis import closure, strength


def _of(edges, origin: str = "page", **options) -> closure.Closure:
    return closure.of(origin, outgoing_of(*edges), **options)


def _files(found: closure.Closure) -> list[str]:
    return [member.file for member in found.members]


class ClosureTests(unittest.TestCase):
    def test_arquivo_que_nao_depende_de_ninguem_e_o_fecho_dele_mesmo(self) -> None:
        found = _of([])

        self.assertEqual([closure.Member("page", 0, strength.STRONG)], list(found.members))
        self.assertEqual((0, 0, False), (found.depth, found.omitted, found.depth_exhausted))

    def test_segue_a_dependencia_ate_o_fim_com_o_salto_o_anterior_e_a_evidencia(self) -> None:
        found = _of([edge("page", "a", lines=(3, 3)), edge("a", "b", "uses", "inferred", lines=(7, 9)), edge("b", "c")])

        self.assertEqual(["page", "a", "b", "c"], _files(found))
        self.assertEqual([0, 1, 2, 3], [member.distance for member in found.members])
        self.assertEqual([None, "page", "a", "b"], [member.via for member in found.members])
        # A força é a do elo mais fraco do caminho: o que vem depois de um uso inferido não volta a ser forte.
        self.assertEqual([strength.STRONG, strength.STRONG, strength.PROBABLE, strength.PROBABLE], [member.strength for member in found.members])
        self.assertEqual(("a", 7, 9), (found.members[2].evidence.file, found.members[2].evidence.start_line, found.members[2].evidence.end_line))
        self.assertEqual(frozenset({"page", "a", "b", "c"}), found.files)

    def test_cada_arquivo_sai_com_a_menor_distancia(self) -> None:
        found = _of([edge("page", "a"), edge("a", "b"), edge("page", "b")])

        self.assertEqual({"page": 0, "a": 1, "b": 1}, {member.file: member.distance for member in found.members})

    def test_um_ciclo_nao_repete_arquivo(self) -> None:
        found = _of([edge("page", "a"), edge("a", "page")])

        self.assertEqual(["page", "a"], _files(found))

    def test_quem_depende_da_origem_e_a_relacao_de_teste_nao_entram(self) -> None:
        found = _of([edge("other", "page"), edge("page", "subject", "tests"), edge("page", "a")])

        self.assertEqual(["page", "a"], _files(found))

    def test_a_duvida_entra_como_possivel_e_nao_e_atravessada_e_a_quebrada_nao_entra(self) -> None:
        found = _of([
            edge("page", "maybe", "uses", "ambiguous", candidates=("maybe", "other")),
            edge("maybe", "beyond"),
            edge("page", "gone", "imports", "broken"),
        ])

        self.assertEqual({"page": strength.STRONG, "maybe": strength.POSSIBLE}, {member.file: member.strength for member in found.members})

    def test_o_teto_conta_a_origem_e_diz_quantos_ficaram_de_fora(self) -> None:
        found = _of([edge("page", name) for name in ("a", "b", "c", "d")] + [edge("d", "beyond")], max_files=3)

        self.assertEqual(["page", "a", "b"], _files(found))
        # ``beyond`` só se alcança por ``d``, que o teto cortou: não foi visitado e não é contado.
        self.assertEqual(2, found.omitted)

    def test_o_teto_de_saltos_e_dito_quando_o_ultimo_salto_ainda_achou_arquivo(self) -> None:
        chain = [edge("page", "a"), edge("a", "b"), edge("b", "c")]
        with mock.patch.object(closure, "MAX_DEPTH", 2):
            stopped = _of(chain)
            exhausted = stopped.depth_exhausted
        whole = _of(chain)

        self.assertEqual((["page", "a", "b"], True), (_files(stopped), exhausted))
        self.assertEqual((["page", "a", "b", "c"], False), (_files(whole), whole.depth_exhausted))


if __name__ == "__main__":
    unittest.main()
