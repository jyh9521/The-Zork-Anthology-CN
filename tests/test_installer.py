"""在临时副本里检查五部作品的安装、重复安装、更新、修复、冲突和卸载，以及安装窗口。不会改动真正的游戏目录。

用法: python tests/test_installer.py [作品编号…]
游戏不在默认位置时，把上级文件夹写进环境变量 ZORK_GAMES。
"""
import hashlib
import json
import os
import shutil
import subprocess
import sys
import tempfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SETUP = os.path.join(ROOT, "build", "setup-test.exe")
GAMES = os.environ.get("ZORK_GAMES", r"C:\Program Files\GOG Galaxy\Games")
FOLDERS = {"zork1": "Zork", "zork2": "Zork 2", "zork3": "Zork 3", "zorkzero": "Zork Zero", "beyondzork": "Beyond Zork"}
failed = 0


def source(game, f):
    """游戏已经装了中文版时，原版启动程序在备份文件夹里。"""
    d = os.path.join(GAMES, FOLDERS[game])
    saved = os.path.join(d, "zh-CN-backup", os.path.basename(f))
    return saved if os.path.exists(saved) else os.path.join(d, f)


def copy(game, d):
    """只复制识别游戏要用的文件，返回 story 文件的位置。"""
    inputs = json.load(open(os.path.join(ROOT, "games", game + ".json"), encoding="utf-8"))["inputs"]
    for i in inputs:
        os.makedirs(os.path.dirname(os.path.join(d, i["path"])), exist_ok=True)
        shutil.copy(source(game, i["path"]), os.path.join(d, i["path"]))
    return next(os.path.normpath(i["path"]) for i in inputs if i["role"] == "story")


def tree(d):
    return {os.path.relpath(os.path.join(p, f), d): hashlib.sha256(open(os.path.join(p, f), "rb").read()).hexdigest()
            for p, _, fs in os.walk(d) for f in fs}


def run(action, d):
    return subprocess.run([SETUP, "--" + action, d], capture_output=True).returncode


def check(name, ok):
    global failed
    failed += not ok
    print("通过" if ok else "失败", name)


def append(path):
    with open(path, "ab") as f:
        f.write(b"x")


def one(game):
    print("——", game)
    base = tempfile.mkdtemp(prefix="zork-setup-")
    try:
        d = os.path.join(base, "佐克 1")
        data = copy(game, d)
        launcher, app = os.path.join(d, "DOSBOX", "DOSBox.exe"), os.path.join(d, "ZorkCN.exe")
        backup, record = os.path.join(d, "zh-CN-backup", "DOSBox.exe"), os.path.join(d, "zh-CN-backup", "install.txt")
        original = tree(d)
        check("原版状态", run("state", d) == 20)
        check("未安装时拒绝卸载", run("uninstall", d) == 1 and tree(d) == original)
        check("安装", run("install", d) == 0 and run("state", d) == 21)
        installed = tree(d)
        check("安装内容", set(installed) - set(original) == {"ZorkCN.exe", "manual-zh-CN.pdf", os.path.join("zh-CN-backup", "DOSBox.exe"), os.path.join("zh-CN-backup", "install.txt")}
              and installed["ZorkCN.exe"] == installed[os.path.join("DOSBOX", "DOSBox.exe")] and installed[data] == original[data])
        manual = os.path.join(d, "manual-zh-CN.pdf")
        pdf = os.path.join(ROOT, "locales", "zh-CN", game, "manual.pdf")
        check("说明书内容", installed["manual-zh-CN.pdf"] == hashlib.sha256(open(pdf, "rb").read()).hexdigest())
        check("重复安装不改动", run("install", d) == 10 and tree(d) == installed)

        shutil.copy(backup, launcher)
        check("游戏被修复后可以重装", run("state", d) == 23 and run("install", d) == 0 and tree(d) == installed)

        old = "0" * 64
        text = open(record, encoding="utf-8").read()
        os.remove(manual)
        with open(record, "w", encoding="utf-8", newline="\n") as f:
            f.write(text.split("manual=")[0])
        check("从没有说明书的 0.9.0 更新", run("state", d) == 22 and run("install", d) == 0 and tree(d) == installed)
        os.remove(manual)
        check("说明书丢失后可以重装", run("state", d) == 22 and run("install", d) == 0 and tree(d) == installed)
        with open(manual, "rb"):
            check("说明书被打开时拒绝卸载", run("uninstall", d) == 1 and tree(d) == installed)
        append(manual)
        noted = tree(d)
        check("加了批注的说明书不影响安装状态", run("state", d) == 21 and run("install", d) == 10 and tree(d) == noted)
        check("卸载时留下加了批注的说明书", run("uninstall", d) == 0 and tree(d) == dict(original, **{"manual-zh-CN.pdf": noted["manual-zh-CN.pdf"]}))
        left = tree(d)
        check("有同名未知说明书时拒绝安装", run("install", d) == 1 and tree(d) == left)
        os.remove(manual)
        check("移走后可以安装", run("install", d) == 0 and tree(d) == installed)
        append(launcher)
        append(app)
        check("安装后被改动时拒绝卸载", run("uninstall", d) == 1)
        new = hashlib.sha256(open(launcher, "rb").read()).hexdigest()
        with open(record, "w", encoding="utf-8", newline="\n") as f:
            f.write(text.replace("payload=" + installed["ZorkCN.exe"], "payload=" + new))
        check("从旧版本更新", run("state", d) == 22 and run("install", d) == 0 and tree(d) == installed)

        for name, step in (("只写了记录", (0, 0)), ("换了一个文件", (1, 0))):
            with open(record, "w", encoding="utf-8", newline="\n") as f:
                f.write(text.replace("state=installed", "state=installing").replace("previous=", "previous=" + old))
            if not step[0]:
                os.remove(app)
            shutil.copy(backup, launcher)
            check("中断后继续：" + name, run("state", d) == 23 and run("install", d) == 0 and tree(d) == installed)

        os.remove(record)
        check("安装记录丢失后可以修复", run("state", d) == 23 and run("install", d) == 0 and tree(d) == installed)

        with open(launcher, "rb"):
            check("启动程序被占用时拒绝", run("uninstall", d) == 1 and tree(d) == installed)
        append(backup)
        broken = tree(d)
        check("备份损坏时拒绝卸载", run("uninstall", d) == 1 and tree(d) == broken)
        shutil.copy(source(game, "DOSBOX/DOSBox.exe"), backup)
        check("卸载后与原版一致", run("uninstall", d) == 0 and tree(d) == original and not os.path.exists(os.path.dirname(record)))

        append(launcher)
        changed = tree(d)
        check("启动程序不是原版时拒绝安装", run("install", d) == 1 and tree(d) == changed)
        shutil.copy(source(game, "DOSBOX/DOSBox.exe"), launcher)
        with open(app, "wb") as f:
            f.write(b"other")
        changed = tree(d)
        check("有同名未知文件时拒绝安装", run("install", d) == 1 and tree(d) == changed)
        os.remove(app)
        append(os.path.join(d, data))
        changed = tree(d)
        check("游戏文件不支持时拒绝安装", run("install", d) == 1 and tree(d) == changed)
    finally:
        shutil.rmtree(base)


