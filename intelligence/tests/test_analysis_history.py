"""Churn recente e mudança conjunta a partir dos commits indexados: a janela termina no commit mais novo, mudança em massa fica de fora e o par precisa de repetição."""

import unittest

import _paths  # noqa: F401
from support_attention import commit

from knowledge.analysis import history


class ChurnTests(unittest.TestCase):
    def test_a_janela_termina_no_commit_mais_novo_e_nao_no_dia_de_hoje(self) -> None:
        found = history.analyse([commit("2019-12-01", "a.ts"), commit("2020-02-01", "a.ts"), commit("2020-04-01", "a.ts")], ["a.ts"])

        self.assertEqual(("2020-01-02", "2020-04-01"), (found.since, found.until))
        self.assertEqual(2, found.churn["a.ts"])
        self.assertEqual(3, found.commits)

    def test_o_commit_do_primeiro_dia_da_janela_entra_e_o_do_dia_anterior_nao(self) -> None:
        found = history.analyse([commit("2020-01-02", "a.ts"), commit("2020-01-01", "b.ts"), commit("2020-04-01", "c.ts")], ["a.ts", "b.ts", "c.ts"], window=90)

        self.assertEqual({"c.ts": 1}, dict(found.churn))

    def test_a_hora_do_commit_nao_muda_o_dia(self) -> None:
        found = history.analyse([commit("2026-12-01T10:00:00Z", "a.ts"), commit("2026-12-01T23:00:00Z", "a.ts")], ["a.ts"])

        self.assertEqual(("2026-09-02", "2026-12-01"), (found.since, found.until))
        self.assertEqual(2, found.churn["a.ts"])

    def test_arquivo_fora_do_conjunto_conhecido_nao_conta(self) -> None:
        found = history.analyse([commit("2026-12-01", "a.ts", "README.md")], ["a.ts"])

        self.assertEqual({"a.ts": 1}, dict(found.churn))

    def test_sem_commits_nao_ha_janela(self) -> None:
        found = history.analyse([], ["a.ts"])

        self.assertEqual((None, None, 0, 0), (found.since, found.until, found.commits, found.bulk))

    def test_commit_so_com_arquivos_desconhecidos_nao_e_historico_do_projeto(self) -> None:
        self.assertEqual(0, history.analyse([commit("2026-12-01", "README.md")], ["a.ts"]).commits)


class BulkTests(unittest.TestCase):
    def test_mudanca_em_massa_fica_fora_do_churn_e_da_mudanca_conjunta_e_e_contada(self) -> None:
        names = [f"f{number:03d}.ts" for number in range(history.BULK_FILES + 1)]
        found = history.analyse([commit("2026-12-01", *names), commit("2026-12-02", "f000.ts")], names)

        self.assertEqual(1, found.bulk)
        self.assertEqual(1, found.commits)
        self.assertEqual({"f000.ts": 1}, dict(found.churn))
        self.assertEqual({}, dict(found.partners))

    def test_no_limite_o_commit_ainda_vale(self) -> None:
        names = [f"f{number:03d}.ts" for number in range(history.BULK_FILES)]

        self.assertEqual(0, history.analyse([commit("2026-12-01", *names)], names).bulk)


class PartnerTests(unittest.TestCase):
    def _commits(self, together: int, alone: int = 0) -> list:
        return [commit(f"2026-11-{day:02d}", "a.ts", "b.ts") for day in range(1, together + 1)] + [commit(f"2026-12-{day:02d}", "a.ts") for day in range(1, alone + 1)]

    def test_o_par_precisa_de_repeticao(self) -> None:
        self.assertEqual({}, dict(history.analyse(self._commits(history.MIN_TOGETHER - 1), ["a.ts", "b.ts"]).partners))

    def test_o_par_que_repete_aparece_nos_dois_sentidos_com_a_contagem_de_cada_lado(self) -> None:
        found = history.analyse(self._commits(4, alone=2), ["a.ts", "b.ts"])

        self.assertEqual((history.Partner("b.ts", 4, 6),), found.partners["a.ts"])
        self.assertEqual((history.Partner("a.ts", 4, 4),), found.partners["b.ts"])

    def test_os_parceiros_saem_do_que_mais_mudou_junto_e_em_empate_pelo_caminho(self) -> None:
        commits = [commit(f"2026-11-{day:02d}", "a.ts", "c.ts") for day in range(1, 6)] + [commit(f"2026-10-{day:02d}", "a.ts", "b.ts", "d.ts") for day in range(1, 5)]
        found = history.analyse(commits, ["a.ts", "b.ts", "c.ts", "d.ts"])

        self.assertEqual(["c.ts", "b.ts", "d.ts"], [partner.file for partner in found.partners["a.ts"]])

    def test_o_historico_antigo_conta_para_a_mudanca_conjunta_mas_nao_para_o_churn(self) -> None:
        commits = [commit(f"2019-01-{day:02d}", "a.ts", "b.ts") for day in range(1, 6)] + [commit("2026-12-01", "z.ts")]
        found = history.analyse(commits, ["a.ts", "b.ts", "z.ts"])

        self.assertEqual({"z.ts": 1}, dict(found.churn))
        self.assertEqual(5, found.partners["a.ts"][0].together)


if __name__ == "__main__":
    unittest.main()
