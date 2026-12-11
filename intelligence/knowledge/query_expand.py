"""Expansão determinística da consulta: português → termos em inglês que costumam aparecer no código.

Não chama modelo. O propósito ``rewrite-query`` continua disponível para uma reformulação agentic depois; este
passo barato cobre o gap medido (pergunta em PT, identificadores em EN) sem chave nem latência de LLM.
"""

from __future__ import annotations

import re
import unicodedata
from dataclasses import dataclass

# No máximo estes acréscimos entram na consulta expandida: demais termos diluem o BM25.
MAX_ADDED = 6
# A ponte (``bridge``) devolve radicais, não termos: cada um vira vários termos reais do projeto. Dez radicais cobrem uma pergunta longa.
MAX_BRIDGED = 10

_TOKEN = re.compile(r"[A-Za-zÀ-ÿ_][\wÀ-ÿ\-]*")

# Frases (todas as palavras precisam aparecer) → expansões. Ordem: mais específicas primeiro.
_PHRASES: tuple[tuple[tuple[str, ...], tuple[str, ...]], ...] = (
    (("orcamento", "token"), ("budget", "modelbroker")),
    (("orcamento", "tokens"), ("budget", "modelbroker")),
    (("previsao", "entrega"), ("forecast", "forecastcalculator")),
    (("aprovacao", "humana"), ("approval", "approvedwriter")),
    (("antes", "gravar"), ("approval", "approvedwriter")),
    (("servidor", "mcp"), ("mcpserver", "mcp")),
    (("runtime", "python"), ("loopback", "langgraph")),
    (("divide", "trecho"), ("chunking",)),
    (("divide", "arquivo"), ("chunking",)),
    (("token", "github"), ("dpapi", "secretvault")),
    (("token", "windows"), ("dpapi", "secretvault")),
    (("modelo", "finalidade"), ("modelpurpose", "modelgateway")),
)

# Uma palavra (já sem acento, minúscula) → expansões em inglês úteis no código.
_WORDS: dict[str, tuple[str, ...]] = {
    "aprovacao": ("approval", "approve"),
    "aprovado": ("approval", "approve"),
    "auditoria": ("audit",),
    "chave": ("key", "apikey"),
    "checkpoint": ("checkpoint",),
    "cofre": ("vault",),
    "conexao": ("connection",),
    "contexto": ("context",),
    "credencial": ("credential", "secret"),
    "decisao": ("decision",),
    "descoberta": ("discovery",),
    "desfazer": ("revert", "undo"),
    "drift": ("drift",),
    "entrega": ("delivery",),
    "evidencia": ("evidence", "chunk"),
    "falha": ("fail", "failure"),
    "finalidade": ("purpose",),
    "fluxo": ("workflow", "flow"),
    "forecast": ("forecast",),
    "ferramenta": ("tool", "mcp"),
    "ferramentas": ("tool", "tools", "mcp"),
    "guarda": ("vault", "store"),
    "guardado": ("vault", "store"),
    "indice": ("index", "knowledge"),
    "integracao": ("integration", "connector"),
    "investigacao": ("investigation",),
    "juiz": ("judge",),
    "marco": ("milestone",),
    "metrica": ("metric", "flow"),
    "modelo": ("model", "gateway"),
    "orcamento": ("budget",),
    "pagina": ("page", "pagination"),
    "paginacao": ("pagination", "page"),
    "pedido": ("request", "goal"),
    "planejamento": ("planning", "plan"),
    "politica": ("policy",),
    "portfolio": ("portfolio",),
    "previsao": ("forecast",),
    "provedor": ("provider",),
    "provedores": ("provider", "providers"),
    "recuperacao": ("retrieval", "search"),
    "redigido": ("redact", "secret", "secretscanner"),
    "redigidos": ("redact", "secret", "secretscanner"),
    "retoma": ("resume", "retry"),
    "retomar": ("resume", "retry"),
    "reversao": ("revertservice", "revert"),
    "reverter": ("revertservice", "revert"),
    "risco": ("risk",),
    "segredo": ("secret", "secretscanner"),
    "segredos": ("secret", "secretscanner"),
    "sincronizacao": ("sync",),
    "sincronizar": ("sync",),
    "stdout": ("stdout", "process"),
    "trecho": ("chunk",),
    "trechos": ("chunk", "chunking"),
    "validacao": ("validation", "validate"),
    "vinculo": ("link", "integration"),
    "windows": ("dpapi",),
}

