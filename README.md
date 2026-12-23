# 《佐克选集》简体中文版

Infocom 文字冒险 *The Zork Anthology* 的非官方简体中文版，针对 GOG 版制作。选集在 GOG 库里拆成五部游戏，全部放在这个仓库里，共用同一个名词表和同一个中文程序。

| 作品 | 译名 | 状态 |
|---|---|---|
| Zork - The Great Underground Empire | 佐克：地下大帝国 | **测试中**，文本全部译完 |
| Zork II - The Wizard of Frobozz | 佐克II：弗罗博兹的巫师（暂定） | 未开始 |
| Zork III - The Dungeon Master | 佐克III：地下城主（暂定） | 未开始 |
| Zork Zero - The Revenge of Megaboz | 佐克零：梅加博兹的复仇（暂定） | 未开始 |
| Beyond Zork - The Coconut of Quendor | 超越佐克：昆多的椰子（暂定） | 未开始 |

![《佐克：地下大帝国》中文版](docs/images/zork1.png)

游戏文字全部是中文，**指令也用中文输入**，例如“打开邮箱”“用剑攻击巨魔”“把蛋放进陈列柜”。英文指令照样能用。

《佐克：地下大帝国》已用一套全中文指令自动通关，得到满分 350 分。真正的游戏窗口还没有人从头玩到尾，欢迎反馈问题。

## 安装

目前还没有发布安装包，可以按[构建说明](docs/BUILDING.md)自己生成 `ZorkCN-Setup.exe`。

1. 关闭游戏，运行 `ZorkCN-Setup.exe`，它需要管理员权限
2. 确认游戏文件夹，点“安装”
3. 照常从 GOG GALAXY 或快捷方式启动，就会进入中文版

安装程序会先核对游戏文件，不是支持的 GOG 版本就停下，不动任何文件。需要 64 位 Windows 10 或 11。程序没有签名，可能会被 Windows 拦截。

**旧的 DOS 存档不能在中文版里读取。** 中文版的存档放在“保存的游戏\Zork CN”文件夹。

## 卸载

再次运行 `ZorkCN-Setup.exe`，点“卸载”，游戏恢复成英文原版。还原要用到游戏文件夹里的 `zh-CN-backup`，请不要删除。存档会保留。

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

| 按键 | 功能 |
|---|---|
| F1 | 玩法说明 |
| F2 | 切换中文或英文原文 |
| F5 / F9 | 保存 / 读取 |
| Ctrl+Z | 撤销一步，最多 50 步 |
| Ctrl+加号 / Ctrl+减号 | 调整字号 |
| ↑ / ↓ | 翻看输入过的指令 |

## 说明书

[中文说明书](locales/zh-CN/zork1/manual.pdf)根据 GOG 版附带的英文说明书翻译，安装后在游戏文件夹里，文件名是 `manual-zh-CN.pdf`，也可以从游戏的“帮助”菜单打开。英文的 `manual.pdf` 保持不变。

说明书最后附有完全攻略，包括地图、宝物位置和 350 分的分步路线。攻略前隔着一整页剧透警告，不想被剧透的话，看到第 16 页就停下。

## 没有翻译的部分

- 说明书里的法律条款、保修和客户支持
- 标题里的商标 ZORK 和公司名 Infocom

其余见[已知问题](docs/KNOWN_ISSUES.md)。

## 反馈问题

到 [Issues](https://github.com/jyh9521/The-Zork-Anthology-CN/issues) 反馈，请附上哪部作品、所在房间、输入的指令和截图。程序听不懂的中文说法也欢迎告诉我。

## 参与制作

- [进度与待办](docs/PROGRESS.md)
- [技术说明](docs/TECHNICAL.md)
- [构建与检查](docs/BUILDING.md)
- [测试记录](docs/ACCEPTANCE.md)
- [已知问题](docs/KNOWN_ISSUES.md)
- [译文风格](locales/zh-CN/STYLE.md)
- [名词表](locales/zh-CN/glossary.json)

## 授权

程序和文档用 [MIT](LICENSE)，译文用 [CC BY-SA 4.0](LICENSE-translations.md)。游玩需要自备 GOG 正版游戏。各部分的来源见[来源与许可](LICENSING.md)。
