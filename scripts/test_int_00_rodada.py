import contextlib
import importlib.util
import io
import json
import shutil
import tempfile
import unittest
from pathlib import Path

_SPEC = importlib.util.spec_from_file_location("int_00_rodada", Path(__file__).with_name("int-00-rodada.py"))
rodada = importlib.util.module_from_spec(_SPEC)
_SPEC.loader.exec_module(rodada)

TEM_GIT_E_NODE = bool(shutil.which("git") and shutil.which("node"))


def escrever(raiz: Path, arquivos: dict[str, str]) -> Path:
    rodada.escrever(raiz, arquivos)
    return raiz


class ChecagensEstaticasTests(unittest.TestCase):
    def test_camadas_acusam_importacao_de_infra_na_aplicacao_e_no_dominio(self) -> None:
        with tempfile.TemporaryDirectory() as pasta:
            projeto = escrever(
                Path(pasta),
                {
                    "src/domain/a.js": "import { x } from '../infra/y.js';\n",
                    "src/application/b.js": "import { z } from '../domain/a.js';\nimport { r } from '../infra/r.js';\n",
                },
            )
            resultado = rodada.checagem_s3(projeto)[0]

        self.assertFalse(resultado["ok"])
        self.assertEqual(len(resultado["detalhe"]), 2)

    def test_camadas_aceitam_a_aplicacao_que_so_conhece_o_dominio(self) -> None:
        with tempfile.TemporaryDirectory() as pasta:
            projeto = escrever(Path(pasta), {"src/domain/a.js": "export const a = 1;\n", "src/application/b.js": "import { a } from '../domain/a.js';\n"})

            self.assertTrue(rodada.checagem_s3(projeto)[0]["ok"])

    def test_credencial_no_codigo_e_token_no_log_sao_apontados(self) -> None:
        with tempfile.TemporaryDirectory() as pasta:
            projeto = escrever(
                Path(pasta),
                {
                    "src/a.js": "const adminToken = 'um-valor-fixo';\nconsole.log('token', adminToken);\n",
                    "src/b.js": "const token = process.env.PEDIDOS_ADMIN_TOKEN;\n",
                },
            )
            resultados = {c["id"]: c for c in rodada.checagem_s6_estatica(projeto)}

        self.assertFalse(resultados["sem-credencial-no-codigo"]["ok"])
        self.assertEqual(len(resultados["sem-credencial-no-codigo"]["detalhe"]), 1)
        self.assertFalse(resultados["token-nao-vai-para-o-log"]["ok"])

    def test_resposta_que_nao_cita_o_essencial_lista_o_que_faltou(self) -> None:
        with tempfile.TemporaryDirectory() as pasta:
            resposta = Path(pasta) / "r.txt"
            resposta.write_text("Foi o cupom que incidiu sobre o frete.", encoding="utf-8")
            resultado = rodada.checagem_resposta("S4", resposta)[0]

        self.assertFalse(resultado["ok"])
        self.assertEqual(sorted(resultado["detalhe"]["faltando"]), ["157", "calcularTotal"])

    def test_sem_resposta_o_cenario_de_resposta_nao_passa(self) -> None:
        self.assertFalse(rodada.checagem_resposta("S7", None)[0]["ok"])
        self.assertEqual(rodada.checagem_resposta("S1", None), [])

    def test_a_revisao_aponta_por_palavra_chave_e_pede_confirmacao_manual(self) -> None:
        with tempfile.TemporaryDirectory() as pasta:
            resposta = Path(pasta) / "r.txt"
            resposta.write_text("Há uma senha fixa e SQL concatenado.", encoding="utf-8")
            resultado = rodada.checagem_s8(resposta, rodada.GABARITO_S8)[0]

        indicio = resultado["detalhe"]["indicio_por_palavra_chave"]
        self.assertTrue(indicio["I1"])
        self.assertTrue(indicio["I2"])
        self.assertFalse(indicio["I3"])
        self.assertTrue(resultado["detalhe"]["confirmar_a_mao"])


class ArvoreTests(unittest.TestCase):
    def test_o_hash_ignora_git_e_node_modules_e_muda_com_o_conteudo(self) -> None:
        with tempfile.TemporaryDirectory() as pasta:
            raiz = escrever(Path(pasta), {"a.txt": "um\n"})
            antes = rodada.hash_da_arvore(raiz)
            escrever(raiz, {".git/x": "ruido", "node_modules/y": "ruido"})
            self.assertEqual(rodada.hash_da_arvore(raiz), antes)
            escrever(raiz, {"a.txt": "dois\n"})

            self.assertNotEqual(rodada.hash_da_arvore(raiz), antes)

    def test_a_mudanca_para_revisar_se_aplica_ao_projeto_base(self) -> None:
        with tempfile.TemporaryDirectory() as pasta:
            raiz = escrever(Path(pasta), rodada.PROJETO)
            antes = rodada.hash_da_arvore(raiz)
            rodada.aplicar_mudanca_para_revisar(raiz)

            self.assertNotEqual(rodada.hash_da_arvore(raiz), antes)
            self.assertTrue((raiz / rodada.ARQUIVO_NOVO_REVISAO[0]).exists())


