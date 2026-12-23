"""把 locales/zh-CN/<编号>/manual/manual.md 排版成同目录上一级的 manual.pdf。

用法: python tools/build_manual.py [编号，默认 zork1]
需要 pymupdf 和 Edge、Chrome 或 Chromium，浏览器不在默认位置时写进环境变量 MANUAL_BROWSER。

manual.md 的写法：
  # 标题 {#编号}      新的一章
  > 指令              玩家输入。|| 后面是测试用的同类指令，末尾的 ! 表示不测试
  | 文字              游戏回应
  :: 词条             下面几行是解释
  + 文字              接在列表项后面的段落
  [[编号]]            该章的页码
  !map !toc !note !verbs !table !end
  !maps !maze         攻略里的地图和迷宫表，数据在 maps.txt
  !svg 名称 [宽度]    插入同一文件夹里的图片，宽度写 full 时横跨两栏
  !color #rrggbb      页眉和剧透警告页的颜色
  !use 作品 编号      照搬另一部作品说明书里的这一章，后面的“~ 原文 => 改文”改掉不同的地方

同一文件夹里有 walkthrough.md 时，接在 manual.md 后面。编号为 spoiler 的一章占满一整页。
"""
import glob
import html
import json
import os
import re
import subprocess
import sys
import tempfile

from rooms import names

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
LOCALE = os.path.join(ROOT, "locales", "zh-CN")
FLOW = {"mapping", "keys", "author", "saving", "verbs", "tech", "authors", "more"}  # 接在上一章后面，不另起一页


def commands(text):
    """返回 [(说明书里的指令, 测试用的指令或 None)]。"""
    r = []
    for m in re.finditer(r"^> (.*?)(?: \|\| (.*?))?( !)?$", text, re.M):
        r.append((m.group(1), None if m.group(3) else m.group(2) or m.group(1)))
    return r


def load(game):
    """读出一部作品的说明书和攻略，展开 !use。"""
    folder = os.path.join(LOCALE, game, "manual")
    text = "\n".join(open(p, encoding="utf-8").read() for p in (os.path.join(folder, n) for n in ("manual.md", "walkthrough.md")) if os.path.exists(p))

    def use(m):
        source = open(os.path.join(LOCALE, m.group(1), "manual", "manual.md"), encoding="utf-8").read()
        part = re.search(r"^# [^\n]+ \{#%s\}\n.*?(?=^# |\Z)" % m.group(2), source, re.M | re.S).group(0)
        for old, new in re.findall(r"^~ (.*?) => (.*)$", m.group(3), re.M):
            if part.count(old) != 1:
                sys.exit("%s 的 %s 章里“%s”应当正好出现一次，实际 %d 次" % (m.group(1), m.group(2), old, part.count(old)))
            part = part.replace(old, new)
        return part
    return re.sub(r"^!use (\w+) (\w+)\n((?:~ .*\n)*)", use, text, flags=re.M)


def inline(s, pages):
    s = html.escape(s, quote=False)
    s = re.sub(r"(?<=[。！]\*\*) ", "", s)
    s = re.sub(r"\*\*(.+?)\*\*", r"<strong>\1</strong>", s)
    s = re.sub(r"\*(.+?)\*", r"<em>\1</em>", s)
    s = re.sub(r"`(.+?)`", r"<code>\1</code>", s)
    return re.sub(r"\[\[(\w+)\]\]", lambda m: str(pages.get(m.group(1), 0)), s)


HOME = "https://blog.blfy.cc/"
COMPASS = {"n": (0, -1), "s": (0, 1), "e": (1, 0), "w": (-1, 0), "ne": (1, -1), "nw": (-1, -1), "se": (1, 1), "sw": (-1, 1)}
CHINESE = {"n": "北", "s": "南", "e": "东", "w": "西", "ne": "东北", "nw": "西北", "se": "东南", "sw": "西南", "u": "上", "d": "下", "in": "进", "out": "出"}


