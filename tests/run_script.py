"""用不同的随机种子运行通关脚本，找到能走完的种子。

用法: python tests/run_script.py <脚本> [起始种子] [个数]
脚本文件名以作品编号开头，例如 zork2-walkthrough.txt。
环境变量 ZORK_GAMES 可以指定各部游戏所在的上级文件夹。
"""
import json
import os
import subprocess
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
GAMES = os.environ.get("ZORK_GAMES", r"C:\Program Files\GOG Galaxy\Games")
FOLDERS = {"zork1": "Zork", "zork2": "Zork 2", "zork3": "Zork 3", "zorkzero": "Zork Zero", "beyondzork": "Beyond Zork"}
CLI = os.path.join(ROOT, "build", "zork-cli.exe")


def story(game):
    """游戏安装文件夹里 story 文件的位置。"""
    facts = json.load(open(os.path.join(ROOT, "games", game + ".json"), encoding="utf-8"))
    return os.path.join(GAMES, FOLDERS[game], *next(i["path"] for i in facts["inputs"] if i["role"] == "story").split("/"))


def game_of(script):
    return os.path.basename(script).split("-")[0].split(".")[0]


def run(script, out, seed, lang="zh", memory=None, game=None):
    game = game or game_of(script)
    cmd = [CLI, story(game), os.path.join(ROOT, "build", "data", game + ".txt"), script, out, str(seed), lang] + ([memory] if memory else [])
    return subprocess.run(cmd).returncode


def attempt(script, seed):
    fd, out = tempfile.mkstemp(suffix=".txt")
    os.close(fd)
    try:
        code = run(script, out, seed)
        return seed, code, open(out, encoding="utf-8").read()
    finally:
        os.remove(out)


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    start = int(sys.argv[2]) if len(sys.argv) > 2 else 1
    count = int(sys.argv[3]) if len(sys.argv) > 3 else 60
    with ThreadPoolExecutor(4) as pool:
        for seed, code, text in pool.map(lambda s: attempt(sys.argv[1], s), range(start, start + count)):
            tail = [x for x in text.splitlines() if x.startswith(("!!", "== "))]
            print(seed, "走完" if code == 0 else "中断", " ".join(tail)[-150:])


if __name__ == "__main__":
    main()