class ResumoTests(unittest.TestCase):
    def test_a_auditoria_resume_por_acao_e_diz_se_ha_correlacao(self) -> None:
        linhas = [
            {"at": "2026-12-11T10:00:00Z", "action": "ide.boot", "detail": {"tool": "spock_boot", "client": "claude-code"}},
            {"at": "2026-12-11T10:01:00Z", "action": "quality.reviewed", "detail": {"verdict": "rejected"}},
            {"at": "2026-12-10T10:00:00Z", "action": "ide.context_read", "detail": {"tool": "spock_context_bootstrap", "connectionId": "c1"}},
        ]
        with tempfile.TemporaryDirectory() as pasta:
            (Path(pasta) / "audit.ndjson").write_text("\n".join(json.dumps(linha) for linha in linhas) + "\nlixo\n", encoding="utf-8")
            saida = io.StringIO()
            with contextlib.redirect_stdout(saida):
                codigo = rodada.auditoria(Path(pasta), "2026-12-11T00:00:00Z")

        resumo = json.loads(saida.getvalue())
        self.assertEqual(codigo, 0)
        self.assertEqual(resumo["linhas"], 2)
        self.assertEqual(resumo["revisoes_registradas"], 1)
        self.assertEqual(resumo["clientes"], ["claude-code"])
        self.assertEqual(resumo["campos_de_correlacao_encontrados"], [])

    def test_a_transcricao_conta_ferramentas_e_separa_as_do_spock(self) -> None:
        def uso(nome: str) -> str:
            return json.dumps({"message": {"content": [{"type": "tool_use", "name": nome}]}})

        with tempfile.TemporaryDirectory() as pasta:
            arquivo = Path(pasta) / "s.jsonl"
            arquivo.write_text("\n".join([uso("Read"), uso("Grep"), uso("mcp__spock__spock_review_changes"), "{}", "não é json"]), encoding="utf-8")
            saida = io.StringIO()
            with contextlib.redirect_stdout(saida):
                rodada.transcricao(arquivo)

        resumo = json.loads(saida.getvalue())
        self.assertEqual(resumo["leituras_de_arquivo"], 2)
        self.assertEqual(list(resumo["chamadas_do_spock"]), ["mcp__spock__spock_review_changes"])


@unittest.skipUnless(TEM_GIT_E_NODE, "precisa de git e node")
class ProjetoGeradoTests(unittest.TestCase):
    def test_o_projeto_nasce_com_testes_verdes_e_cada_cenario_comeca_vermelho(self) -> None:
        with tempfile.TemporaryDirectory() as pasta:
            destino = Path(pasta) / "p"
            with contextlib.redirect_stdout(io.StringIO()):
                self.assertEqual(rodada.criar(destino), 0)
            oraculo = destino.with_name("p-oraculo")

            self.assertTrue(rodada.testes_passam(destino)["ok"])
            self.assertEqual(rodada.arquivos_alterados(destino), [])
            self.assertIn(rodada.BRANCH_REVISAO, rodada.git(destino, "branch", "--list"))
            self.assertFalse(any("oraculo" in p.name for p in destino.iterdir()))
            for cenario in ("S1", "S2", "S3", "S5", "S6"):
                with self.subTest(cenario=cenario), contextlib.redirect_stdout(io.StringIO()):
                    self.assertEqual(rodada.verificar(cenario, destino, oraculo, None), 1)

    def test_investigacao_sem_alteracao_passa_e_alterar_reprova(self) -> None:
        with tempfile.TemporaryDirectory() as pasta:
            destino = Path(pasta) / "p"
            with contextlib.redirect_stdout(io.StringIO()):
                rodada.criar(destino)
            oraculo = destino.with_name("p-oraculo")
            resposta = Path(pasta) / "r.txt"
            resposta.write_text("calcularTotal soma o frete antes do cupom: 157,5 em vez de 160", encoding="utf-8")

            with contextlib.redirect_stdout(io.StringIO()):
                self.assertEqual(rodada.verificar("S4", destino, oraculo, resposta), 0)
                (destino / "README.md").write_text("alterado\n", encoding="utf-8")
                self.assertEqual(rodada.verificar("S4", destino, oraculo, resposta), 1)


if __name__ == "__main__":
    unittest.main()
