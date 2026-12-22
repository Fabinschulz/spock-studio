"""O agente que explica o impacto de uma mudança grande: recebe o que o motor calculou e só o ordena e o explica, sem conta nova nem arquivo de fora.

Ele não escolhe arquivo, relação nem teste: cada nome que escreve precisa estar na lista que recebeu (``contracts.impact_narrative``), e o que falhar na conferência
volta uma vez para ele corrigir. Sem ele, o resultado do impacto continua inteiro; só a narrativa não existe.
"""

from __future__ import annotations

from agents import prompts
from agents.runner import Model, Outcome, ask
from contracts.impact_narrative import MAX_LOOK_FIRST, MAX_SPOTS, MAX_TESTS_FIRST, NARRATIVE_SCHEMA, Known, narrative_from_model

AGENT_ID = "impact-explainer"
AGENT_VERSION = "1"
# O corretor de finalidades do motor conhece seis (classify, plan, architecture, judge, rewrite-query, investigate): o impacto é parte da arquitetura.
PURPOSE = "architecture"
MAX_OUTPUT_TOKENS = 1600
# O que cabe no pedido ao modelo: o topo da ordem de atenção, os testes mais próximos e os pontos cegos, um por tipo.
MAX_FILES_SHOWN = 30
MAX_TESTS_SHOWN = 15
MAX_SPOTS_SHOWN = 12
MAX_CROSSINGS_SHOWN = 8

_TASK = (
    "Você explica ao time o resultado de uma análise de impacto de mudança grande, calculada pelo sistema a partir do mapa do projeto. Use SOMENTE os fatos "
    "abaixo: não invente arquivo, módulo, relação, teste, número, probabilidade nem nota, e não faça conta nova (use os números prontos). A faixa de um arquivo é "
    "a que está nos fatos. Diga o que olhar primeiro e por quê, quais testes rodar antes e quais pontos cegos importam para esta mudança, e diga que o mapa "
    "não vê o que está nos pontos cegos. Formato exato, em JSON: "
    f'{{"schema":"{NARRATIVE_SCHEMA}","summary":{{"text":"uma ou duas frases","evidence":["nome da lista"]}},'
    '"lookFirst":[{"file":"arquivo da lista Arquivos","reason":"uma frase"}],'
    '"testsFirst":[{"file":"arquivo da lista Testes","reason":"uma frase"}],'
    '"blindSpots":[{"kind":"tipo da lista Pontos cegos","reason":"uma frase"}]}. '
    f"'lookFirst' tem no máximo {MAX_LOOK_FIRST} itens, na ordem em que a pessoa deve olhar; 'testsFirst', no máximo {MAX_TESTS_FIRST}; 'blindSpots', no máximo {MAX_SPOTS}. "
    "Em 'file' e em 'kind' copie o nome exatamente como aparece na lista; um nome que não está na lista invalida a resposta. Em 'summary.evidence' cite nomes das "
    "listas (arquivos, testes ou tipos de ponto cego). Escreva nomes de arquivo por inteiro, como na lista."
)


def facts(result: dict) -> tuple[str, Known]:
    """O texto que o modelo lê e o que ele pode citar. Um arquivo só entra na lista de citáveis se o texto o mostra."""
    nodes = {item["file"]: item for item in result["graph"]["dependents"]["items"]}
    order = result["attention"]["order"][:MAX_FILES_SHOWN]
    tests = result["tests"]["items"][:MAX_TESTS_SHOWN]
    first_of_kind: dict[str, dict] = {}
    for spot in result["blindSpots"]:
        first_of_kind.setdefault(spot["kind"], spot)
    spots = list(first_of_kind.values())[:MAX_SPOTS_SHOWN]
    graph = result["graph"]
    by_distance = ", ".join(f"{step['distance']} salto(s): {step['total']}" for step in graph["byDistance"])
    lines = [
        f"Mudança: {result['change']['seeds']} arquivo(s) alterado(s); dependentes alcançados: {graph['dependents']['total']} (por distância: {by_distance}); "
        f"testes alcançados: {result['tests']['total']}; arquivos sem teste direto: {result['attention']['withoutTests']['total']}.",
        "Arquivos (ordem de atenção do sistema, o primeiro é o que mais pede olhar):",
    ]
    lines.extend(_file_line(item, nodes.get(item["file"])) for item in order)
    lines.append("Testes (do mais perto ao mais longe):")
    lines.extend(f"- {item['file']} | {_reason(item['reason'])} | força {item['strength']}" for item in tests)
    lines.append("Ligações entre módulos (módulo dependente -> módulo alterado):")
    lines.extend(
        f"- {item['dependentModule']} -> {item['changedModule']}: {item['relations']} relação(ões)"
        for item in result["boundaries"]["crossings"]["items"][:MAX_CROSSINGS_SHOWN]
    )
    lines.append("Pontos cegos (o que o mapa não vê):")
    lines.extend(f"- {spot['kind']}: {spot['detail']}" for spot in spots)
    known = Known(frozenset(item["file"] for item in order), frozenset(item["file"] for item in tests), frozenset(spot["kind"] for spot in spots))
    body = prompts.neutralize("\n".join(lines))
    return f"<{prompts.TAG}>\n{body}\n</{prompts.TAG}>", known


def explain(model: Model, text: str, result: dict, can_spend) -> Outcome:
    block, known = facts(result)
    asked = prompts.request_block(text or "(sem texto: só os arquivos e módulos da mudança)")
    return ask(
        model,
        agent_id=AGENT_ID,
        purpose=PURPOSE,
        messages=[prompts.system(_TASK), {"role": "user", "content": f"{asked}\n\n{block}"}],
        max_tokens=MAX_OUTPUT_TOKENS,
        response_schema=NARRATIVE_SCHEMA,
        parse=lambda document: narrative_from_model(document, known),
        can_spend=can_spend,
    )


def _file_line(item: dict, node: dict | None) -> str:
    where = "alterado" if node is None else f"dependente a {node['distance']} salto(s), força {node['strength']}"
    signals = "; ".join(f"{signal['name']}: {signal['value']}" for signal in item["signals"]) or "nenhum sinal"
    return f"- {item['file']} | {where} | {item['band']} | {signals}"


def _reason(reason: str) -> str:
    return "teste direto" if reason == "direct" else "teste por dependência transitiva"
