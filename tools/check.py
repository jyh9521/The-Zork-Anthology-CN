"""检查名词表、译文目录、指令词汇和文档。

用法: python tools/check.py
"""
import glob
import json
import os
import re
import subprocess
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from build import LOCALE, ROOT, games, tsv

errors = []


def glossary_check(g, strings, terms):
    seen = 0
    for t in terms:
        if g["id"] not in t["games"] or "match" not in t:
            continue
        rx = re.compile(r"\b(?:%s)\b" % t["match"], re.I)
        want = t.get("check", t["target"])
        want = want if isinstance(want, list) else re.split(r"[|/]", want)
        for e in strings:
            if e["disposition"] == "translated" and g["id"] + " " + e["id"] not in t.get("except", []) and rx.search(e["source"]):
                seen += 1
                if not any(w in e["target"] for w in want):
                    errors.append("%s %s 没有按名词表把 %s 译成 %s: %s" % (g["id"], e["id"], t["en"], "/".join(want), e["target"][:40]))
    return seen


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    terms = json.load(open(os.path.join(LOCALE, "glossary.json"), encoding="utf-8"))["terms"]
    names = [t["en"].lower() for t in terms]
    errors.extend("名词表重复: " + n for n in sorted(set(names)) if names.count(n) > 1)
    if len(glob.glob(os.path.join(LOCALE, "**", "glossary*"), recursive=True)) != 1:
        errors.append("只能有一个共用名词表")
    ids = {g["id"] for g in games()}
    for t in terms:
        if set(t["games"]) - ids:
            errors.append("名词表里有未知的作品编号: " + t["en"])
    for g in games():
        title = [t for t in terms if t["category"] == "作品" and t["target"] == g["title_zh"]]
        if not title or title[0]["status"] != g["title_status"]:
            errors.append("%s 的译名或状态与名词表不一致" % g["id"])
        if g["stage"] == "not_started":
            continue
        d = os.path.join(LOCALE, g["id"])
        catalog = os.path.join(d, "strings.json")
        strings = json.load(open(catalog, encoding="utf-8"))["strings"]
        n = glossary_check(g, strings, terms)
        r = subprocess.run([sys.executable, os.path.join(ROOT, "tools", "baseline", "validate_catalog.py"), "--release", catalog],
                           capture_output=True, encoding="utf-8", env=dict(os.environ, PYTHONIOENCODING="utf-8"))
        if r.returncode:
            errors.append(r.stdout + r.stderr)
        count = {}
        for row in tsv(os.path.join(d, "nouns.tsv")):
            for z in row[1].split("|"):
                count.setdefault(z, set()).add(row[0])
        errors.extend("%s 的名词“%s”对应多个英文: %s" % (g["id"], z, ", ".join(sorted(s))) for z, s in count.items() if len(s) > 1)
        print("%s: %d 条文本，名词表命中 %d 处，可输入名词 %d 个" % (g["id"], len(strings), n, len(count)))
    for row in tsv(os.path.join(LOCALE, "parser", "commands.tsv")):
        try:
            re.compile(re.sub(r"\(\?<(\w+)>", r"(?P<\1>", row[0].replace("{A}", ".+?").replace("{B}", ".+?").replace("{CMD}", ".+?")))
        except re.error as e:
            errors.append("指令格式错误: %s %s" % (row[0], e))
    print("\n".join(errors) if errors else "全部通过")
    sys.exit(1 if errors else 0)


if __name__ == "__main__":
    main()
