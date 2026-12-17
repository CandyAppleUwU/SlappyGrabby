# Slappy & Grabby 汉化方案（唯一真源）

一份总词库 + 一个入口脚本。上游发新版后，跑四条命令就完成汉化，不用再翻代码。
历轮翻译需求全部收敛到 `zh.tsv`，不再散落在源码里的手工改动中。

## 一、文件清单

```
Dev\zhloc\
  zh.py              唯一入口：merge / scan / apply / fuzzy / harvest / verify / stats
  zh.tsv             合并后的总词库（2863 条，apply 只读这个）
  conflicts.tsv      合并冲突记录（14 条，已按优先级裁决）
  untranslated.tsv   最近一次 scan 的结果（未命中词库的候选）
  fuzzy.tsv          最近一次 fuzzy 的结果（上游改变量名导致失配的条目）

  —— 词库来源，按优先级从高到低 ——
  zh_map16.tsv   5 条   0.1.1438 新增功能（DPS 分节重置按钮、重置箭头默认/恢复默认 Tooltip）
  zh_map15.tsv 119 条  0.1.1434 新增功能（Actors / GPose 场景 / SceneAlign / DPS 肛门相关 / 新 Tooltip 与提示）
  zh_map14.tsv  85 条  0.1.1385 新增功能（SoloClimax / DPS 声音 / Rates / 新标签与新提示）
  zh_map13.tsv  64 条  漏译补批（主界面 Balloon / Titjob、DPS 面板、声线 / 风格 / 样式 / 浓稠度、聊天消息）
  zh_map12.tsv 200 条  0.1.1356 新增功能与漏译补批
  zh_map11.tsv 56 条   漏译总清算（第七轮：DPS 面部/射精标签、手部面板、职业下拉全称、抱起姿势名、Dev/Gpose/时间线窗口）
  zh_map10.tsv   8 条   改名失配修复（{num}->{index} 这类变量重命名后的重配）
  zh_map9.tsv    3 条   同步栏与跳过按钮（SYNC/Connected/Skip 的变量改名后续）
  zh_map8.tsv    1 条   /slappy 完整命令帮助长串（2.2 KB）
  zh_map7.tsv  106 条   [Slappy & Grabby] 聊天消息整类（第六轮）
  zh_map6.tsv    1 条   DPS 菜单提示
  zh_map5.tsv  111 条   UI 候选批（第五轮：窗口/标签/按钮）
  zh_fix.tsv    19 条   人工裁决（冲突时最高优先级）
  zh_map4.tsv   39 条   补漏批（长帮助、触摸预设、修复期新增）
  zh_map3.tsv   45 条   补充批（骨架/手部/调校窗口标签）
  zh_map2.tsv  342 条   批量批（0.1.1190 新增 UI、种族名、音频名）
  zh_map.tsv  1667 条   首轮 diff（从 0.1.1035 已汉化版逐行导出）

  zh_raw.tsv    41 条   含内嵌引号/半译片段的裸文本替换（不走 "字面量" 匹配）
  mk7.py mk8.py mk9.py mk10.py mk5b.py   生成各批次 tsv 的脚本（原文从源码/JSON 取，防手抄）
  say_candidates.json / ui_candidates.json  分类导出，用于下一轮补译
  apply_zh.py apply_zh_dir.py make_map.py cmp_il.py  旧版工具，已被 zh.py 取代，仅留档

Dev\
  _proj1035\         0.1.1035 汉化工程（历史基准）
  _src1190_plain\    0.1.1190 未汉化源码（harvest 与 verify 的基准）
```

## 二、上游更新后的标准流程

```powershell
cd "…\GrabbySlappy\Dev\zhloc"
$S = "…\GrabbySlappy\Dev\GrabbySlappy\GrabbySlappy"   # 上游源码目录

python zh.py merge            # 1) 合并全部 tsv -> zh.tsv
python zh.py apply  $S        # 2) 把词库铺到源码
python zh.py scan   $S        # 3) 还剩什么没译 -> untranslated.tsv
python zh.py fuzzy  $S        # 4) 哪些是上游改变量名导致失配 -> fuzzy.tsv
cd .. ; .\build.ps1           # 5) 编译并部署
```

