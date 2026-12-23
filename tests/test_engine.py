"""解释器、译文和中文指令的自动检查。需要已安装的《Zork I》和 python tools/build.py 的产物。

用法: python tests/test_engine.py
"""
import os
import re
import subprocess
import sys
import tempfile

from run_script import ROOT, STORY, run

sys.path.insert(0, os.path.join(ROOT, "tools"))
from build_manual import commands, read_maps
from rooms import exits
from zmachine import Story

SEED = 16  # 通关脚本能走完的种子
failed = 0


def check(name, ok, detail=""):
    global failed
    failed += not ok
    print("通过" if ok else "失败", name, "" if ok else detail)


def play(lines, seed=3):
    with tempfile.TemporaryDirectory() as d:
        script, out, mem = (os.path.join(d, n) for n in ("s.txt", "o.txt", "m.bin"))
        with open(script, "w", encoding="utf-8") as f:
            f.write("\n".join(lines))
        code = run(script, out, seed, "zh", mem)
        return code, open(out, encoding="utf-8").read(), open(mem, "rb").read() if code == 0 else b""


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    here = os.path.dirname(os.path.abspath(__file__))
    r = subprocess.run([sys.executable, os.path.join(here, "compare_languages.py"), os.path.join(here, "scripts", "zork1-walkthrough.txt"), str(SEED)],
                       capture_output=True, encoding="utf-8", env=dict(os.environ, PYTHONIOENCODING="utf-8"))
    check("中文通关 350 分，状态与英文运行一致", r.returncode == 0 and "350/" in r.stdout, r.stdout + r.stderr)

    code, text, _ = play([l.strip() for l in open(os.path.join(here, "scripts", "zork1-misc.txt"), encoding="utf-8")])
    check("常见回应没有缺少译文", code == 0 and "缺少译文" not in text)
    bad = [l for l in text.splitlines() if re.search(r"[A-Za-z]{4,}", l) and not l.startswith(">") and "Infocom" not in l and "ZORK" not in l]
    check("常见回应没有混入英文", not bad, bad)

    start = ["打开邮箱", "拿传单", "北", "北", "爬树", "拿蛋"]
    _, a, _ = play(start)
    _, b, _ = play(start + ["保存", "下", "南", "放下蛋", "读档"])
    last = lambda t: t.rstrip().splitlines()[-1]
    check("读档回到存档时的位置、得分和步数", last(a) == last(b), last(a) + " | " + last(b))
    _, c, _ = play(start + ["保存", "下", "读档", "物品"])
    check("读档后物品还在", "镶宝石的蛋" in c[c.rindex(">物品"):])
    _, _, m1 = play(start)
    _, d, m2 = play(start + ["下", "南", "撤销", "撤销"])
    check("撤销两步回到原来的状态", last(d) == last(a), last(d))

    helps = open(os.path.join(ROOT, "locales", "zh-CN", "app", "help.txt"), encoding="utf-8").read().split("听不懂某个词")[0]
    lines = [x for l in helps.splitlines() if l.startswith("  ") for x in re.sub("（.*?）", "", l.strip()).split("、") if x not in ("退出", "重新开始")]
    _, text, _ = play(["~" + x for x in lines])
    bad = re.findall(r"^>(.*)\n(我不认识.*|我看不懂.*|要怎么用.*)", text, re.M)
    check("玩法说明里的 %d 条示例都能听懂" % len(lines), not bad, bad)

    text = open(os.path.join(ROOT, "locales", "zh-CN", "zork1", "manual", "manual.md"), encoding="utf-8").read()
    lines = [x for _, x in commands(text) if x]
    _, text, _ = play(["~" + x for x in lines])
    bad = re.findall(r"^>(.*)\n(我不认识.*|我看不懂.*|要怎么用.*)", text, re.M)
    check("说明书里的 %d 条示例都能听懂" % len(lines), not bad, bad)
    _, text, _ = play(["~" + x for x in ("拿提灯，开灯", "巨魔，把斧头给我", "让盗贼往北走", "拿提灯，剑", "活板门")])
    check("逗号和对人物说话的句子换成正确的英文", re.findall(r"\[(.*?)\]", text) == ["take lantern. turn on lantern", "troll, give axe to me", "thief, north", "take lantern and sword", "trap door"] and "“”" not in text, text)

    folder = os.path.join(ROOT, "locales", "zh-CN", "zork1", "manual")
    guide = open(os.path.join(folder, "walkthrough.md"), encoding="utf-8").read()
    lines = [x for _, x in commands(guide[guide.index("{#route}"):guide.index("{#more}")])]
    code, text, _ = play(lines, SEED)
    check("攻略照着输入能得到 350 分并走进石冢", code == 0 and last(text).startswith("== 石冢 350/"), last(text))
    maps, maze = read_maps(os.path.join(folder, "maps.txt"))
    real = exits(Story(open(STORY, "rb").read()))
    bad = [(a, d, b) for m in maps for a, da, _, b, db, _ in m["edges"] for a, d, b in ((a, da, b), (b, db, a)) if d != "-" and real[a].get(d) not in (b, 0)]
    check("攻略地图的 %d 条通道与游戏一致" % sum(len(m["edges"]) for m in maps), not bad, bad)
    bad = [(o, x) for o, (_, x) in maze.items() if set(x) != set(real[o]) or any(real[o][d] not in (t, 0) for d, t in x.items())]
    check("攻略里 %d 个迷宫房间的出口与游戏一致" % len(maze), not bad, bad)
    print("失败 %d 项" % failed)
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
