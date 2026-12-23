"""解释器、译文和中文指令的自动检查。需要已安装的游戏和 python tools/build.py 的产物。

用法: python tests/test_engine.py [编号 ...]
"""
import os
import re
import subprocess
import sys
import tempfile

from concurrent.futures import ThreadPoolExecutor

from run_script import ROOT, run, story

sys.path.insert(0, os.path.join(ROOT, "tools"))
from build_manual import commands, read_maps
from rooms import exits
from zmachine import Story

HERE = os.path.dirname(os.path.abspath(__file__))
# 编号 → 通关脚本能走完的种子、通关时的满分、输出里能证明通关的文字
GAMES = {"zork1": (16, 350, "\n== 石冢 350/"), "zork2": (7, 400, "\n== 楼梯平台 400/"), "zork3": (7, 7, "\n== 佐克宝库 7/"),
         "zorkzero": (1, 1000, "\n== 房子西面 1000/"), "beyondzork": (1, 0, "托着它的是闪闪发光的魔法平面")}
# 攻略与通关脚本的步数不同，随机的事也不同，走得完的种子要另选
GUIDE_SEEDS = {"zork2": 108, "zork3": 15}
failed = 0


def check(name, ok, detail=""):
    global failed
    failed += not ok
    print("通过" if ok else "失败", name, "" if ok else detail)


def play(lines, seed=3, game="zork1"):
    with tempfile.TemporaryDirectory() as d:
        script, out, mem = (os.path.join(d, n) for n in ("s.txt", "o.txt", "m.bin"))
        with open(script, "w", encoding="utf-8") as f:
            f.write("\n".join(lines))
        code = run(script, out, seed, "zh", mem, game)
        return code, open(out, encoding="utf-8").read(), open(mem, "rb").read() if code == 0 else b""


def compare(game):
    return subprocess.run([sys.executable, os.path.join(HERE, "compare_languages.py"), os.path.join(HERE, "scripts", game + "-walkthrough.txt"), str(GAMES[game][0])],
                          capture_output=True, encoding="utf-8", env=dict(os.environ, PYTHONIOENCODING="utf-8"))


def prelude(game):
    """《超越佐克》要先建立角色，《佐克零》要先走完序章，才能输入普通指令。"""
    last = {"beyondzork": "否", "zorkzero": "@key 13 13"}
    if game not in last:
        return []
    lines = open(os.path.join(HERE, "scripts", game + "-walkthrough.txt"), encoding="utf-8").read().splitlines()
    return lines[:lines.index(last[game]) + 2]


def misc(game):
    return play([l.strip() for l in open(os.path.join(HERE, "scripts", game + "-misc.txt"), encoding="utf-8")], game=game)


def misunderstood(lines, game):
    """逐句输入，返回听不懂的句子。"""
    _, text, _ = play(prelude(game) + ["~" + x for x in lines], game=game)
    return re.findall(r"^>(.*)\n(我不认识.*|我看不懂.*|要怎么用.*|\[.*(?:不认识这个词|看不懂|请换个说法).*)", text, re.M)


