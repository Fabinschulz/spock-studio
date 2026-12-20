"""Prototipo de extrator C# com tree-sitter, so para a prova de conceito (fora do produto).

Mede tres variantes contra o oraculo do Roslyn:
  A: tipos nomeados (como o extrator atual, mas com global using, alias, using static, nome qualificado e extensao)
  B: A + ancestrais por heranca (arestas inferidas)
"""
import json
import sys
import time
from collections import defaultdict
from pathlib import Path

import tree_sitter_c_sharp as tscs
from tree_sitter import Language, Parser

root = Path(sys.argv[1])
oracle = json.loads(Path(sys.argv[2]).read_text(encoding="utf-8"))
files = [f for f in oracle["files"] if f.endswith(".cs")]
truth = {(a, b) for a, t in oracle["edges"].items() for b in t}

parser = Parser(Language(tscs.language()))


def text_of(node) -> str:
    return node.text.decode("utf-8")


def walk(node):
    stack = [node]
    while stack:
        current = stack.pop()
        yield current
        stack.extend(reversed(current.children))


def qualified(node) -> str:
    return text_of(node).replace(" ", "")


started = time.time()
info = {}
for rel in files:
    source = (root / rel).read_bytes().lstrip(b"\xef\xbb\xbf")
    tree = parser.parse(source)
    decls = []  # (name, namespace, bases)
    usings, global_usings, statics, aliases = [], [], [], {}
    idents = set()
    qualified_names = set()
    ext_methods = []  # (name, namespace)
    members_called = set()

    def namespace_of(node):
        parts = []
        current = node.parent
        while current is not None:
            if current.type in ("namespace_declaration", "file_scoped_namespace_declaration"):
                name = current.child_by_field_name("name")
                parts.append(qualified(name))
            current = current.parent
        return ".".join(reversed(parts))

    for node in walk(tree.root_node):
        kind = node.type
        if kind == "using_directive":
            is_global = any(child.type == "global" or text_of(child) == "global" for child in node.children if not child.is_named)
            is_static = any(text_of(child) == "static" for child in node.children if not child.is_named)
            named = [child for child in node.children if child.is_named]
            alias_field = node.child_by_field_name("name")
            if alias_field is not None and len(named) >= 2:
                target = named[-1]
                aliases[text_of(alias_field)] = qualified(target)
            elif named:
                target = qualified(named[-1])
                (statics if is_static else global_usings if is_global else usings).append(target)
                if is_global and is_static:
                    statics.append(target)
        elif kind in ("class_declaration", "record_declaration", "struct_declaration", "interface_declaration", "enum_declaration", "record_struct_declaration"):
            name = node.child_by_field_name("name")
            bases = []
            for child in node.children:
                if child.type == "base_list":
                    for base in child.named_children:
                        bases.append(qualified(base).split("<")[0].split(".")[-1])
            if name is not None:
                decls.append((text_of(name), namespace_of(node), bases))
        elif kind == "method_declaration":
            params = node.child_by_field_name("parameters")
            if params is not None and params.named_children:
                first = params.named_children[0]
                if any(text_of(child) == "this" for child in first.children):
                    ext_methods.append((text_of(node.child_by_field_name("name")), namespace_of(node)))
        elif kind == "identifier":
            idents.add(text_of(node))
        elif kind == "qualified_name":
            qualified_names.add(qualified(node))
        elif kind == "invocation_expression":
            function = node.child_by_field_name("function")
            if function is not None and function.type == "member_access_expression":
                members_called.add(text_of(function.child_by_field_name("name")).split("<")[0])
    info[rel] = {
        "decls": decls, "usings": usings, "aliases": aliases, "statics": statics, "idents": idents, "qualified": qualified_names,
        "ext": ext_methods, "called": members_called, "namespaces": {d[1] for d in decls},
        "file_ns": namespace_of(tree.root_node.children[0]) if False else None,
    }
    info[rel]["global"] = global_usings
parse_seconds = time.time() - started

global_scopes = sorted({u for item in info.values() for u in item["global"]})
by_type = defaultdict(list)  # nome -> [(arquivo, namespace)]
ext_by_name = defaultdict(list)
for rel, item in info.items():
    for name, namespace, _ in item["decls"]:
        by_type[name].append((rel, namespace))
    for name, namespace in item["ext"]:
        ext_by_name[name].append((rel, namespace))


def visible_scopes(rel):
    item = info[rel]
    scopes = {""}
    for namespace in item["namespaces"]:
        parts = namespace.split(".")
        scopes.update(".".join(parts[:i]) for i in range(1, len(parts) + 1))
    scopes.update(item["usings"])
    scopes.update(item["statics"])
    scopes.update(global_scopes)
    return scopes


def edges_a(rel):
    item = info[rel]
    scopes = visible_scopes(rel)
    found = {}
    own_types = {d[0] for d in item["decls"]}
    names = set(item["idents"])
    for alias, target in item["aliases"].items():
        if alias in names:
            names.add(target.split(".")[-1])
            full_ns = ".".join(target.split(".")[:-1])
            for other, namespace in by_type.get(target.split(".")[-1], []):
                if namespace == full_ns and other != rel:
                    found[other] = "alias"
    for name in names:
        for other, namespace in by_type.get(name, []):
            if other != rel and (namespace in scopes) and name not in own_types:
                found.setdefault(other, "tipo")
    for qname in item["qualified"]:
        parts = qname.split(".")
        for cut in range(len(parts) - 1, 0, -1):
            namespace, name = ".".join(parts[:cut]), parts[cut]
            for other, ns in by_type.get(name, []):
                if other != rel and ns == namespace:
                    found.setdefault(other, "qualificado")
    for method in item["called"]:
        for other, namespace in ext_by_name.get(method, []):
            if other != rel and namespace in scopes:
                found.setdefault(other, "extensao")
    return found


def ancestors(rel):
    seen_files = set()
    pending = [(rel, d) for d in info[rel]["decls"]]
    visited = set()
    while pending:
        current_rel, (name, namespace, bases) = pending.pop()
        scopes = visible_scopes(current_rel)
        for base in bases:
            for other, ns in by_type.get(base, []):
                if ns in scopes and (other, base) not in visited:
                    visited.add((other, base))
                    if other != rel:
                        seen_files.add(other)
                    for decl in info[other]["decls"]:
                        if decl[0] == base:
                            pending.append((other, decl))
    return seen_files


variant_a = {}
variant_b = {}
variant_c = {}
for rel in files:
    direct = edges_a(rel)
    variant_a[rel] = set(direct)
    variant_b[rel] = set(direct) | ancestors(rel)
    used_ancestors = set()
    for other in direct:
        used_ancestors |= ancestors(other)
    used_ancestors.discard(rel)
    variant_c[rel] = set(direct) | used_ancestors


def score(variant):
    found = {(a, b) for a, targets in variant.items() for b in targets if b in set(files)}
    hit = truth & found
    return {"edges": len(found), "hit": len(hit), "recall": round(len(hit) / len(truth), 4), "precision": round(len(hit) / len(found), 4)}


print(json.dumps({"parseSeconds": round(parse_seconds, 1), "oracle": len(truth), "A_tipos_nomeados": score(variant_a), "B_mais_ancestrais": score(variant_b), "C_ancestrais_dos_tipos_usados": score(variant_c)}, indent=1))
Path(sys.argv[3]).write_text(json.dumps({"A": sorted((a, b) for a, t in variant_a.items() for b in t), "B": sorted((a, b) for a, t in variant_b.items() for b in t)}), encoding="utf-8")
