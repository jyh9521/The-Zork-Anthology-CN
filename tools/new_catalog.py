"""为一部 v3 作品建立或更新译文目录，沿用其他作品里原文完全相同的译文。

用法: python tools/new_catalog.py <编号> <story 文件> [参考作品 ...]

已有的译文保留。沿用来的条目标为 needs_review，因为同一句英文在另一部作品里可能要换译法。
"""
import collections
import difflib
import hashlib
import json
import os
import sys

from build import LOCALE, ROOT
from dump_text import inventory
from zmachine import Story


def sha(t):
    return hashlib.sha256(t.encode("utf-8")).hexdigest()


def load(game):
    p = os.path.join(LOCALE, game, "strings.json")
    return json.load(open(p, encoding="utf-8"))["strings"] if os.path.exists(p) else []


def rows(story):
    """(编号, 上下文, 原文)，顺序与 story 文件一致。"""
    inline, high, code = inventory(story)
    where = {i.addr: a for a, (_, r) in code.items() for i in r if i.text is not None}
    out = [("str:%05x" % a, "例程 %05x" % where[a], t) for a, t in sorted(inline.items())]
    owned = {int.from_bytes(v, "big") * 2 for n in range(1, story.object_count() + 1)
             for _, v in story.obj(n)["props"].values() if len(v) == 2}
    out += [("str:%05x" % a, "物件" if a in owned else "文本表", t) for a, t in sorted(high.items())]
    out += [("obj:%03d" % n, "物件或房间名", story.obj(n)["name"]) for n in range(1, story.object_count() + 1)]
    return out


def aligned(entries, ref):
    """按例程对齐两部作品，返回 {编号: 参考条目}。短句在不同例程里译法不同，要以对应例程为准。"""
    def group(es):
        g = collections.OrderedDict()
        for e in es:
            if e["context"].startswith("例程"):
                g.setdefault(e["context"], []).append(e)
        return g
    theirs = {k: (v, [x["source"] for x in v]) for k, v in group(ref).items()}
    out = {}
    for mine in group(entries).values():
        src = [x["source"] for x in mine]
        best, score = None, 0
        for v, other in theirs.values():
            if set(src) & set(other):
                m = difflib.SequenceMatcher(None, src, other, autojunk=False)
                n = sum(len("".join(src[b.a:b.a + b.size])) + b.size for b in m.get_matching_blocks())
                if n > score:
                    best, score = (v, m), n
        if best:
            for b in best[1].get_matching_blocks():
                if b.size == 1 and len(src[b.a]) < 5:  # 单独一个标点对上不算数
                    continue
                for i in range(b.size):
                    out[mine[b.a + i]["id"]] = best[0][b.b + i]
    return out


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    game, path, refs = sys.argv[1], sys.argv[2], sys.argv[3:]
    data = open(path, "rb").read()
    story = Story(data)
    old = {e["id"]: e for e in load(game)}
    known = {"str": collections.defaultdict(collections.Counter), "obj": collections.defaultdict(collections.Counter)}
    for r in refs:
        for e in load(r):
            if e["target"] is not None:
                known[e["id"][:3]][e["source"]][(e["target"], e["disposition"], e["reason"])] += 1
    entries, carried = [], 0
    for key, context, text in rows(story):
        e = old.get(key)
        if e is None or e["source"] != text:
            e = {"id": key, "resource": os.path.basename(path), "context": context, "text_role": "other" if key[0] == "o" else "story",
                 "source": text, "source_sha256": sha(text), "target": None, "disposition": "untranslated", "reason": "",
                 "review": "needs_review", "review_source_sha256": ""}
            if known[key[:3]].get(text):
                e["target"], e["disposition"], e["reason"] = known[key[:3]][text].most_common(1)[0][0]
                carried += 1
        entries.append(e)
    unsure = []
    for r in refs:
        match = aligned(entries, load(r))
        for e in entries:
            if e["id"] in old or e["target"] is None or e["id"][:3] != "str":
                continue
            if e["id"] in match:
                for k in ("target", "disposition", "reason"):
                    e[k] = match[e["id"]][k]
            elif len({t[0] for t in known["str"][e["source"]]}) > 1:
                unsure.append(e)
    rev = "%s release %d serial %s" % (game, int.from_bytes(data[2:4], "big"), data[18:24].decode())
    os.makedirs(os.path.join(LOCALE, game), exist_ok=True)
    with open(os.path.join(LOCALE, game, "strings.json"), "w", encoding="utf-8", newline="\n") as f:
        f.write('{"schema_version": 1, "locale": "zh-CN", "source_revision": %s, "strings": [\n' % json.dumps(rev))
        f.write(",\n".join(json.dumps(e, ensure_ascii=False) for e in entries) + "\n]}\n")
    print("%s: %d 条，本次沿用 %d 条，未翻译 %d 条" % (game, len(entries), carried, sum(e["target"] is None for e in entries)))
    for e in unsure:
        print("  译法不确定: %s %s %r => %s" % (e["id"], e["context"], e["source"], e["target"]))


if __name__ == "__main__":
    main()
