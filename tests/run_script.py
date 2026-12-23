"""用不同的随机种子运行通关脚本，找到能走完的种子。

用法: python tests/run_script.py <脚本> [起始种子] [个数]
环境变量 ZORK_STORY 可以指定 story 文件的位置。
"""
import os
import subprocess
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
STORY = os.environ.get("ZORK_STORY", r"C:\Program Files\GOG Galaxy\Games\Zork\DATA\ZORK1.DAT")
CLI = os.path.join(ROOT, "build", "zork-cli.exe")
DATA = os.path.join(ROOT, "build", "data", "zork1.txt")


def run(script, out, seed, lang="zh", memory=None):
    cmd = [CLI, STORY, DATA, script, out, str(seed), lang] + ([memory] if memory else [])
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
