"""同一串指令、同一个随机种子，分别以中文和英文运行，比较动态内存。

两份内存完全相同，说明文字替换没有影响游戏逻辑。
用法: python tests/compare_languages.py <脚本> <种子>
"""
import os
import re
import sys

from run_script import ROOT, game_of, run


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    script, seed = sys.argv[1], int(sys.argv[2])
    game = game_of(script)
    b = lambda n: os.path.join(ROOT, "build", "%s-%d-%s" % (os.path.basename(script)[:-4], seed, n))
    code = run(script, b("zh.txt"), seed, "zh", b("zh.mem"), game)
    if code:
        sys.exit("中文运行没有走完，代码 %d" % code)
    zh = open(b("zh.txt"), encoding="utf-8").read()
    commands = [m.group(1) for m in re.finditer(r"^>.*?   \[(.*)\]$", zh, re.M)]
    with open(b("en-script.txt"), "w", encoding="utf-8") as f:
        f.write("\n".join("~" + c for c in commands))
    code = run(b("en-script.txt"), b("en.txt"), seed, "en", b("en.mem"), game)
    if code:
        sys.exit("英文运行没有走完，代码 %d" % code)
    x, y = open(b("zh.mem"), "rb").read(), open(b("en.mem"), "rb").read()
    diff = [i for i in range(min(len(x), len(y))) if x[i] != y[i]]
    print("指令 %d 条，动态内存 %d 字节，不同 %d 字节 %s" % (len(commands), len(x), len(diff), [hex(i) for i in diff[:20]]))
    print(zh.rstrip().splitlines()[-1], "|", open(b("en.txt"), encoding="utf-8").read().rstrip().splitlines()[-1])
    if "缺少译文" in zh:
        sys.exit("有缺少译文的文本")
    if len(x) != len(y) or diff:
        sys.exit(1)


if __name__ == "__main__":
    main()
