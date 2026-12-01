#!/usr/bin/env python3
"""Monta uma folha para uma pessoa classificar à mão uma amostra dos apontamentos do modelo numa medição.

Lê o relatório JSON da medição (ReviewMeasurementTests), escolhe até N apontamentos do modelo espalhados pelos commits (com defeito
conhecido e de controle, no máximo 2 por commit) e escreve um Markdown com, para cada um, o título e a explicação do modelo e o
trecho do arquivo, como estava no commit revisado. A pessoa marca R (defeito ou risco real), N (ruído) ou ? (não sei).

Uso:
    python scripts/quality-eval/sample_findings.py --report medicao.json --repo . --out folha.md [--count 20] [--seed 7]
"""
from __future__ import annotations

import argparse
import json
import random
import subprocess
import sys


def lower(node):
    """O relatório sai com nomes em PascalCase (System.Text.Json): aqui tudo vira camelCase para ler de um jeito só."""
    if isinstance(node, dict):
        return {(key[:1].lower() + key[1:]): lower(value) for key, value in node.items()}
    if isinstance(node, list):
        return [lower(item) for item in node]
    return node


def git_show(repo: str, commit: str, path: str) -> list[str] | None:
    result = subprocess.run(["git", "-C", repo, "show", f"{commit}:{path}"], capture_output=True, text=True, encoding="utf-8", errors="replace")
    return result.stdout.splitlines() if result.returncode == 0 else None


def context(lines: list[str], line: int, radius: int = 4) -> str:
    start, end = max(1, line - radius), min(len(lines), line + radius)
    rows = []
    for number in range(start, end + 1):
        marker = ">" if number == line else " "
        rows.append(f"{marker}{number:5d} | {lines[number - 1]}")
    return "\n".join(rows)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--report", required=True, nargs="+", help="um ou mais relatórios JSON; juntos, a amostra sai de todos")
    parser.add_argument("--per-case", type=int, default=2, help="no máximo, quantos apontamentos de um mesmo commit (e rodada) entram")
    parser.add_argument("--repo", default=".")
    parser.add_argument("--out", required=True)
    parser.add_argument("--count", type=int, default=20)
    parser.add_argument("--seed", type=int, default=7)
    parser.add_argument("--json", help="também escreve os itens em JSON (para uma página de classificação)")
    args = parser.parse_args()

    cases = []
    for run, path in enumerate(args.report, start=1):
        with open(path, encoding="utf-8-sig") as handle:
            for case in lower(json.load(handle))["cases"]:
                case["key"] = f"{run}:{case['id']}"
                cases.append(case)
    by_id = {case["key"]: case for case in cases}
    pool = {}
    for case in cases:
        findings = [f for f in case["findings"] if f.get("source") == "model" and f.get("line")]
        if findings:
            pool[case["key"]] = findings

    rng = random.Random(args.seed)
    ids = sorted(pool)
    rng.shuffle(ids)
    chosen: list[tuple[str, dict]] = []
    taken: dict[str, int] = {}
    while len(chosen) < args.count and any(taken.get(i, 0) < min(args.per_case, len(pool[i])) for i in ids):
        for case_id in ids:
            if len(chosen) >= args.count:
                break
            if taken.get(case_id, 0) < min(args.per_case, len(pool[case_id])):
                already = [item[1] for item in chosen]
                remaining = [f for f in pool[case_id] if f not in already]
                chosen.append((case_id, rng.choice(remaining)))
                taken[case_id] = taken.get(case_id, 0) + 1
    chosen.sort(key=lambda item: (item[0], item[1]["path"], item[1]["line"]))

    items = []
    out = ["# Amostra para classificar", "",
           "Para cada apontamento do modelo, marque **R** (defeito ou risco real que valeria apontar), **N** (ruído: não é problema, já está "
           "tratado ou é irrelevante) ou **?** (não sei). Responda assim: `1R 2N 3? ...`.", "",
           "A linha marcada com `>` é a apontada, como estava no commit revisado. Onde o commit tem defeito conhecido (linhas que uma "
           "correção posterior removeu), elas aparecem listadas; isso não quer dizer que o apontamento esteja certo.", ""]
    for index, (case_id, finding) in enumerate(chosen, start=1):
        case = by_id[case_id]
        lines = git_show(args.repo, case["id"], finding["path"])
        kind = "controle (sem defeito conhecido)" if case["isControl"] else "com defeito conhecido"
        out += [f"## {index}. {kind}: `{finding['path']}`, linha {finding['line']}", "",
                f"**Título do modelo:** {finding.get('title') or '(sem título)'}", "",
                f"**Explicação:** {(finding.get('explanation') or '').strip()[:600]}", ""]
        if not case["isControl"]:
            known = sorted({d["line"] for d in case["defects"] if d["path"] == finding["path"]})
            out += [f"Linhas deste arquivo que uma correção posterior removeu: {', '.join(map(str, known)) if known else 'nenhuma'}.", ""]
        if lines and finding["line"] <= len(lines):
            out += ["```", context(lines, finding["line"]), "```", ""]
        else:
            out += [f"(o arquivo não está disponível no commit; trecho do achado: `{(finding.get('excerpt') or '').strip()}`)", ""]
        out += ["Sua marca: ", ""]
        items.append({
            "n": index, "commit": case["id"], "control": case["isControl"], "path": finding["path"], "line": finding["line"],
            "title": finding.get("title") or "", "explanation": (finding.get("explanation") or "").strip()[:600],
            "known": [] if case["isControl"] else sorted({d["line"] for d in case["defects"] if d["path"] == finding["path"]}),
            "code": context(lines, finding["line"]) if lines and finding["line"] <= len(lines) else (finding.get("excerpt") or "").strip(),
        })
    with open(args.out, "w", encoding="utf-8", newline="\n") as handle:
        handle.write("\n".join(out))
    if args.json:
        with open(args.json, "w", encoding="utf-8", newline="\n") as handle:
            json.dump(items, handle, ensure_ascii=False)
    print(f"{len(chosen)} apontamentos em {args.out}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
