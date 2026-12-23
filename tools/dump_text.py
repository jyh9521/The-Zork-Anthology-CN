"""按例程列出一部游戏的全部可见文本，供翻译时查看上下文。

用法: python tools/dump_text.py <story 文件> > build/zork1.txt
"""
import sys
from zmachine import Story

SHOW = {"print_obj": "<obj>", "print_paddr": "<str>", "print_num": "<num>", "print_char": "<ch>",
        "print_addr": "<word>", "new_line": "<nl>"}

# 《Beyond Zork》把“the ”等短字符串放在动态内存和例程之间，由全局变量和方向表引用
LOW = {(57, "871221"): (0xd328, 0xd3d4)}


def esc(t):
    return t.replace("\\", "\\\\").replace("\n", "\\n")


def inventory(s):
    """返回 (内联字符串 {地址: 文本}, 高位字符串 {地址: 文本}, 例程表)。"""
    code, end = s.code()
    inline = {i.addr: i.text for _, r in code.values() for i in r if i.text is not None}
    high = {}
    if (s.release, s.serial) in LOW:
        a, stop = LOW[s.release, s.serial]
        while a < stop:
            high[a], a = s.s(a)
            a += -a % 4
    a = end + -end % s.even
    while a < min(s.length, len(s.d)) - 1:
        t, n = s.s(a)
        high[a] = t
        a = n + -n % s.even
    return inline, high, code


def main():
    sys.stdout.reconfigure(encoding="utf-8", newline="\n")
    s = Story(open(sys.argv[1], "rb").read())
    inline, high, code = inventory(s)
    used = {}
    for a, (_, r) in code.items():
        line = []
        for i in r:
            if i.text is not None:
                line.append("%05x|%s%s" % (i.addr, esc(i.text), "<RET>" if i.name == "print_ret" else ""))
            elif i.name in SHOW:
                x = i.args[0] if i.args else None
                if i.name == "print_paddr" and x[0] == "n":
                    line.append("<str %05x>" % s.string_addr(x[1]))
                elif i.name == "print_obj" and x[0] == "n":
                    line.append("<obj %s>" % s.obj(x[1])["name"])
                elif i.name == "print_char" and x[0] == "n":
                    line.append("<ch %s>" % chr(x[1]))
                else:
                    line.append(SHOW[i.name])
            for k, v in i.args:
                if k == "n" and s.string_addr(v) in high:
                    used.setdefault(s.string_addr(v), set()).add(a)
        if any("|" in x for x in line):
            print("## %05x" % a)
            print("\n".join(line))
    print("## HIGH")
    owner = {}
    for n in range(1, s.object_count() + 1):
        o = s.obj(n)
        for p, (_, v) in o["props"].items():
            if len(v) == 2 and s.string_addr(int.from_bytes(v, "big")) in high:
                owner.setdefault(s.string_addr(int.from_bytes(v, "big")), []).append("%s.p%d" % (o["name"], p))
    for a, t in high.items():
        print("%05x|%s   {%s}" % (a, esc(t), ",".join(["%05x" % u for u in sorted(used.get(a, []))] + owner.get(a, []))))
    words = s.words()
    print("## OBJECTS")
    for n in range(1, s.object_count() + 1):
        o = s.obj(n)
        w = []
        for p, (_, v) in sorted(o["props"].items(), reverse=True):
            if len(v) % 2 == 0:
                ws = [words.get(int.from_bytes(v[i:i + 2], "big"), (None,))[0] for i in range(0, len(v), 2)]
                if all(ws):
                    w.append("%d:%s" % (p, ",".join(ws)))
            if p == 16:
                w.append("adj:" + ",".join(x[0] for x in words.values() if x[1][0] & 0x20 and any(b in x[1][1:3] for b in v)))
        print("%d|%s   {%s} in %s" % (n, o["name"], " ".join(w), o["parent"]))


if __name__ == "__main__":
    main()
