"""把“编号|译文”文本合并进译文目录，物件行可以在末尾加量词。

用法: python tools/import_text.py <编号> <文件> ...

编号是五位地址，或物件编号。∅ 或空译文表示中文不需要这一段，“=”表示保留原文。
"""
import json
import os
import re
import sys

from build import LOCALE, tsv


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    game, files = sys.argv[1], sys.argv[2:]
    path = os.path.join(LOCALE, game, "strings.json")
    head, data = open(path, encoding="utf-8").readline(), json.load(open(path, encoding="utf-8"))
    by = {e["id"]: e for e in data["strings"]}
    cpath = os.path.join(LOCALE, game, "classifiers.tsv")
    classifier = {int(r[0]): r[1] for r in tsv(cpath)} if os.path.exists(cpath) else {}
    seen = set()
    for f in files:
        for n, line in enumerate(open(f, encoding="utf-8"), 1):
            line = line.rstrip("\n")
            if not line or line.startswith("#"):
                continue
            key, text = line.split("|", 1)
            obj = len(key) < 5
            if obj:
                key = "obj:%03d" % int(key)
                if "|" in text:
                    text, c = text.split("|")
                    if c:
                        classifier[int(key[4:])] = c
            else:
                key = "str:" + key
            if key not in by or key in seen:
                sys.exit("%s:%d 编号不存在或重复: %s" % (f, n, key))
            seen.add(key)
            e = by[key]
            text = re.sub(r"\\n", "\n", text)
            e["reason"] = ""
            if text == "=":
                e["target"], e["disposition"], e["reason"] = e["source"], "keep_source", "图形或专有名称，保留原文"
            elif text in ("", "∅"):
                e["target"], e["disposition"], e["reason"] = "", "intentional_empty", "英文冠词或连接词，中文语序不需要"
            else:
                e["target"], e["disposition"] = text, "translated"
            e["review"], e["review_source_sha256"] = "needs_review", ""
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(head)
        f.write(",\n".join(json.dumps(e, ensure_ascii=False) for e in data["strings"]) + "\n]}\n")
    with open(cpath, "w", encoding="utf-8", newline="\n") as f:
        f.write("# 物件编号\t量词\t译名（便于对照）\n")
        for k in sorted(classifier):
            f.write("%d\t%s\t%s\n" % (k, classifier[k], by["obj:%03d" % k]["target"]))
    left = [e["id"] for e in data["strings"] if e["target"] is None]
    print("%s: 合并 %d 条，还有 %d 条未翻译 %s" % (game, len(seen), len(left), " ".join(left[:20])))


if __name__ == "__main__":
    main()
