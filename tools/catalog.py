"""读写译文目录。

《Zork Zero》和《Beyond Zork》的英文原文没有公开许可，仓库里的 strings.json 不含 source 字段。
原文由 tools/new_catalog.py 从玩家自备的 story 文件取出，放在不提交的 build/source/<编号>.json。
"""
import json
import os

from build import LOCALE, OUT

NO_SOURCE = {"beyondzork", "zorkzero"}


def path(game):
    return os.path.join(LOCALE, game, "strings.json")


def source_path(game):
    return os.path.join(OUT, "source", game + ".json")


def load(game):
    """返回整个目录，不存在时返回 None。没有原文时条目里不含 source。"""
    if not os.path.exists(path(game)):
        return None
    data = json.load(open(path(game), encoding="utf-8"))
    if game in NO_SOURCE and os.path.exists(source_path(game)):
        source = json.load(open(source_path(game), encoding="utf-8"))
        for e in data["strings"]:
            e["source"] = source[e["id"]]
    return data


def save(game, data):
    strings = data["strings"]
    if game in NO_SOURCE:
        os.makedirs(os.path.dirname(source_path(game)), exist_ok=True)
        with open(source_path(game), "w", encoding="utf-8", newline="\n") as f:
            json.dump({e["id"]: e["source"] for e in strings}, f, ensure_ascii=False, indent=0)
        strings = [{k: v for k, v in e.items() if k != "source"} for e in strings]
    os.makedirs(os.path.dirname(path(game)), exist_ok=True)
    with open(path(game), "w", encoding="utf-8", newline="\n") as f:
        f.write('{"schema_version": 1, "locale": "zh-CN", "source_revision": %s, "strings": [\n' % json.dumps(data["source_revision"]))
        f.write(",\n".join(json.dumps(e, ensure_ascii=False) for e in strings) + "\n]}\n")
