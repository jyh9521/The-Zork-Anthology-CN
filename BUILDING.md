# 构建与检查

需要 64 位 Windows 10 或 11、Python 3.9 或更新版本。C# 编译器用系统自带的 .NET Framework 4，不用另装任何包。以下命令都在仓库根目录运行。

## 构建

```powershell
python tools/build.py
```

| 产物 | 用途 |
|---|---|
| `build/ZorkCN-Setup.exe` | 五部共用的安装程序，已包含中文程序和说明书 |
| `build/ZorkCN.exe` | 中文程序，可以直接运行，会自动寻找已安装的游戏 |
| `build/zork-cli.exe`、`build/setup-test.exe` | 自动测试用 |

`build/` 不提交。只改了译文时可以用 `python tools/build.py --data` 只生成语言数据。

## 说明书

说明书的正文在 `locales/zh-CN/<编号>/manual/manual.md`，封面和地图是同一文件夹里的 SVG。`walkthrough.md` 是附在最后的攻略，攻略里的地图由 `maps.txt` 生成，房间和出口可以用 `tools/rooms.py` 从 story 文件列出来。改完后重新排版，再构建安装程序：

```powershell
python tools/build_manual.py zork1
```

`manual.md` 用一种简单的标记，除了标题、列表和粗体，还有这些写法：

| 写法 | 作用 |
|---|---|
| `> 指令` | 对话框里的一条指令，自动测试会输入它 |
| `> 指令 \|\| 测试指令` | 书里的物品游戏里没有，测试时换成后面的指令 |
| `> 指令 !` | 不测试 |
| `\| 文字` | 对话框里的回应 |
| `:: 词条` | 词条，解释写在下一行 |
| `!note 标题` … `!end` | 方框 |
| `!table` … `!end` | 表格，单元格用竖线隔开 |
| `!svg 名称 宽度` | 插图，宽度写 `full` 时跨两栏 |
| `!map`、`!maps`、`!maze`、`!verbs`、`!toc` | 实录地图、攻略地图、迷宫出口、动词表、目录 |
| `!use 作品 编号` | 沿用另一部作品的一节，后面的 `~ 原文 => 改文` 是修改 |
| `!color 颜色` | 这本说明书的主色 |
| `[[编号]]` | 换成那一节的页码 |

需要 `pip install pymupdf`，以及 Edge、Chrome 或 Chromium。正文用微软雅黑，已嵌入 PDF。排好的 `manual.pdf` 要一起提交。

## 检查

```powershell
python tools/check.py
python tools/check_docs.py
python tools/check_doc_voice.py
```

下面几项需要先构建，并且安装了 GOG 版的对应游戏。它们只读取游戏文件，安装测试在临时副本里进行。

```powershell
python tests/test_engine.py
python tests/test_installer.py
```

游戏不在默认位置时，把各部游戏所在的上级文件夹写进环境变量 `ZORK_GAMES`，`test_engine.py` 和 `test_installer.py` 后面写作品编号可以只测试那一部，几部可以同时分开运行。

战斗结果是随机的，通关脚本只在部分随机种子下能走完。改动脚本后重新找种子：

```powershell
python tests/run_script.py tests/scripts/zork1-walkthrough.txt 1 60
```

脚本里 `# ` 开头的行是注释，`@key 编号…` 按键，`@type 文字` 输入文字，`@repeat 指令|正则|上限` 重复到出现某段文字，`~` 开头的指令允许失败。

## 查看原文

列出 story 文件里的全部文字、所在例程和物件表：

```powershell
python tools/dump_text.py "C:\Program Files\GOG Galaxy\Games\Zork\DATA\ZORK1.DAT" > build/zork1.txt
```

## 检查窗口

`ZorkCN.exe --game 目录` 指定游戏文件夹，`--play 文件` 启动后依次输入文件里的指令。
