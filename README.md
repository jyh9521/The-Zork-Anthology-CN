# 《佐克选集》简体中文版

Infocom 文字冒险 *The Zork Anthology* 的非官方简体中文版，针对 GOG 版制作。选集在 GOG 库里拆成五部游戏，全部放在这个仓库里，共用同一个名词表和同一个中文程序。

| 作品 | 译名 | 状态 |
|---|---|---|
| Zork - The Great Underground Empire | 佐克：地下大帝国 | **测试中** |
| Zork II - The Wizard of Frobozz | 佐克II：弗罗博兹的巫师 | **测试中** |
| Zork III - The Dungeon Master | 佐克III：地下城主 | **测试中** |
| Zork Zero - The Revenge of Megaboz | 佐克零：梅加博兹的复仇 | **测试中** |
| Beyond Zork - The Coconut of Quendor | 超越佐克：昆多的椰子 | **测试中** |

五部的文本、说明书和图片里的文字都已译完。

游戏文字全部是中文，**指令也用中文输入**，例如“打开邮箱”“用剑攻击巨魔”“把蛋放进陈列柜”。英文指令照样能用。

五部作品都用一套中文指令自动通关过，计分的四部得到满分。真正的游戏窗口还没有人从头玩到尾，欢迎反馈问题。

## 截图

按发售先后排列。

**佐克：地下大帝国**（1980）

![《佐克：地下大帝国》中文版](docs/images/zork1.png)

**佐克II：弗罗博兹的巫师**（1981）

![《佐克II：弗罗博兹的巫师》中文版](docs/images/zork2.png)

**佐克III：地下城主**（1982）

![《佐克III：地下城主》中文版](docs/images/zork3.png)

**超越佐克：昆多的椰子**（1987）

![《超越佐克：昆多的椰子》中文版](docs/images/beyondzork.png)

**佐克零：梅加博兹的复仇**（1988）

![《佐克零：梅加博兹的复仇》中文版](docs/images/zorkzero.png)

## 安装

到 [Releases](https://github.com/jyh9521/The-Zork-Anthology-CN/releases) 下载 `ZorkCN-Setup.exe`，五部作品用同一个安装程序。也可以按[构建说明](BUILDING.md)自己生成。

![安装程序](docs/images/setup.png)

1. 关闭游戏，运行 `ZorkCN-Setup.exe`，它需要管理员权限
2. 安装程序会列出找到的游戏。点“安装全部”，或者选中一部再点“安装”
3. 没有找到的游戏，点“选择位置”选它的文件夹，也可以选装着几部佐克的上级文件夹
4. 照常从 GOG GALAXY 或快捷方式启动，就会进入中文版

装过旧版的，直接运行新的安装程序更新，存档不受影响。

安装程序会先核对游戏文件，不是支持的 GOG 版本就停下，不动任何文件。需要 64 位 Windows 10 或 11，不用另装任何运行环境。程序没有签名，可能会被 Windows 拦截。

**旧的 DOS 存档不能在中文版里读取。** 中文版的存档放在“保存的游戏\Zork CN”文件夹。

## 卸载

再次运行 `ZorkCN-Setup.exe`，选中游戏后点“卸载”，它就恢复成英文原版。还原要用到游戏文件夹里的 `zh-CN-backup`，请不要删除。存档会保留。

在 GOG GALAXY 里验证并修复游戏后，启动时会变回英文版，重新运行安装程序即可。

## 怎么玩

每一句通常是“动作 + 物品”。

| 想做的事 | 例子 |
|---|---|
| 移动 | 北、东南、上楼、进屋、往北走 |
| 查看 | 看、查看提灯、看地毯下面、读传单、物品 |
| 拿和放 | 拿剑、拿绳子和刀、拿全部、把蛋放进陈列柜 |
| 使用 | 打开窗户、开灯、用扳手拧螺栓、把绳子绑在栏杆上 |
| 几件事一起说 | 打开窗户然后进屋 |
| 其他 | 等待、再来一次、得分、诊断、撤销、保存、读档 |

| 前三部 | 《佐克零》《超越佐克》 | 功能 |
|---|---|---|
| F1 | Ctrl+H | 玩法说明 |
| F2 | Ctrl+E | 切换中文或英文原文 |
| F5 / F9 | Ctrl+S / Ctrl+L | 保存 / 读取 |
| Ctrl+Z | Ctrl+Z | 撤销一步 |
| Ctrl+加号 / Ctrl+减号 | 相同 | 调整字号 |
| ↑ / ↓ | 相同 | 翻看输入过的指令 |

《佐克零》和《超越佐克》的 F1 到 F10 是游戏自己的功能键，可以自己定义。

## 说明书

每部作品都有中文说明书：[佐克](locales/zh-CN/zork1/manual.pdf)、[佐克II](locales/zh-CN/zork2/manual.pdf)、[佐克III](locales/zh-CN/zork3/manual.pdf)、[佐克零](locales/zh-CN/zorkzero/manual.pdf)、[超越佐克](locales/zh-CN/beyondzork/manual.pdf)。它们根据 GOG 版附带的英文说明书翻译，安装后在游戏文件夹里，文件名是 `manual-zh-CN.pdf`，也可以从游戏的“帮助”菜单打开。英文的 `manual.pdf` 保持不变。

每本最后都附有完全攻略和地图。攻略前隔着一整页剧透警告，不想被剧透的话，看到那一页就停下。

《佐克零》原版包装里的日历、蓝图和羊皮纸片，GOG 版没有收录。中文说明书按游戏内容另写了解谜需要的部分。

## 没有翻译的部分

- 说明书里的法律条款、保修和客户支持
- 标题里的商标 ZORK 和公司名 Infocom

其余见[已知问题](docs/KNOWN_ISSUES.md)。

## 反馈问题

到 [Issues](https://github.com/jyh9521/The-Zork-Anthology-CN/issues) 反馈，请附上哪部作品、所在房间、输入的指令和截图。程序听不懂的中文说法也欢迎告诉我。

## 参与制作

- [进度与待办](docs/PROGRESS.md)
- [翻译与校对](TRANSLATING.md)
- [技术说明](TECHNICAL.md)
- [文件格式](docs/FILE_FORMATS.md)
- [踩坑记录](docs/PITFALLS.md)
- [构建与检查](BUILDING.md)
- [测试记录](docs/ACCEPTANCE.md)
- [已知问题](docs/KNOWN_ISSUES.md)
- [译文风格](locales/zh-CN/STYLE.md)
- [名词表](locales/zh-CN/glossary.json)

## 授权

程序和文档用 [MIT](LICENSE)，译文用 [CC BY-SA 4.0](LICENSE-translations.md)。游玩需要自备 GOG 正版游戏。各部分的来源见[来源与许可](LICENSING.md)。
