"""生成语言数据、中文解释器和安装器。

用法: python tools/build.py            全部
      python tools/build.py --data     只生成 build/data/*.txt
"""
import glob
import hashlib
import json
import os
import re
import struct
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
LOCALE = os.path.join(ROOT, "locales", "zh-CN")
OUT = os.path.join(ROOT, "build")
CSC = os.path.join(os.environ.get("WINDIR", r"C:\Windows"), r"Microsoft.NET\Framework64\v4.0.30319\csc.exe")
VERSION = open(os.path.join(ROOT, "VERSION"), encoding="utf-8").read().strip()
READY = ("testing", "released")  # 只有译完的作品才进安装程序


def esc(t):
    return t.replace("\\", "\\\\").replace("\n", "\\n").replace("\t", "\\t")


def tsv(path):
    for line in open(path, encoding="utf-8"):
        line = line.rstrip("\n")
        if line and not line.startswith("#"):
            yield line.split("\t")


def longest_first(pattern):
    """把 (?:杀|杀死) 这样的并列按长度排成“杀死|杀”，否则“杀死巨魔”会先被拆成“杀 + 死巨魔”。"""
    return re.sub(r"\(\?:([^()\[\]?]+)\)", lambda m: "(?:%s)" % "|".join(sorted(m.group(1).split("|"), key=len, reverse=True)), pattern)


def games():
    r = [json.load(open(p, encoding="utf-8")) for p in glob.glob(os.path.join(ROOT, "games", "*.json"))]
    return sorted(r, key=lambda g: g["number"])


def locale_data(g):
    d = os.path.join(LOCALE, g["id"])
    out = [("H", "id", g["id"]), ("H", "title", g["title_zh"]), ("H", "gog_id", g["gog_id"])]
    for i in g["inputs"]:
        out += [("H", i["role"], i["path"]), ("H", i["role"] + "_sha256", i["sha256"])]
    for k in ("word_print", "prep_sites", "centered", "room_global", "name_site", "macro_site", "word_length"):
        v = g["engine"].get(k)
        if v:
            out.append(("H", k, v if isinstance(v, str) else " ".join(v)))
    classifier = {int(r[0]): r[1] for r in tsv(os.path.join(d, "classifiers.tsv"))}
    for e in json.load(open(os.path.join(d, "strings.json"), encoding="utf-8"))["strings"]:
        kind, key = e["id"].split(":")
        if e["target"] is None:
            continue
        if kind == "str":
            out.append(("S", key, esc(e["target"])))
        else:
            out.append(("O", str(int(key)), e["target"], classifier.get(int(key), "")))
    for path in (os.path.join(LOCALE, "parser", "words.tsv"), os.path.join(d, "words.tsv")):
        if os.path.exists(path):  # 单部作品的说法覆盖共用说法
            out += [tuple(r) for r in tsv(path)]
    if os.path.exists(os.path.join(d, "tables.tsv")):
        for key, text in tsv(os.path.join(d, "tables.tsv")):
            out.append(("S", key[1:], esc(text)) if key[0] == "@" else ("M", key, text))
    if os.path.exists(os.path.join(d, "pictures.tsv")):
        for ids, *op in tsv(os.path.join(d, "pictures.tsv")):
            out += [("I", n, *op) for n in ids.split(",")]
    out += [("T", r[0], r[1]) for r in tsv(os.path.join(d, "nouns.tsv"))]
    for path in (os.path.join(d, "commands.tsv"), os.path.join(LOCALE, "parser", "commands.tsv")):
        if os.path.exists(path):  # 单部作品的指令优先于共用指令
            out += [("C", longest_first(r[0]), r[1]) for r in tsv(path)]
    out += [("R", r[0], r[1]) for r in tsv(os.path.join(d, "rewrites.tsv"))]
    return "\n".join("\t".join(r) for r in out) + "\n"


def csc(target, out, sources, *extra):
    cmd = [CSC, "/nologo", "/optimize+", "/warnaserror+", "/codepage:65001", "/platform:anycpu", "/target:" + target, "/out:" + out]
    r = subprocess.run(cmd + list(extra) + sources, capture_output=True)
    if r.returncode:
        sys.exit(r.stdout.decode("mbcs", "replace"))