第 3、4 步的产出按下面处理：

- `untranslated.tsv`（`次数 <TAB> 字面量 <TAB> 文件`）：真 UI 文案 → 新建 `zh_mapN.tsv`，加进 `zh.py` 的 `SOURCES` 首位，再 merge + apply。
- `fuzzy.tsv`（`新字面量 <TAB> 旧字面量 <TAB> 旧译文`）：**旧译文不能直接用**，变量名已经变了，直接用会让 `$"…{num}…"` 找不到变量、编译报错。手工把译文里的旧变量名换成新的，写进 `zh_mapN.tsv`。

## 三、词库格式与匹配规则

```
"原文"<TAB>"译文"
```

两侧带外层引号，`apply` 是**带引号字面替换**，所以只命中 C# 字符串字面量，不会碰标识符、路径、注释。

三条硬规则：

1. **`\n` 写成两个字符**，不能是真换行，否则整条失效。
2. **插值符 `$` 不能丢**：`$"…{NameOf(x)}…"` 改成 `"…{NameOf(x)}…"` 能编译，但运行时显示字面花括号。
3. **译文里的变量名必须与原文一致**：`{index}` 不能留成 `{num}`。

一行里有多个字面量、或译文需要重排顺序时，逐项配对会错位，必须人工核对后再入词库。

### 合并优先级

同一原文出现多次时取第一条，其余记进 `conflicts.tsv`：

```
zh_map11 > zh_map10 > zh_map9 > zh_map8 > zh_map7 > zh_map6 > zh_map5
        > zh_fix > zh_map4 > zh_map3 > zh_map2 > zh_map > zh_raw
```

新批次永远放在 `SOURCES` 最前，这样它能覆盖旧批次的同键译文。

## 四、scan 的识别口径（决定漏不漏译）

`visible(body)` 判定「这是不是给人看的文案」，逐条过滤：

| 过滤 | 原因 |
| --- | --- |
| `CHAT = ^\[Slappy & Grabby\]\s*` 先剥掉 | 聊天消息前缀不是文案本体（**曾经的漏译根因**：`SKIP_HEAD` 的 `^\[` 把整类 Say 排除掉了） |
| `^/` `^##` `^https?:` `^\[` | 宏命令、ImGui id、URL、日志前缀 |
| 含 `%` 或 `\n` | 格式化串、多行调试串 |
| 去掉 `{…}` 后仍含 `{` 或 `}` | 未闭合的插值残片 |
| 去掉 `{…}` 后不足 2 个词 | 标签碎片 |
| 首字符是 `: , " ' ) ] } — – -` | 拼接残片 |
| 单个词且全小写 | 内部 id、日志占位 |
| 单个词、≥6 字符、首字母大写 | **保留**——这是 UI 标签，如 `Fingering` |

`KEEP` 里是专有名词，永不翻译：`Slappy`、`Grabby`、`Slappy & Grabby`、`Slappy Leash`、`Discord`、`Ko-Fi`、`Glamourer`、`Penumbra`、`Mare`、`GATE Keeper`。

## 五、不翻译的东西