def read_maps(path):
    """返回 (地图列表, {迷宫房间: (说明, {方向: 目标})})。地图的 edges 是 [(房间, 方向, 画线的一侧, 房间, 方向, 画线的一侧)]。"""
    maps, maze = [], {}
    for line in open(path, encoding="utf-8"):
        f = line.split()
        if not f or f[0] == "#":
            continue
        if f[0] == "map":
            maps.append({"title": line.split(None, 2)[2].strip(), "nodes": {}, "edges": [], "river": []})
        elif f[0] == "n":
            maps[-1]["nodes"][int(f[1])] = (float(f[2]), float(f[3]), f[4] if len(f) > 4 else None)
        elif f[0] == "e":
            a, b = f[2].split("@"), f[4].split("@")
            maps[-1]["edges"].append((int(f[1]), a[0], a[-1], int(f[3]), b[0], b[-1]))
        elif f[0] == "r":
            maps[-1]["river"].append((int(f[1]), int(f[2])))
        elif f[0] == "m":
            maze[int(f[1])] = ("" if f[2] == "-" else f[2], {d: int(o) for d, o in (x.split(">") for x in f[3:])})
    return maps, maze


def draw(m, zh):
    """把一张地图画成 SVG。"""
    sx, sy, w, h = 100, 56, 84, 30
    xs, ys = [n[0] for n in m["nodes"].values()], [n[1] for n in m["nodes"].values()]
    left, top = min(xs) * sx - w / 2 - 6, min(ys) * sy - h / 2 - 6
    width, height = (max(xs) - min(xs)) * sx + w + 12, (max(ys) - min(ys)) * sy + h + 12
    at = lambda room, side: (m["nodes"][room][0] * sx + COMPASS[side][0] * w / 2, m["nodes"][room][1] * sy + COMPASS[side][1] * h / 2)
    out = []
    for a, da, sa, b, db, sb in m["edges"]:
        (x1, y1), (x2, y2) = at(a, sa), at(b, sb)
        out.append('<path d="M%g %gL%g %g"%s/>' % (x1, y1, x2, y2, ' marker-end="url(#to)"' if db == "-" else ""))
        size = max(1, ((x2 - x1) ** 2 + (y2 - y1) ** 2) ** .5)
        ux, uy = (x2 - x1) / size, (y2 - y1) / size
        step = min(12, size * .27)
        for d, side, x, y, sign in ((da, sa, x1, y1, 1), (db, sb, x2, y2, -1)):
            if d not in ("-", side):  # 画线的一侧不是真正的方向时写出方向
                out.append('<text class="ud" x="%g" y="%g">%s</text>' % (x + ux * step * sign + uy * 10, y + uy * step * sign - ux * 10 + 4, CHINESE[d]))
    for a, b in m["river"]:
        (x1, y1), (x2, y2) = at(a, "s"), at(b, "n")
        out.append('<path class="river" d="M%g %gL%g %g" marker-end="url(#to)"/>' % (x1, y1, x2, y2))
    for room, (x, y, label) in m["nodes"].items():
        label = label or zh[room]
        out.append('<rect x="%g" y="%g" width="%g" height="%g"/>' % (x * sx - w / 2, y * sy - h / 2, w, h))
        out.append('<text x="%g" y="%g"%s>%s</text>' % (x * sx, y * sy + 4.5, ' textLength="%g" lengthAdjust="spacingAndGlyphs"' % (w - 6) if len(label) > 6 else "", label))
    return ('<div class="bigmap"><h2>%s</h2><svg viewBox="%g %g %g %g" style="width:%gin"><defs><marker id="to" viewBox="0 0 8 8" refX="8" refY="4" markerUnits="userSpaceOnUse" markerWidth="10" markerHeight="10" orient="auto">'
            '<path class="head" d="M0 0L8 4L0 8Z"/></marker></defs>%s</svg></div>') % (m["title"], left, top, width, height, min(6.25, width / 100), "".join(out))


def maze_table(maze, zh):
    number = {room: i + 1 for i, room in enumerate(maze)}
    rows = []
    for room, (note, exits) in maze.items():
        cells = ["%s<i>%s%s</i>" % (CHINESE[d], number.get(to) or zh[to], "" if to not in maze or room in maze[to][1].values() else "*") for d, to in exits.items()]
        rows.append('<tr><th>%d</th><td>%s%s</td></tr>' % (number[room], "<em>%s</em>" % note if note else "", " ".join(cells)))
    return '<table class="maze">%s</table>' % "".join(rows)