# A ponte do português para o código em inglês. Chave: radical da palavra sem acento (casa com qualquer palavra que comece por ele);
# valor: radicais em inglês que o código costuma usar para a mesma ideia. Não são termos de nenhum projeto: quem os confronta com o
# vocabulário do projeto é ``index.vocabulary``, e o que o projeto não tem sai. É vocabulário de software e de negócio em geral, sem
# nome de arquivo, de classe ou de produto do Spock.
_BRIDGE_STEMS: dict[str, tuple[str, ...]] = {
    "abandon": ("abandon", "stale", "orphan"), "acoes": ("action",), "agend": ("schedul",), "alert": ("alert",), "analis": ("analy",),
    "apag": ("delet", "remov"), "aplicac": ("applic",), "aplicad": ("appl",), "aplicar": ("appl",), "aprov": ("approv",),
    "arquiv": ("file",), "assinatura": ("signature", "subscription"), "atualiz": ("updat", "upgrad", "refresh"),
    "autentic": ("auth",), "autoriz": ("authoriz",), "bloque": ("block", "lock"), "busca": ("search", "lookup", "find"),
    "buscar": ("search", "lookup", "find"), "calcul": ("calculat", "comput"), "cancel": ("cancel",), "carrinho": ("cart",),
    "catalog": ("catalog",), "classific": ("classif",), "clien": ("customer", "client"), "clone": ("clone",), "cobranc": ("billing", "charge"),
    "codigo": ("code",), "comando": ("command",), "compar": ("compar", "match"), "compat": ("compat",), "configur": ("config", "setting"),
    "conexao": ("connect",), "conexoes": ("connect",), "consult": ("query", "lookup"), "contrato": ("contract",), "conteudo": ("content",),
    "convers": ("convert",), "copia": ("copy",), "custo": ("cost",), "dados": ("data",), "decis": ("decision",), "declar": ("declar",),
    "desconto": ("discount",), "desempenho": ("performance",), "detect": ("detect",), "diretorio": ("director",), "dispar": ("trigger", "dispatch"),
    "document": ("document",), "dominio": ("domain",), "edica": ("edit",), "editar": ("edit",), "empresa": ("company",), "encontr": ("find",),
    "entidade": ("entity",), "enviar": ("send", "submit"), "envio": ("send", "submit"), "erro": ("error",), "escopo": ("scope",),
    "especifica": ("spec",), "estoque": ("stock", "inventory"), "etapa": ("step", "stage"), "evento": ("event",), "exclu": ("delet", "remov"),
    "execuc": ("execut",), "executa": ("execut", "run"), "exib": ("display", "render"), "expir": ("expir",), "exporta": ("export",),
    "fatura": ("invoice",), "filtr": ("filter",), "fila": ("queue",), "finaliz": ("finaliz", "complet"), "formulario": ("form",),
    "fornecedor": ("supplier", "vendor"), "frete": ("shipping", "freight"), "funcionalid": ("feature",), "funcionario": ("employee",),
    "gerac": ("generat",), "gerad": ("generat",), "gerar": ("generat",), "gerencia": ("manag",), "gerenciad": ("manag",), "grava": ("save", "persist", "store"),
    "histor": ("history",), "identific": ("identif",), "imagem": ("image",), "imposto": ("tax",), "importa": ("import",), "indice": ("index",),
    "intencao": ("intent",), "jornada": ("journey",), "limit": ("limit",), "limp": ("clean", "purge", "prune"), "linguagem": ("language",),
    "lista": ("list",), "mapa": ("map",), "mensagem": ("message",), "mescl": ("merge",), "metodo": ("method",), "migra": ("migrat",),
    "monit": ("monitor",), "monta": ("build", "compos", "assembl"), "mudanca": ("change",), "nome": ("name",), "notific": ("notif",),
    "nuvem": ("cloud",), "opcao": ("option",), "operac": ("operation",), "ordena": ("sort",), "organiz": ("organiz",), "pacote": ("package",),
    "pagamento": ("payment",), "pagar": ("pay",), "painel": ("dashboard", "panel"), "papel": ("role",), "papeis": ("role",),
    "parametro": ("param",), "pasta": ("folder", "director"), "pedido": ("order", "request"), "perfil": ("profile",), "permiss": ("permission",),
    "pesquis": ("search", "query"), "plano": ("plan",), "politica": ("polic",), "prazo": ("deadline", "due"), "preco": ("price",),
    "prioridade": ("priorit",), "process": ("process",), "produto": ("product",), "projeto": ("project",), "publica": ("publish",),
    "qualidade": ("quality",), "rascunho": ("draft",), "recurso": ("resource",), "regra": ("rule",), "registr": ("regist", "record"),
    "relatorio": ("report",), "remov": ("remov",), "repositorio": ("repositor",), "requisic": ("request",), "resposta": ("response", "answer"),
    "resultado": ("result",), "resumo": ("summar",), "revis": ("review",), "rota": ("route",), "rotina": ("routine",), "saldo": ("balance",),
    "salvar": ("save",), "seguranc": ("secur",), "senha": ("password",), "sensivel": ("sensitiv",), "sensiveis": ("sensitiv",),
    "servico": ("service",), "sessao": ("session",), "sincron": ("sync",), "situacao": ("status", "state"), "sugest": ("suggest", "proposal"),
    "suporte": ("support",), "tarefa": ("task",), "taxa": ("rate", "fee"), "tela": ("screen", "page"), "teste": ("test",), "tipo": ("type", "kind"),
    "usuario": ("user",), "valida": ("valid",), "valor": ("value", "amount"), "vencimento": ("due", "expir"), "venda": ("sale",),
    "versao": ("version",), "versoes": ("version",), "visao": ("view",), "vulnerab": ("vulnerab",),
}
# Palavras que só valem inteiras (e no plural): o radical casaria com outra coisa ("conta" com "contagem", "ambiente" com "ambientes de IA").
_BRIDGE_WHOLE: dict[str, tuple[str, ...]] = {
    "ambiente": ("environment",), "capacidade": ("capabilit",), "conta": ("account",), "gestao": ("manag",), "horario": ("time", "schedul"),
    "linha": ("line",), "regras": ("rule",), "velho": ("stale", "old"), "velha": ("stale", "old"), "antigo": ("legacy", "old"),
}