| 类别 | 例子 | 原因 |
| --- | --- | --- |
| 插件名 / 品牌 | `Slappy & Grabby`、`Slappy Leash`、`Discord`、`Ko-Fi` | 品牌固定 |
| 斜杠宏与别名 | `/slappy leash`、`/slappy redress`、`stop`、`letgo`、`let go`、`on`、`off` | 玩家要照着输入 |
| ImGui id | `##sfx`、`##synccode`、`###GrabbySlappy` | `##` 之后是控件 id |
| 物理键名 | `Caps Lock`、`Numpad *`、`Mouse 4`、`Alt + Shift + ...` | 键位标识 |
| 调试/日志 | `copy #{c.Index} …`、`Customize+: …`、`Penumbra: copy …`、`Actor 206` | 只进 `/xllog` |
| 格式串 | `%.1f cm`、`{speed:0} / min`、`{name}[{i}] {t.Scale.X:0.000}/…` | 不是句子 |
| native 签名 | `E8 ?? ?? ?? ?? 48 81 C3 ?? ?? ?? ??` | AOB 样本 |
| 外形键名 | `GlamourerSlotNames` 的 `Head` / `Body` / `Hands` | 状态 JSON 属性名，翻了读不到装备 |
| 内部键 | `Hand L` / `Hand R`（`ZoneDef.Name`）、`Glamourer (Automation)`（`SourceNames` key） | 参与查找，不能动 |
| 资源名 | `GrabbySlappy.Sounds.{family}_{count + 1}.wav` | 内嵌资源路径 |

## 六、从已汉化版回捞译文

哪次改了源码忘记落词库，用 harvest 捞回来：

```powershell
python zh.py harvest <未汉化的同版本源码> <已经汉化好的源码>
# 产出 gap.tsv；与 zh.tsv 相减就是缺口
```

harvest 出来的条目必须人工核一遍（行内多字面量会错位）。

## 七、踩过的坑

1. **丢插值符**：改完必查 `^(?!.*\$").*[\u4e00-\u9fff].*\{[A-Za-z_]`。
2. **行内多字面量错位**：`"Arms" -> "头部"` 这种必须靠人工核。
3. **半截字面量**：用 needle 定位取原文时，needle 自带引号会取到相邻短串，取完核长度。
4. **`\n` 是两字符**：tsv 里写真换行会让整条失效。
5. **同一译文要落词库**：直接 `edit` 源码的改动，上游一更新就没了，必须同步追加到批次 tsv。
6. **变量重命名会让旧条目静默失配**：上游把 `{num}` 改成 `{near}`、`{var5}` 改成 `{left}` 后，旧词条匹配不上也不报错。这就是 `fuzzy` 子命令存在的原因——每次上游更新后都要跑。
7. **`Set-Content -NoNewline` 会把文件压成一行**：改 `zh.py` 这类脚本要么用 `edit`，要么用 Python 写，别用 PowerShell 管道重写整个文件。
8. **tsv 列数必须恒为 2**：写成 `文件名<TAB>行号<TAB>原文<TAB>译文` 会被 `read_tsv` 当成 `原文=文件名`，整批静默跳过（`zh_map9.tsv` 第一版就栽在这）。
9. **PowerShell 嵌套数组会退化**：`@(@('a','b'), @('c','d'))` 里只含一个元素的子数组会被压成字符串，导致 `$p[0]` 取到首字符、按单字替换整个文件。批量改文件一律用逐条 `$edits += ,@(...)`，且改前先复制 `.bak`。曾把 `SettingsWindow.cs` 里 808 个 `G` 换成 `r`、`CarryData.cs` 里 234 个 `"` 换成 `p`，只能从未汉化备份回滚，该批次的全部手工汉化作废。
10. **回滚只能用未汉化备份**：`Dev\_src1190_plain` 是纯英文快照，拿它覆盖单个文件会连带丢掉该文件此前的全部译文，必须紧接着重跑 `apply`。

## 八、当前覆盖情况

- `zh.tsv` **2858 条**，覆盖 0.1.1434 全部 `.cs` 的玩家可见文案：主窗口、设置、按键任务职业下拉（43 个职业全称 + `全部（ALL）`）、牵手/抱起/锁链/亲吻/对打/DPS（含面部/射精/手部/深度/肛门全部标签）/玩具/脱衣/相机/时间线/演员控制（Actors）/GPose 场景、`/slappy` 命令帮助、`[Slappy & Grabby]` 聊天消息整类、DTR 状态栏提示。
- 最近一次 `scan`：`untranslated.tsv` **155 条**，逐条核对后全部属于第五节的"不翻译"类别（日志、格式串、命令别名、键名、签名、资源名、已汉化的混杂串），没有面向用户的文案。
- 最近一次 `fuzzy`：`fuzzy.tsv` **4 条**（0.1.1438；均为日志/命令别名/注释类误报，无需处理）。

