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
  !map !toc !note !verbs !end
"""
import glob
import html
import os
import re
import subprocess
import sys
import tempfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
LOCALE = os.path.join(ROOT, "locales", "zh-CN")
FLOW = {"verbs", "tech", "authors"}  # 接在上一章后面，不另起一页


def commands(text):
    """返回 [(说明书里的指令, 测试用的指令或 None)]。"""
    r = []
    for m in re.finditer(r"^> (.*?)(?: \|\| (.*?))?( !)?$", text, re.M):
        r.append((m.group(1), None if m.group(3) else m.group(2) or m.group(1)))
    return r


def inline(s, pages):
    s = html.escape(s, quote=False)
    s = re.sub(r"(?<=[。！]\*\*) ", "", s)
    s = re.sub(r"\*\*(.+?)\*\*", r"<strong>\1</strong>", s)
    s = re.sub(r"\*(.+?)\*", r"<em>\1</em>", s)
    s = re.sub(r"`(.+?)`", r"<code>\1</code>", s)
    return re.sub(r"\[\[(\w+)\]\]", lambda m: str(pages.get(m.group(1), 0)), s)


def body(text, folder, pages):
    heads = re.findall(r"^# (.+?) \{#(\w+)\}$", text, re.M)
    out, state = [], None
    svg = lambda n: open(os.path.join(folder, n), encoding="utf-8").read()

    def to(new):
        nonlocal state
        if new != state:
            out.append({"play": "</div>", "ol": "</ol>", "ul": "</ul>", "dl": "</dd></dl>", "note": "</div>", "verbs": "</div>"}.get(state, ""))
            out.append({"play": '<div class="play">', "ol": "<ol>", "ul": "<ul>", "dl": "<dl>", "note": '<div class="note">', "verbs": '<div class="verbs">'}.get(new, ""))
            state = new

    number, first = 0, True
    for line in text.splitlines():
        t = lambda s: inline(s, pages)
        m = re.match(r"# (.+?) \{#(\w+)\}$", line)
        if m:
            to(None)
            out.append(("" if first else "</section>") + '<section id="%s"%s><h1>%s</h1>' % (m.group(2), ' class="flow"' if m.group(2) in FLOW else "", t(m.group(1))))
            first, number = False, 0
        elif line == "!end":
            to(None)
        elif state == "verbs":
            out += ["<span>%s</span>" % w for w in line.split()]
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
            out.append("<span>%s</span>" % html.escape(line[2:], quote=False))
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
    page = '<div class="cover">%s</div>' % svg("cover.svg") + "\n".join(out) + "</section>"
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
    text = open(os.path.join(folder, "manual.md"), encoding="utf-8").read()
    css = open(os.path.join(LOCALE, "app", "manual.css"), encoding="utf-8").read()
    pages = {}
    for _ in range(3):  # 页码要排版后才知道，排到不再变化为止
        page = '<!DOCTYPE html><html lang="zh-CN"><meta charset="utf-8"><title>佐克：地下大帝国 说明书</title><style>%s</style>%s</html>' % (css, body(text, folder, pages))
        render(page, pdf)
        with pymupdf.open(pdf) as d:
            new = {k: v["page"] + 1 for k, v in d.resolve_names().items()}
            count = len(d)
        if new == pages:
            break
        pages = new
    else:
        sys.exit("页码没有稳定下来")
    print(os.path.relpath(pdf, ROOT), count, "页", os.path.getsize(pdf) // 1024, "KB", pages)


if __name__ == "__main__":
    main()