WINDOW = r"""
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$asm = [Reflection.Assembly]::LoadFrom($env:SETUP)
$t = $asm.GetType('ZorkCN.Setup.SetupForm'); $any = [Reflection.BindingFlags]'Instance,Public,NonPublic'
$f = $t.GetConstructor($any, $null, [type[]]@([bool]), $null).Invoke(@($false))
$rows = $t.GetField('Rows', $any).GetValue($f)
function State { ($rows | ForEach-Object { $_.Status }) -join '|' }
function Call($name, $arg) { [void]$t.GetMethod($name, $any).Invoke($f, @(, $arg)) }
[Console]::OutputEncoding = [Text.Encoding]::UTF8
State
Call AddFolder $env:GAMES_COPY; State
Call Install $rows.ToArray(); State
Call Remove $rows[1]; State
"""


def window(games):
    """不显示窗口，直接调用窗口里的操作：一次选中上级文件夹、全部安装、单独卸载一部。"""
    print("—— 安装窗口")
    base = tempfile.mkdtemp(prefix="zork-setup-")
    try:
        for g in games:
            copy(g, os.path.join(base, FOLDERS[g]))
        before = tree(base)
        r = subprocess.run(["powershell", "-NoProfile", "-Command", WINDOW], capture_output=True, env=dict(os.environ, SETUP=SETUP, GAMES_COPY=base))
        lines = r.stdout.decode("utf-8", "replace").split("\n")
        lines = [x.strip().split("|") for x in lines if x.strip()]
        version = open(os.path.join(ROOT, "VERSION"), encoding="utf-8").read().strip()
        done = "已安装 " + version
        check("没有找到游戏时五部都不能安装", lines[:1] == [["没有找到"] * 5])
        check("选中上级文件夹能找到全部五部", lines[1:2] == [["可以安装"] * 5])
        check("安装全部", lines[2:3] == [[done] * 5])
        check("只卸载其中一部", lines[3:4] == [[done, "可以安装", done, done, done]])
        for g in games:
            run("uninstall", os.path.join(base, FOLDERS[g]))
        check("全部卸载后与原版一致", tree(base) == before)
        if r.returncode:
            print(r.stderr.decode("mbcs", "replace"))
    finally:
        shutil.rmtree(base)


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    listed = [x.split("\t")[0] for x in open(os.path.join(ROOT, "build", "games.txt"), encoding="utf-8")]
    stages = {g: json.load(open(os.path.join(ROOT, "games", g + ".json"), encoding="utf-8"))["stage"] for g in FOLDERS}
    check("安装程序只包含译完的作品", listed == [g for g in FOLDERS if stages[g] in ("testing", "released")])
    for g in sys.argv[1:] or listed:
        one(g)
    if not sys.argv[1:]:
        window(listed)
    print("失败 %d 项" % failed)
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