@dataclass(frozen=True)
class ExpandedQuery:
    original: str
    text: str
    added: tuple[str, ...]

    @property
    def changed(self) -> bool:
        return bool(self.added)


def fold(text: str) -> str:
    """Remove acentos para casar 'previsão' com a chave 'previsao'."""
    decomposed = unicodedata.normalize("NFD", text or "")
    return "".join(char for char in decomposed if unicodedata.category(char) != "Mn")


def expand(query: str) -> ExpandedQuery:
    """Devolve a consulta original acrescida dos sinônimos EN; se nada casar, devolve a própria consulta."""
    original = query or ""
    folded = fold(original).lower()
    tokens = [token.lower() for token in _TOKEN.findall(folded)]
    token_set = set(tokens)
    added: list[str] = []

    covered: set[str] = set()
    for phrase, expansions in _PHRASES:
        if all(word in token_set for word in phrase):
            _append(added, expansions)
            covered.update(phrase)
        if len(added) >= MAX_ADDED:
            break

    # Tokens já cobertos por uma frase não ganham expansão solta (evita 'modelo' diluir 'orçamento de tokens').
    if len(added) < MAX_ADDED:
        for token in tokens:
            if token in covered:
                continue
            if token in _WORDS:
                _append(added, _WORDS[token])
            if len(added) >= MAX_ADDED:
                break

    if not added:
        return ExpandedQuery(original, original, ())
    # Os acréscimos vão no fim: a pergunta da pessoa continua ditando a ordem dos primeiros termos do FTS.
    text = f"{original} {' '.join(added)}"
    return ExpandedQuery(original, text, tuple(added))


def bridge_entries(query: str) -> list[tuple[str, tuple[str, ...]]]:
    """Cada palavra da pergunta (sem acento, minúscula) que tem radical em inglês conhecido, com os radicais, na ordem em que aparecem."""
    entries: list[tuple[str, tuple[str, ...]]] = []
    for token in (token.lower() for token in _TOKEN.findall(fold(query or ""))):
        found = _BRIDGE_WHOLE.get(token) or _BRIDGE_WHOLE.get(token.removesuffix("s")) or _bridged_by_stem(token)
        if found and all(token != word for word, _ in entries):
            entries.append((token, found))
    return entries


def bridge(query: str) -> list[str]:
    """Radicais em inglês para as palavras do português da pergunta, na ordem em que elas aparecem, sem repetir e até ``MAX_BRIDGED``.

    Só traduz; não sabe se o projeto usa esses radicais. Quem decide é ``index.vocabulary``: a ponte só vale para o código que está em
    inglês, e num projeto em português nenhum radical existe e nada muda.
    """
    stems: list[str] = []
    for _, found in bridge_entries(query):
        for stem in found:
            if stem not in stems and len(stems) < MAX_BRIDGED:
                stems.append(stem)
    return stems


def _bridged_by_stem(token: str) -> tuple[str, ...] | None:
    if len(token) < 4:
        return None
    matches = [key for key in _BRIDGE_STEMS if token.startswith(key)]
    return _BRIDGE_STEMS[max(matches, key=len)] if matches else None


def _append(target: list[str], expansions: tuple[str, ...]) -> None:
    for term in expansions:
        if term not in target and len(target) < MAX_ADDED:
            target.append(term)


__all__ = ["ExpandedQuery", "MAX_ADDED", "MAX_BRIDGED", "bridge", "bridge_entries", "expand", "fold"]
