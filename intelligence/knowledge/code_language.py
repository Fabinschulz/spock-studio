"""Em que idioma o código do projeto está escrito, e em que idioma a pergunta de quem busca está.

A busca é lexical: uma pergunta em português não casa com identificadores, nomes de arquivo e títulos em inglês, e o glossário não cobre o
vocabulário de cada projeto. Quem busca precisa saber em que idioma perguntar. A estimativa é determinística e local: conta palavras de um
dicionário pequeno de cada idioma sobre os identificadores, os nomes de arquivo e os títulos dos documentos do índice. Não chama modelo nem
rede, e não olha o corpo dos trechos: comentário e texto de log em português não dizem em que idioma o código está.

Só palavras que existem nos dois idiomas com grafia diferente entram nos dicionários (``pedido``/``order``). O vocabulário técnico que todo
projeto usa (``service``, ``controller``, ``get``, ``create``) e as palavras iguais nos dois idiomas (``total``, ``status``) ficam de fora:
não dizem nada.
"""

from __future__ import annotations

import re
import unicodedata

from knowledge.chunking import is_test_path

EN = "en"
PT = "pt"
VERSION = 1
# Palavras classificadas abaixo disso não dizem nada: um projeto pequeno ou sem nome de domínio fica "sem estimativa".
MIN_SIGNAL = 30
# Parte mínima do idioma dominante entre as palavras classificadas; abaixo disso o projeto mistura os dois e a estimativa é "não sei".
MIN_SHARE = 0.7
# A pergunta é curta: duas palavras de um idioma já dizem algo, desde que o outro não as acompanhe quase de igual para igual.
MIN_QUERY_SIGNAL = 2
MIN_QUERY_SHARE = 2 / 3
# O teto de nomes lidos do índice: o suficiente para um projeto grande, sem varrer um índice de milhões de trechos.
MAX_NAMES = 40_000
MAX_PATHS = 20_000
MAX_HEADINGS = 5_000

_PART = re.compile(r"(?<=[a-z0-9])(?=[A-Z])|[^A-Za-z0-9]+")
_WORD = re.compile(r"[a-z]{2,}")

# Palavras de conteúdo: valem em identificador, nome de arquivo, título e pergunta.
_PT_CONTENT = frozenset("""
pedido pedidos cliente clientes produto produtos pagamento pagamentos fatura faturas preco precos desconto descontos endereco enderecos
usuario usuarios conta contas saldo estoque entrega entregas imposto impostos situacao empresa empresas fornecedor fornecedores loja lojas
venda vendas compra compras carrinho cobranca cobrancas boleto parcela parcelas vencimento emissao cancelamento aprovacao solicitacao
relatorio relatorios cadastro cadastros consulta consultas listar buscar salvar criar atualizar excluir remover obter calcular calculo
validar validacao gerar enviar receber processar processamento confirmar nome nomes codigo descricao quantidade numero tipo lista regra
regras servico servicos repositorio controlador configuracao mensagem mensagens erro erros falha falhas sucesso resposta requisicao
entidade dominio aplicacao infraestrutura senha perfil permissao permissoes funcionario funcionarios contrato contratos documento
documentos transacao transacoes extrato titular agencia matricula aluno alunos professor curso cursos turma paciente pacientes medico
prontuario nota notas valor valores taxa taxas juros prazo prazos emitir cancelar aprovar pagar cobrar entregar devolver devolucao
estorno reembolso comprovante recibo cliente fornecedores pessoa pessoas fisica juridica cidade estado pais telefone
""".split())
_EN_CONTENT = frozenset("""
order orders customer customers product products payment payments invoice invoices price prices discount discounts address addresses
account accounts balance stock inventory shipment shipments shipping delivery deliveries tax taxes company companies supplier suppliers
sale sales purchase purchases cart checkout billing installment installments due issuance cancellation approval registration calculate
calculation confirm quantity employee employees student students teacher course courses patient patients doctor interest deadline cancel
approve pay charge deliver refund receipt person people city country phone
""".split())

# Palavras de função: só valem em título de documento e em pergunta. Em identificador, ``To``, ``For``, ``With`` e ``Is`` aparecem em
# qualquer projeto C# ou Java, em qualquer idioma.
_PT_FUNCTION = frozenset("""
como onde quais qual quando quanto porque para pelo pela pelos pelas uma uns umas dos das nao sem sobre entre deste desta neste nesta
isso esta este esse essa depois antes cada ainda tambem apenas funciona funcionam existe existem fica ficam usa usam usado usada feito
feita foi sao tem faz fazer
""".split())
_EN_FUNCTION = frozenset("""
how where what which who whom when why the and for with from this that these those are was were does did has have been will would should
can could not into than then about after before each also only works work exists exist uses use used made make
""".split())


