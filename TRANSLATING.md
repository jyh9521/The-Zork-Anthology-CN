# 翻译与校对

写法和标点见[译文风格](locales/zh-CN/STYLE.md)，文件的格式见[文件格式](docs/FILE_FORMATS.md)，加入一部新作品的步骤见[进度与待办](docs/PROGRESS.md#新作品的步骤)。

## 文件

| 文件 | 内容 |
|---|---|
| `locales/zh-CN/glossary.json` | 五部共用的名词表，只有这一份 |
| `locales/zh-CN/<编号>/strings.json` | 译文的唯一来源 |
| `locales/zh-CN/<编号>/nouns.tsv` 等 | 玩家可以输入的名词、量词和语序调整 |
| `locales/zh-CN/parser/` | 五部共用的中文指令 |
| `locales/zh-CN/<编号>/manual/` | 说明书和攻略的正文 |

## 修改译文

1. 按编号找到条目，看清它在哪个例程，前后还有哪些片段。同一句英文在不同位置可以有不同译法
2. 查名词表。没有的名词先写进名词表，注明用在哪几部作品，再写进译文
3. 修改 `target`，把 `review` 改回 `needs_review`
4. 对照原文看过以后再标 `reviewed`，`review_source_sha256` 与 `source_sha256` 相同
5. 运行 `python tools/check.py`，再按[构建与检查](BUILDING.md)重新构建和测试

译文留空时，`disposition` 写 `intentional_empty`；保留原文时写 `keep_source`。两种都要在 `reason` 里说明原因。

《佐克零》和《超越佐克》的条目里没有英文原文。先用自备的游戏文件取出来，才能对照校对：

```powershell
python tools/new_catalog.py beyondzork <BEYONDZO.DAT 的路径>
```

取出的原文在 `build/source/`，不提交。

## 修改名词

名词表里 `object` 为 `true` 的是房间名和物件名。改名时，下面几处要一起改：

- 五部作品的 `strings.json`
- `nouns.tsv` 和 `classifiers.tsv`，旧说法可以留作同义说法
- 说明书、攻略和 `maps.txt`
- `tests/scripts` 里的指令

`check.py` 会核对译文和名词表，但不检查说明书里的名词，那里要自己搜索旧译名。

## 校对时看什么

- 意思、语气和笑话有没有丢
- 几段拼成一句以后是否通顺，有没有重复的修饰
- `{a}`、`{>里}` 和换行是否保留在正确的位置
- 谜题的线索是否还在，玩家能不能用译文里的词输入指令

读过译文不等于在游戏里看到过。实际运行的结果记在[测试记录](docs/ACCEPTANCE.md)里。
