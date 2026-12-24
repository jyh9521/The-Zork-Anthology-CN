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
import catalog
from build import LOCALE, OUT, ROOT, games, tsv

errors = []
DASH = re.compile("—|(?<![-<])--(?![->])")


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


def object_check(g, strings, terms):
    """同名的物件和房间在五部作品里用同一个译名。"""
    names = {t["en"].lower(): re.split(r" / ", t["target"]) for t in terms if t.get("object") and g["id"] in t["games"]}
    for e in strings:
        want = names.get(e.get("source", "").strip().lower())
        if want and e["id"].startswith("obj:") and e["target"] not in want:
            errors.append("%s %s 与名词表里的物件名不同: %s，应为 %s" % (g["id"], e["id"], e["target"], "/".join(want)))


def dash_check(g, strings):
    """译文和说明书不用破折号。箭头和表格线不算。"""
    for e in strings:
        if e["disposition"] == "translated" and DASH.search(e["target"]):
            errors.append("%s %s 用了破折号: %s" % (g["id"], e["id"], e["target"][:40]))
    for name in ("manual.md", "walkthrough.md"):
        path = os.path.join(LOCALE, g["id"], "manual", name)
        for n, line in enumerate(open(path, encoding="utf-8") if os.path.exists(path) else [], 1):
            if DASH.search(line):
                errors.append("%s/manual/%s:%d 用了破折号: %s" % (g["id"], name, n, line.strip()[:40]))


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
        data = catalog.load(g["id"])
        strings = data["strings"]
        dash_check(g, strings)
        path = catalog.path(g["id"])
        n = 0
        if "source" not in strings[0]:
            print("%s: 没有本地原文，跳过对照原文的检查。先运行 tools/new_catalog.py 取出原文" % g["id"])
        else:
            n = glossary_check(g, strings, terms)
            object_check(g, strings, terms)
            if g["id"] in catalog.NO_SOURCE:
                if '"source":' in open(path, encoding="utf-8").read():
                    errors.append("%s 的英文原文不能提交" % g["id"])
                path = os.path.join(OUT, "source", g["id"] + "-merged.json")  # 校验程序需要原文，合并成不提交的临时文件
                with open(path, "w", encoding="utf-8") as f:
                    json.dump(data, f, ensure_ascii=False)
        r = subprocess.run([sys.executable, os.path.join(ROOT, "tools", "baseline", "validate_catalog.py"), "--release", path],
                           capture_output=True, encoding="utf-8", env=dict(os.environ, PYTHONIOENCODING="utf-8"))
        if r.returncode and "source" in strings[0]:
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