def fold(text: str) -> str:
    return "".join(char for char in unicodedata.normalize("NFD", text or "") if unicodedata.category(char) != "Mn")


def _parts(name: str) -> list[str]:
    return [part.lower() for part in _PART.split(fold(name)) if part]


def _variants(word: str) -> tuple[str, ...]:
    # Plural simples nos dois idiomas: ``orders``, ``pedidos``, ``taxes``, ``funcionarios``.
    found = [word]
    if len(word) > 3 and word.endswith("s"):
        found.append(word[:-1])
        if word.endswith("es"):
            found.append(word[:-2])
    return tuple(found)


def _vote(words: list[str], function_words: bool) -> tuple[int, int]:
    """Quantas palavras são do português e quantas do inglês. Uma palavra que está nos dois dicionários não vota."""
    pt = en = 0
    for word in words:
        if len(word) < 2:
            continue
        variants = _variants(word)
        in_pt = any(item in _PT_CONTENT or (function_words and item in _PT_FUNCTION) for item in variants)
        in_en = any(item in _EN_CONTENT or (function_words and item in _EN_FUNCTION) for item in variants)
        if in_pt == in_en:
            continue
        if in_pt:
            pt += 1
        else:
            en += 1
    return pt, en


def estimate(identifiers: list[str], paths: list[str], headings: list[str]) -> dict:
    """
    O idioma dos nomes do projeto. ``language`` é ``en``, ``pt`` ou ``None`` (não sei); ``reason`` diz por que: ``ok``, ``insufficient``
    (poucas palavras classificadas) ou ``mixed`` (os dois idiomas, sem um dominante). ``pt`` e ``en`` são as contagens que sustentam a
    conta, e ``signal`` a soma delas.
    """
    pt = en = 0
    for name in identifiers:
        found_pt, found_en = _vote(_parts(name), False)
        pt, en = pt + found_pt, en + found_en
    for path in paths:
        words = [part for segment in path.split("/") for part in _parts(segment)]
        found_pt, found_en = _vote(words, False)
        pt, en = pt + found_pt, en + found_en
    for heading in headings:
        found_pt, found_en = _vote(_parts(heading), True)
        pt, en = pt + found_pt, en + found_en
    signal = pt + en
    language, reason = None, "ok"
    if signal < MIN_SIGNAL:
        reason = "insufficient"
    elif en / signal >= MIN_SHARE:
        language = EN
    elif pt / signal >= MIN_SHARE:
        language = PT
    else:
        reason = "mixed"
    return {"v": VERSION, "language": language, "reason": reason, "pt": pt, "en": en, "signal": signal}


def estimate_rows(names: list[tuple[str, str]], paths: list[str], headings: list[str]) -> dict:
    """``names`` são (símbolo, caminho do arquivo). Só entra o que é do projeto: nome virtual (``@``) e teste ficam de fora, porque um teste
    em português num código em inglês é comum e não diz em que idioma o código está."""
    identifiers = [name for name, path in names if not path.startswith("@") and not is_test_path(path)]
    kept = [path for path in paths if not path.startswith("@") and not is_test_path(path)]
    return estimate(identifiers, kept, headings)


def detect_text(text: str) -> str | None:
    """O idioma de uma pergunta, ou ``None`` quando ela é curta ou os dois idiomas pesam parecido (um nome de classe, por exemplo)."""
    words: list[str] = []
    for token in _WORD.findall(fold(text).lower()):
        words.append(token)
    # Um identificador colado (``OrderService``) vira palavras; uma pergunta em linguagem natural já vem separada.
    for raw in re.findall(r"[A-Za-z]+", fold(text)):
        if any(char.isupper() for char in raw[1:]) and any(char.islower() for char in raw):
            words.extend(_parts(raw))
    pt, en = _vote(words, True)
    signal = pt + en
    if signal < MIN_QUERY_SIGNAL:
        return None
    if pt / signal >= MIN_QUERY_SHARE:
        return PT
    if en / signal >= MIN_QUERY_SHARE:
        return EN
    return None


def mismatch(code: str | None, query: str) -> bool:
    """A pergunta está num idioma e o código no outro. Sem estimativa do código, ou sem idioma claro na pergunta, não há aviso."""
    asked = detect_text(query)
    return code is not None and asked is not None and asked != code


__all__ = ["EN", "PT", "estimate", "estimate_rows", "detect_text", "mismatch", "fold"]