def manual(game):
    """说明书和攻略里的每条指令、地图都与游戏一致。"""
    seed, full, ending = GAMES[game]
    folder = os.path.join(ROOT, "locales", "zh-CN", game, "manual")
    if not os.path.exists(os.path.join(folder, "walkthrough.md")):
        return check(game + " 说明书", False, "还没有编写")
    text = open(os.path.join(folder, "manual.md"), encoding="utf-8").read()
    lines = [x for _, x in commands(text) if x]
    if lines:  # 《佐克II》《佐克III》的示例沿用第一部，由第一部测试
        bad = misunderstood(lines, game)
        check("%s 说明书里的 %d 条示例都能听懂" % (game, len(lines)), not bad, bad)
    guide = open(os.path.join(folder, "walkthrough.md"), encoding="utf-8").read()
    lines = [x for _, a in commands(guide[guide.index("{#route}"):guide.index("{#more}")]) for x in a.split("。")]
    path = os.path.join(HERE, "scripts", game + "-walkthrough.txt")
    script = [x.strip().lstrip("~") for x in open(path, encoding="utf-8")] if os.path.exists(path) else []
    script = [x.split(None, 1)[1].split("|")[0] if x.startswith("@repeat") else x for x in script if x and not re.match("#|@(?!repeat)", x)]
    if game == "beyondzork":  # 每局的地形和物品不同，攻略不能照着输入，只检查每句话都在通关脚本里
        bad = [x for x in lines if x not in script]
        return check("%s 攻略里的 %d 句指令都在通关脚本里" % (game, len(lines)), not bad, bad)
    if game == "zorkzero":  # 图形谜题要按键，攻略只能和拿满分的通关脚本逐句对照，脚本里多看几眼的地方可以省略
        steps = [m.group(1) for x in lines for m in [re.match(r"(.*?)(?: ×(\d+))?$", x)] for _ in range(int(m.group(2) or 1))]
        optional = {"看", "读漫画报", "唱摇篮曲", "摘下小丑鼻子"}
        i, bad = 0, None
        for n, x in enumerate(steps):
            while i < len(script) and script[i] != x and script[i] in optional:
                i += 1
            if i >= len(script) or script[i] != x:
                bad = steps[max(0, n - 5):n + 1], script[max(0, i - 5):i + 1]
                break
            i += 1
        check("%s 攻略里的 %d 步与拿满分的通关脚本一致" % (game, len(steps)), bad is None and i == len(script), bad or script[i:])
    else:
        lines = [x for _, x in commands(guide[guide.index("{#route}"):guide.index("{#more}")])]
        code, text, _ = play(lines, GUIDE_SEEDS.get(game, seed), game)
        end = text.rstrip().splitlines()[-1]
        check("%s 攻略照着输入能通关并得到 %d 分" % (game, full), code == 0 and ending in text, end)
    maps, maze = read_maps(os.path.join(folder, "maps.txt"))
    real = exits(Story(open(story(game), "rb").read()))
    bad = [(a, d, b) for m in maps for a, da, _, b, db, _ in m["edges"] for a, d, b in ((a, da, b), (b, db, a)) if d != "-" and real[a].get(d) not in (b, 0)]
    check("%s 攻略地图的 %d 条通道与游戏一致" % (game, sum(len(m["edges"]) for m in maps)), not bad, bad)
    if maze:
        bad = [(o, x) for o, (_, x) in maze.items() if set(x) != set(real[o]) or any(real[o][d] not in (t, 0) for d, t in x.items())]
        check("%s 攻略里 %d 个迷宫房间的出口与游戏一致" % (game, len(maze)), not bad, bad)


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    games = sys.argv[1:] or list(GAMES)
    with ThreadPoolExecutor(4) as pool:
        compared, replies = pool.map(compare, games), pool.map(misc, games)
    for game, r, (code, text, _) in zip(games, compared, replies):
        seed, full, end = GAMES[game]
        out = os.path.join(ROOT, "build", "%s-walkthrough-%d-zh.txt" % (game, seed))
        check(game + " 中文通关，状态与英文运行一致", r.returncode == 0 and end in open(out, encoding="utf-8").read(), r.stdout + r.stderr)
        check(game + " 常见回应没有缺少译文", code == 0 and "缺少译文" not in text)
        bad = [l for l in text.splitlines() if re.search(r"[A-Za-z]{4,}", re.sub("“.*?”", "", l)) and not re.match(r"[^>]*>", l) and not re.search(r"Infocom|ZORK|（[A-Z][a-z]+）|^[A-Z ]+$", l)]
        check(game + " 常见回应没有混入英文", not bad, bad)
    if "zork1" in games:
        shared()
        help_text("zork1", os.path.join("app", "help.txt"))
    for game in ("zorkzero", "beyondzork"):
        if game in games:
            help_text(game, os.path.join(game, "help.txt"))
    for game in games:
        manual(game)
    print("失败 %d 项" % failed)
    sys.exit(1 if failed else 0)


def help_text(game, path):
    """玩法说明里的示例。以“移动”开始，之前是建立角色的说明。"""
    text = open(os.path.join(ROOT, "locales", "zh-CN", path), encoding="utf-8").read().split("听不懂某个词")[0]
    text = text[text.index("移动"):]
    skip = ("退出", "重新开始", "设置", "定义", "颜色", "地图", "提示")  # 会结束游戏，或者进入按键操作的画面
    lines = [x for l in text.splitlines() if l.startswith("  ") and not re.search("可以", l) for x in re.sub("（.*?）", "", l.strip()).split("、") if x not in skip]
    bad = misunderstood(lines, game)
    check("%s 玩法说明里的 %d 条示例都能听懂" % (game, len(lines)), not bad, bad)


def shared():
    """存档、撤销和共用的指令语法，用《Zork I》检查。"""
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

    _, text, _ = play(["~" + x for x in ("拿提灯，开灯", "巨魔，把斧头给我", "让盗贼往北走", "拿提灯，剑", "活板门")])
    check("逗号和对人物说话的句子换成正确的英文", re.findall(r"\[(.*?)\]", text) == ["take lantern. turn on lantern", "troll, give axe to me", "thief, north", "take lantern and sword", "trap door"] and "“”" not in text, text)


if __name__ == "__main__":
    main()
