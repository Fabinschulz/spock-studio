import json
import re
import sys
from collections import Counter
from pathlib import Path

root = Path(sys.argv[1])
diff = json.loads(Path(sys.argv[2]).read_text(encoding="utf-8"))
decl = re.compile(r"\b(?:class|record(?:\s+struct|\s+class)?|struct|interface|enum|delegate\s+\w+(?:<[^>]*>)?)\s+(\w+)")
text_cache: dict[str, str] = {}


def text(path: str) -> str:
    if path not in text_cache:
        text_cache[path] = (root / path).read_text(encoding="utf-8", errors="ignore")
    return text_cache[path]


def types_of(path: str) -> set[str]:
    return set(decl.findall(text(path)))


kinds = Counter()
samples: dict[str, list] = {}
for a, b in diff["missed"]:
    names = types_of(b)
    body = text(a)
    present = [n for n in names if re.search(rf"\b{re.escape(n)}\b", body)]
    inherits = any(re.search(rf":\s*[^{{;]*\b{re.escape(n)}\b", body) for n in names)
    if not present:
        kind = "nome do tipo ausente (membro, extensao, herdado, var, using global)"
    elif inherits:
        kind = "nome presente na lista de heranca"
    else:
        kind = "nome presente, fora de heranca"
    kinds[kind] += 1
    samples.setdefault(kind, []).append((a, b, present[:2]))
print(json.dumps(kinds, ensure_ascii=False, indent=1))
for kind, items in samples.items():
    print("==", kind)
    for item in items[:6]:
        print("  ", item)