def icon(source, out):
    """把 icon.txt 里 16 和 32 像素的点阵按整数倍放大，写成 .ico。"""
    colours = {".": (0, 0, 0, 0), "K": (32, 20, 8, 255), "B": (138, 82, 16, 255), "O": (214, 140, 28, 255), "Y": (255, 214, 72, 255), "W": (255, 250, 214, 255), "D": (150, 84, 20, 255)}
    lines = [x for x in open(source, encoding="utf-8").read().split("\n") if not x.startswith("#")]
    arts = [[row + row[::-1] for row in part.split()] for part in "\n".join(lines).split("\n\n")]
    images = []
    for art, zoom in ((arts[0], 1), (arts[1], 1), (arts[0], 3), (arts[1], 2), (arts[1], 4), (arts[1], 8)):
        n = len(art) * zoom
        px = b"".join(bytes((c[2], c[1], c[0], c[3])) for y in range(n - 1, -1, -1) for x in range(n) for c in [colours[art[y // zoom][x // zoom]]])
        images.append((n, struct.pack("<IiiHHIIiiII", 40, n, n * 2, 1, 32, 0, len(px), 0, 0, 0, 0) + px + bytes((n + 31) // 32 * 4 * n)))
    at, table = 6 + 16 * len(images), b""
    for n, data in images:
        table += struct.pack("<BBBBHHII", n % 256, n % 256, 0, 0, 1, 32, len(data), at)
        at += len(data)
    with open(out, "wb") as f:
        f.write(struct.pack("<HHH", 0, 1, len(images)) + table + b"".join(d for _, d in images))


def src(name):
    return sorted(glob.glob(os.path.join(ROOT, "src", name, "*.cs")))


def main():
    os.makedirs(os.path.join(OUT, "data"), exist_ok=True)
    res = ["/resource:%s,help.txt" % os.path.join(LOCALE, "app", "help.txt")]
    for g in games():
        if g["stage"] not in READY:
            continue
        path = os.path.join(OUT, "data", g["id"] + ".txt")
        with open(path, "w", encoding="utf-8", newline="\n") as f:
            f.write(locale_data(g))
        res.append("/resource:%s,data.%s" % (path, g["id"]))
        helps = os.path.join(LOCALE, g["id"], "help.txt")
        if os.path.exists(helps):  # 操作方式不同的作品有自己的玩法说明
            res.append("/resource:%s,help.%s" % (helps, g["id"]))
        print("语言数据", os.path.relpath(path, ROOT))
    if "--data" in sys.argv:
        return
    info = os.path.join(OUT, "AssemblyInfo.cs")
    with open(info, "w", encoding="utf-8") as f:
        f.write('[assembly: System.Reflection.AssemblyTitle("《佐克选集》简体中文汉化补丁")]\n'
                '[assembly: System.Reflection.AssemblyVersion("%s")]\n' % VERSION)
    manifest = "/win32manifest:" + os.path.join(ROOT, "src", "app", "app.manifest")
    cli, app, setup = (os.path.join(OUT, n) for n in ("zork-cli.exe", "ZorkCN.exe", "ZorkCN-Setup.exe"))
    csc("exe", cli, src("engine") + src("cli"))
    if src("app"):
        csc("winexe", app, src("engine") + src("app") + [info], manifest, *res)
    with open(os.path.join(OUT, "games.txt"), "w", encoding="utf-8", newline="\n") as f:
        for g in games():
            if g["stage"] not in READY:
                continue
            i = {x["role"]: x for x in g["inputs"]}
            f.write("\t".join([g["id"], g["title_zh"], g["gog_id"], i["story"]["path"], i["story"]["sha256"],
                               i["launcher"]["path"], i["launcher"]["sha256"]]) + "\n")
    embed = ["/resource:%s,ZorkCN.exe" % app, "/resource:%s,games.txt" % os.path.join(OUT, "games.txt")]
    for g in games():
        manual = os.path.join(LOCALE, g["id"], "manual.pdf")
        if g["stage"] in READY and os.path.exists(manual):
            embed.append("/resource:%s,manual.%s" % (manual, g["id"]))
    ico = os.path.join(OUT, "setup.ico")
    icon(os.path.join(ROOT, "src", "setup", "icon.txt"), ico)
    embed += ["/win32icon:" + ico, "/resource:%s,setup.ico" % ico]
    csc("winexe", setup, src("setup") + [info], "/win32manifest:" + os.path.join(ROOT, "src", "setup", "app.manifest"), *embed)
    # 自动测试用：同样的代码，不要求管理员权限
    csc("exe", os.path.join(OUT, "setup-test.exe"), src("setup") + [info], manifest, *embed)
    for p in (app, setup):
        if os.path.exists(p):
            print(os.path.relpath(p, ROOT), hashlib.sha256(open(p, "rb").read()).hexdigest())


if __name__ == "__main__":
    main()
