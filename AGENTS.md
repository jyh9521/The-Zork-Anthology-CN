# 项目约定

五部作品放在一个仓库里，进度见 [docs/PROGRESS.md](docs/PROGRESS.md)。

- **名词表只有一个**：`locales/zh-CN/glossary.json`。新译名先查它，再写进去，不为单部作品另建名词表。`status` 为 `proposed` 的译名没有定稿，`object` 为 `true` 的是房间名和物件名，改名时要连同 `nouns.tsv`、说明书、攻略和测试脚本一起改。
- 每部作品的事实写在 `games/<编号>.json`，译文放在 `locales/zh-CN/<编号>/`。
- 中文指令语法是共用的，放在 `locales/zh-CN/parser/commands.tsv`。只适用于一部作品的说法放在该作品目录下的 `commands.tsv`。
- `strings.json` 是译文的唯一来源，改译文后把 `review` 改回 `needs_review`，对照原文看过再标 `reviewed`。
- 翻译和校对的步骤见 [TRANSLATING.md](TRANSLATING.md)。
- 译文写法见 [locales/zh-CN/STYLE.md](locales/zh-CN/STYLE.md)。
- 不提交 story 文件、DOSBox、图标等游戏文件。《Zork Zero》和《Beyond Zork》的英文原文也不能提交，见 [LICENSING.md](LICENSING.md)。
- 目录结构和偏离汉化基准的理由写在 [TECHNICAL.md](TECHNICAL.md#目录)。文件格式写进 [docs/FILE_FORMATS.md](docs/FILE_FORMATS.md)，踩过的坑写进 [docs/PITFALLS.md](docs/PITFALLS.md)。
- 不修改游戏的 story 文件，不改动游戏逻辑。中文和英文运行后的游戏状态必须一致。
- 提交前运行 [BUILDING.md](BUILDING.md) 里的检查。