def body(text, folder, pages):
    heads = re.findall(r"^# (.+?) \{#(\w+)\}$", text, re.M)
    out, state = [], None
    maps, maze = read_maps(os.path.join(folder, "maps.txt")) if os.path.exists(os.path.join(folder, "maps.txt")) else ([], {})
    zh = names(os.path.join(os.path.dirname(folder), "strings.json"))
    # 游戏实录的地图各部共用，放在第一部里
    svg = lambda n: open(next(p for p in (os.path.join(folder, n), os.path.join(LOCALE, "zork1", "manual", n)) if os.path.exists(p)), encoding="utf-8").read()

    def to(new):
        nonlocal state
        if new != state:
            out.append({"play": "</div>", "ol": "</ol>", "ul": "</ul>", "dl": "</dd></dl>", "note": "</div>", "verbs": "</div>", "table": "</table>"}.get(state, ""))
            out.append({"play": '<div class="play">', "ol": "<ol>", "ul": "<ul>", "dl": "<dl>", "note": '<div class="note">', "verbs": '<div class="verbs">', "table": "<table>"}.get(new, ""))
            state = new

    number, first = 0, True
    for line in text.splitlines():
        t = lambda s: inline(s, pages)
        m = re.match(r"# (.+?) \{#(\w+)\}$", line)
        if m:
            to(None)
            out.append(("" if first else "</section>") + '<section id="%s"%s><h1>%s</h1>' % (m.group(2), ' class="spoiler"' if m.group(2) == "spoiler" else ' class="flow"' if m.group(2) in FLOW else "", t(m.group(1))))
            first, number = False, 0
        elif line == "!end":
            to(None)
        elif state == "verbs":
            out += ["<span>%s</span>" % w for w in line.split()]
        elif line == "!table":
            to("table")
        elif state == "table":
            tag = "th" if out[-1] == "<table>" else "td"
            out.append("<tr>%s</tr>" % "".join("<%s%s>%s</%s>" % (tag, ' class="short"' if len(c) < 5 else "", t(c), tag) for c in line.split(" | ")))
        elif line == "!maps":
            to(None)
            out += [draw(m, zh) for m in maps]
        elif line == "!maze":
            to(None)
            out.append(maze_table(maze, zh))
        elif line.startswith("!note"):
            to("note")
            out.append("<strong>%s</strong>" % t(line[6:]))
        elif line == "!verbs":
            to("verbs")
        elif state == "note":
            out.append("<p>%s</p>" % t(line))
        elif line == "!map":
            to(None)
            out.append('<div class="map">%s</div>' % svg("map.svg"))
        elif line.startswith("!svg "):
            to(None)
            name, width = (line.split() + ["100%"])[1:3]
            out.append('<div class="picture%s" style="width:%s">%s</div>' % (" full" if width == "full" else "", "100%" if width == "full" else width, svg(name + ".svg")))
        elif line.startswith("!color "):
            pass
        elif line == "!toc":
            to(None)
            out.append('<div class="toc"><h2>目录</h2>%s</div>' % "".join('<a href="#%s">%s<i>%s</i></a>' % (i, h, pages.get(i, 0)) for h, i in heads[1:]))
        elif line.startswith("## "):
            to(None)
            out.append("<h2>%s</h2>" % t(line[3:]))
        elif line.startswith("> "):
            to("play")
            out.append("<b>&gt; %s</b>" % t(commands(line)[0][0]))
        elif line.startswith("|"):
            to("play")
            out.append("<span>%s</span>" % re.sub(r"(?<!\*)\*\*([^*]+)\*\*(?!\*)", r"<strong>\1</strong>", re.sub(r"\[\[(\w+)\]\]", lambda m: str(pages.get(m.group(1), 0)), html.escape(line[2:], quote=False))))
        elif line.startswith(":: "):
            if state == "dl":
                out.append("</dd>")
            to("dl")
            out.append("<dt>%s</dt><dd>" % t(line[3:]))
        elif re.match(r"\d+\. ", line):
            to("ol")
            number += 1
            out[-1] = out[-1].replace("<ol>", '<ol start="%d">' % number)
            out.append("<li>%s</li>" % t(line.split(". ", 1)[1]))
        elif line.startswith("- "):
            to("ul")
            out.append("<li>%s</li>" % t(line[2:]))
        elif line.startswith("+ "):
            to(None)
            out.append("<p>%s</p>" % t(line[2:]))
        elif not line:
            if state == "play":
                to(None)
        elif state == "dl":
            out.append(t(line))
        else:
            to(None)
            out.append("<p>%s</p>" % t(line))
    to(None)
    credit = '<p class="credit">翻译 &amp; 制作：<a href="%s">伯翎飞云</a></p>' % HOME
    page = '<div class="cover">%s%s</div>' % (svg("cover.svg"), credit) + "\n".join(out) + "</section>"
    # 短的对话框不拆到两栏
    return re.sub(r'<div class="play">(.*?)</div>', lambda m: m.group(0).replace('"play"', '"play short"') if m.group(1).count("\n") < 8 else m.group(0), page, flags=re.S)


