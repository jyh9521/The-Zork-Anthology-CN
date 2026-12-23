"""在临时副本里检查安装、重复安装、更新、修复、冲突和卸载。不会改动真正的游戏目录。

用法: python tests/test_installer.py [游戏目录]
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
GAME = sys.argv[1] if len(sys.argv) > 1 else r"C:\Program Files\GOG Galaxy\Games\Zork"
FILES = [i["path"] for i in json.load(open(os.path.join(ROOT, "games", "zork1.json"), encoding="utf-8"))["inputs"]]
failed = 0


def source(f):
    """游戏已经装了中文版时，原版启动程序在备份文件夹里。"""
    saved = os.path.join(GAME, "zh-CN-backup", os.path.basename(f))
    return saved if os.path.exists(saved) else os.path.join(GAME, f)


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


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    base = tempfile.mkdtemp(prefix="zork-setup-")
    try:
        d = os.path.join(base, "佐克 1")
        for f in FILES:
            os.makedirs(os.path.dirname(os.path.join(d, f)), exist_ok=True)
            shutil.copy(source(f), os.path.join(d, f))
        launcher, app = os.path.join(d, "DOSBOX", "DOSBox.exe"), os.path.join(d, "ZorkCN.exe")
        backup, record = os.path.join(d, "zh-CN-backup", "DOSBox.exe"), os.path.join(d, "zh-CN-backup", "install.txt")
        original = tree(d)
        check("原版状态", run("state", d) == 20)
        check("未安装时拒绝卸载", run("uninstall", d) == 1 and tree(d) == original)
        check("安装", run("install", d) == 0 and run("state", d) == 21)
        installed = tree(d)
        check("安装内容", set(installed) - set(original) == {"ZorkCN.exe", "manual-zh-CN.pdf", os.path.join("zh-CN-backup", "DOSBox.exe"), os.path.join("zh-CN-backup", "install.txt")}
              and installed["ZorkCN.exe"] == installed[os.path.join("DOSBOX", "DOSBox.exe")] and installed[os.path.join("DATA", "ZORK1.DAT")] == original[os.path.join("DATA", "ZORK1.DAT")])
        manual = os.path.join(d, "manual-zh-CN.pdf")
        pdf = os.path.join(ROOT, "locales", "zh-CN", "zork1", "manual.pdf")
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
        shutil.copy(source("DOSBOX/DOSBox.exe"), backup)
        check("卸载后与原版一致", run("uninstall", d) == 0 and tree(d) == original and not os.path.exists(os.path.dirname(record)))

        append(launcher)
        changed = tree(d)
        check("启动程序不是原版时拒绝安装", run("install", d) == 1 and tree(d) == changed)
        shutil.copy(source("DOSBOX/DOSBox.exe"), launcher)
        with open(app, "wb") as f:
            f.write(b"other")
        changed = tree(d)
        check("有同名未知文件时拒绝安装", run("install", d) == 1 and tree(d) == changed)
        os.remove(app)
        append(os.path.join(d, "DATA", "ZORK1.DAT"))
        changed = tree(d)
        check("游戏文件不支持时拒绝安装", run("install", d) == 1 and tree(d) == changed)
    finally:
        shutil.rmtree(base)
    print("失败 %d 项" % failed)
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