## 九、维护约定

- 新增译文一律进新的 `zh_mapN.tsv` 并置顶 `SOURCES`，不改历史批次。
- 修改 `visible()` / `KEEP` / `SOURCES` 后必须重跑 `scan`，对比 `untranslated.tsv` 条数变化并说明原因。
- 每轮交付前跑一次 `verify` 比对未汉化与汉化两份源码，确认只有字符串字面量不同：

```powershell
python zh.py verify ..\_src1190_plain ..\GrabbySlappy\GrabbySlappy
```

## 十、源码级改动（非词库条目，上游更新后要手工保留）

这些不是"英文→中文"的字面替换，进不了 `zh.tsv`；上游发新版后要逐条核对是否还在：

- **「Titjob」译名分工（0.1.1434 起）**：主界面磁贴（`SettingsWindow.cs:325` 的 `TextTile` 调用）与 `DpsNames[5]`（`Dps.cs:39`，上游是 `"breasts"`）显示「胸部」，其余所有 `Titjob`（`DpsWindowSpots`、`OptionsWindow` 分节）仍是「乳交」。
  - `Dps.cs:39` 的 `DpsNames[5]` 改成「胸部」、`CompactSpots` 的 `(DpsTits, "T", "胸部")`、`TextTile(... which == DpsTits ? "胸部" : DpsWindowSpots[which] ...)` 三条走 `zh_raw.tsv` 上下文替换（按 pairs 之后的文本匹配，行号 24/25/26）；`Dps.cs:219` 聊天别名数组里的 `"breasts"`/`"titjob"` 绝不能译，所以 `"breasts"` 不能进 `zh.tsv`。
  - `DpsWindowSpots` 数组本身仍是「乳交」（设置组合框、Dps 弹窗等其它界面不动）。
  - 上游改到这些行时需同步改 `zh_raw.tsv` 第 18 行（DPS 提示句 ` (your actor)` / `/slappy stop ends it.`）与 24/25/26 行。
- **非中文客户端 / TC 客户端豆腐块修复**（`SharpFonts.cs` 的 `Start`）：`han` 恒为 `true`，任何客户端都加载汉字区 `0x3400-0x4DBF / 0x4E00-0x9FFF`。原判据只认 `Japanese` 和以 `Chinese` 开头的语言名，漏掉了 `TraditionalChinese`，英文/德文/法文/韩文客户端也都不加载汉字，导致中文界面整片豆腐。
- **SP 需求修复（上游 0.1.1434 / 0.1.1438 均未采纳，每次上游更新后都必须复核还在）**：
  - `Humanized.cs`：`IndexOf(nint actor)` 与 `LocalLookEditable(nint actor)`（`ObjectKind != Pc && DrawIsHuman`）。
  - `Fight.cs`：`fightDummyAgainst` + `FightDummyStart(nint against = 0)`，`LocalLookEditable(who)` 直接开打。
  - `Undress.cs`：`LocalLookEditable(who)` 走 `TakeOff(slot, NameOf(who), (int)IndexOf(who))`；`RedressLocal(who)` / `dressedOf` 本地穿回；`GlamourerSlotNames` 保持英文键名。
  - `HandHolding.cs`：`HoldsHandsWith(actor) => config.UseHands || IsPair(actor) || LocalLookEditable(actor)`。
  - `Dps.cs`：`LocalLookEditable(who)` 时 `ident = string.Empty`（本地模式，不发同步）。
  - `KeyConditions.cs`：`JobNamesCn` 职业中文名表（43 个职业 + `全部（ALL）` + 全角括号）。
  - 0.1.1434 新文件 `Actors.cs` / `GposeActions.cs` / `GposeScene.cs` / `GposeStance.cs` / `SceneAlign.cs` 为上游新增功能，SP 不需要改动，仅汉化。
