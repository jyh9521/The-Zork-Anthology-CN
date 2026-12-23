"""从 story 文件读出房间和出口，用来核对攻略里的地图。

用法: python tools/rooms.py <story 文件> <strings.json>
"""
import json
import sys

from zmachine import Story

DIRECTIONS = {"north": "n", "south": "s", "east": "e", "west": "w", "ne": "ne", "nw": "nw", "se": "se", "sw": "sw",
              "up": "u", "down": "d", "in": "in", "out": "out", "land": "land"}


V6 = dict(zip((0x3f, 0x3e, 0x3d, 0x3c, 0x3b, 0x3a, 0x39, 0x38, 0x37, 0x36, 0x35, 0x34), ("n", "ne", "e", "se", "s", "sw", "w", "nw", "u", "d", "in", "out")))


def exits6(s):
    """第 6 版（《佐克零》）的物件表和属性格式不同，方向属性的编号是固定的。"""
    r = {}
    for o in range(1, (s.w(s.objects + 126 + 12) - s.objects - 126) // 14 + 1):
        p = s.w(s.objects + 126 + (o - 1) * 14 + 12)
        p += 1 + 2 * s.d[p]
        found = {}
        while s.d[p]:
            num, length = s.d[p] & 63, 2 if s.d[p] & 64 else 1
            if s.d[p] & 128:
                p += 1
                length = s.d[p] & 63 or 64
            p += 1
            if num in V6 and length != 2:
                found[V6[num]] = 0 if length == 3 else s.d[p + 4] if length == 5 else s.d[p]
            p += length
        r[o] = found
    return r


def exits(s):
    """返回 {房间编号: {方向: 目标编号}}。目标由例程决定的出口记为 0，只有一句拒绝的话的方向不列出。"""
    if s.d[0] == 6:
        return exits6(s)
    prop = {}
    n = s.d[s.dict]
    size, count, a = s.d[s.dict + n + 1], s.w(s.dict + n + 2), s.dict + n + 4
    words = {}
    for i in range(count):
        e = a + i * size
        words[s.s(e)[0]] = s.d[e + 4:e + size]
    for word, d in DIRECTIONS.items():
        if word not in words:
            continue
        flags, x, y = words[word][:3]
        # 标志的低两位为 3 时，属性编号在第一个数据字节，否则在第二个
        prop[x if flags & 3 == 3 else y] = d
    r = {}
    for o in range(1, s.object_count() + 1):
        e = s.objects + 62 + (o - 1) * 9
        p = s.w(e + 7)
        p += 1 + 2 * s.d[p]
        found = {}
        while s.d[p]:
            num, length = s.d[p] & 31, (s.d[p] >> 5) + 1
            if num in prop:
                if length in (1, 4, 5):
                    found[prop[num]] = s.d[p + 1]
                elif length == 3:
                    found[prop[num]] = 0
            p += 1 + length
        r[o] = found
    return r


def names(path):
    return {int(e["id"][4:]): e["target"] for e in json.load(open(path, encoding="utf-8"))["strings"] if e["id"].startswith("obj:")}


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    s = Story(open(sys.argv[1], "rb").read())
    zh = names(sys.argv[2])
    for o, x in exits(s).items():
        if x:
            print(o, zh.get(o), " ".join("%s>%s" % (d, "%d%s" % (t, zh.get(t)) if t else "?") for d, t in x.items()))