def browser():
    found = [os.environ.get("MANUAL_BROWSER", "")]
    for base in (os.environ.get("ProgramFiles(x86)", ""), os.environ.get("ProgramFiles", ""), os.environ.get("LOCALAPPDATA", "")):
        for p in (r"Microsoft\Edge\Application\msedge.exe", r"Google\Chrome\Application\chrome.exe",
                  r"ms-playwright\chromium*\chrome-*\chrome*.exe", r"Microsoft\EdgeCore\*\msedge.exe"):
            found += sorted(glob.glob(os.path.join(base, p)), reverse=True)
    for p in found:
        if os.path.isfile(p):
            return p
    sys.exit("找不到 Edge 或 Chrome，请设置环境变量 MANUAL_BROWSER")


def render(page, pdf):
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as d:
        src = os.path.join(d, "manual.html")
        with open(src, "w", encoding="utf-8") as f:
            f.write(page)
        subprocess.run([browser(), "--headless", "--disable-gpu", "--no-first-run", "--user-data-dir=" + os.path.join(d, "profile"),
                        "--no-pdf-header-footer", "--generate-pdf-document-outline", "--print-to-pdf=" + pdf, "file:///" + src.replace("\\", "/")],
                       check=True, capture_output=True, timeout=90)


def main():
    import pymupdf
    sys.stdout.reconfigure(encoding="utf-8")
    game = sys.argv[1] if len(sys.argv) > 1 else "zork1"
    folder = os.path.join(LOCALE, game, "manual")
    pdf = os.path.join(LOCALE, game, "manual.pdf")
    text = load(game)
    title = json.load(open(os.path.join(ROOT, "games", game + ".json"), encoding="utf-8"))["title_zh"]
    css = open(os.path.join(LOCALE, "app", "manual.css"), encoding="utf-8").read()
    color = re.search(r"^!color (#\w+)$", text, re.M)
    if color:
        css = css.replace("#ffdb00", color.group(1))
    pages = {}
    for _ in range(3):  # 页码要排版后才知道，排到不再变化为止
        page = '<!DOCTYPE html><html lang="zh-CN"><meta charset="utf-8"><title>%s 说明书</title><style>%s</style>%s</html>' % (title, css, body(text, folder, pages))
        render(page, pdf)
        with pymupdf.open(pdf) as d:
            new = {k: v["page"] + 1 for k, v in d.resolve_names().items()}
            count = len(d)
            credited = any(k.get("uri") == HOME for k in d[0].get_links())
        if new == pages:
            break
        pages = new
    else:
        sys.exit("页码没有稳定下来")
    if not credited:
        sys.exit("第一页没有作者链接")
    print(os.path.relpath(pdf, ROOT), count, "页", os.path.getsize(pdf) // 1024, "KB", pages)


if __name__ == "__main__":
    main()
