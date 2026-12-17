# Slappy & Grabby SP · 开发说明

基线是 [CandyAppleUwU/SlappyGrabby](https://github.com/CandyAppleUwU/SlappyGrabby) 的 **0.1.1438 官方源码**（上游已公开 `source/`，不再走反编译）。
版本号保持上游 `0.1.1438` 不变，插件介绍与界面已同步汉化。

本版把「Glamourer 把陆行鸟 / 宠物 / 召唤物 / 坐骑 / 挂饰画成人」之后的一切交互都按**人**处理：牵手、抓起、抱起、亲、脱衣、DPS、对打、锁链，以及在这些人身上的走路动画、位置写者、时间线驱动。

## 目录结构

| 路径 | 说明 |
| --- | --- |
| `source/` | 开发工程：170 个 `.cs` + 420 个内嵌资源 + `lib\` + `GrabbySlappy.csproj` + `GrabbySlappy.json` |
| `build.ps1` | 编译脚本，0 错误时打包 `dist\` 与 `latest.zip`，`-Deploy <目录>` 可直接部署 |
| `zhloc/` | 汉化方案：总词库 `zh.tsv`（2863 条）+ 唯一入口 `zh.py`，用法见 [`zhloc/HAN-localization.md`](zhloc/HAN-localization.md) |
| `tools/` | `extract-res.ps1` / `extract_res_cecil.ps1`：从发行版 dll 提取内嵌资源；`diff_sp.py`：比对 SP 与上游的代码差异 |
| `latest.zip` | 当前构建产物，`publish` workflow 用它发 `latest` release |

## 判据：只看"画出来的模型"

三个工具函数在 `Humanized.cs`，全插件统一用它们，不再各功能各判一套：

```csharp
// 现在画出来的就是人（Glamourer / Mare 换的也算）
DrawIsHuman(actor)      => DrawObject 是 CharacterBase && GetModelType() == Human

// 本体不是人却被画成了人：坐骑 8 / 宠物 9 / 挂饰 15 / 卡牌架 16 / 跟随坐骑 17
IsHumanizedPet(actor)   => ObjectKind in {8,9,15,16,17} && DrawIsHuman(actor)

// 能由本地直接改外观：不是别的玩家，而且画出来是人（NPC、人形化宠物 / 坐骑）
LocalLookEditable(actor) => ObjectKind != Pc && DrawIsHuman(actor)
```

为什么不看 `ModelCharaId` / `CustomizeData`：Glamourer 只换了**绘制模型**，`Character.ModelContainer.ModelCharaId` 仍指向宠物模型，`CustomizeData` 也还是宠物那套。按 id 判断只能识别「换过」，识别不出「现在是人」，于是骨骼按宠物读、动画按人播，越界与抽搐都从这里来。

## 崩溃根因（牵手）

人形化之后 `DrawObject` 是 `Human` 骨架，但本体仍是 `Companion`。上游在牵走 NPC / 宠物时会 `StartClone(who)` 造一个 `BattleChara` 复制体来接管位置：

- `Character.CharacterData` 在宠物上指向 `CompanionContainer`，在 `BattleChara` 上指向 `BattleNpcContainer`，`CopyFromCharacter` 把前者当后者拷，越界写。
- 改 `ModelCharaId` 不释放已加载的模型资源，重建时用人形 `CustomizeData` 去解析宠物骨架，`BoneAt` 之类按人形骨骼索引直接越界。

本版：`LeadWalk.cs` 的 `StartClone` 条件加 `!IsHumanizedPet(who)`，宠物不再造复制体；同时让它走 `HoldReal` 进 `held`，位置由插件独占写入，AI 的 `SetPosition` 被吞掉。

## 改动清单

### 1. 牵手 / 牵走（`LeadWalk.cs`）

- `WalksLikePair` 追加 `IsHumanizedPet(actor) && LedByUs(actor)` —— 人形化宠物走 `MimicAnim`，复制牵者的移动动画，不再"腿在自己走"。
- `LockAnim` 在 mode 不属于 `Normal / EmoteLoop / InPositionLoop / AnimLock` 时，对 `IsHumanizedPet` 照样锁 `AnimLock` —— 宠物常处在跟随 / 技能 mode，不锁就会被它自己的动画每帧覆盖。
- `HeldIdle` 的 `PlayTimeline` 条件由 `ObjectKind == Pc` 改成 `DrivesOwnTimeline(who)` —— 人形化宠物同样自己驱动时间线，我们只改 base。
- `StartClone` 入口加硬闸门：`IsHumanizedPet(original)` 直接返回，只做本体摆位。

### 2. 反向路径：对方牵你（`WalkWithPair.cs` / `Watchers.cs`）

默认 `config.RealPairs == false` 时，这两条"别人牵你"的路径会无差别 `StartClone(realLeader, true)`，于是人形化伙伴被复制 —— 这是"变成复制体"的真正来源。四处统一改成三档：

```csharp
if (IsHumanizedPet(x) ? HoldReal(x) : (config.RealPairs && HoldReal(x)))
    { l.UsePosition = true; /* 本体跟你一起走 */ }
else if (IsHumanizedPet(x)) { /* 人形化宠物，不做复制体 */ }
else { StartClone(x, true); /* 只有真 NPC 才复制 */ }
```

`WalkWithPair.cs` 含「复制体不见了重做」那一处，`Watchers.cs` 含首次与重做两处。

### 3. 抱起 / 抓取（`Carry.cs`）

- 准入由 `IsCompanion(who) || !CarryBodyOk(who)` 改成 `(IsCompanion(who) && !IsHumanizedPet(who)) || !CarryBodyOk(who)`。
- 腿部姿态按 0.1.877 的做法：不跳过腿部关节、不开 `legsFree`（那套会让腿"像在前进"地乱晃、右腿扭曲）。
- **宿主尾巴不再写**：`CarrySkeleton` 增加 `Tail[]` 掩码（`n_sippo_` / `j_sippo_` 前缀），`CarryApply` 里 carrier 的尾巴骨骼直接 `continue`。原本 `Upper` 判定沿 `j_sebo_a` 子树扩散，把尾巴卷进来每帧写旋转，与游戏自己的尾巴物理打架 → 抽搐。

### 4. 容器判定（`Pet.cs`）

- `IsMinion` 追加 `&& !IsHumanizedPet(actor)`：画成人的宠物不再是"小宠物"，`Allowed` / `KissAllowed` / `HoldHandsKey` / `Carry` 全部按人放行；亲的时候走嘴唇而不是"亲头顶"。

### 5. 脱衣（`Undress.cs`）

- `UpdateUndressKey`：人形化宠物与 NPC 不再要求配对码，走 `TakeOff(slot, NameOf(who), IndexOf(who))` 本地直接改外观。
- `TakeOff` 支持任意本地 `ObjectIndex`，通过 `Glamourer.SetItem.V3` 下发；内衣层与统计仍只对自己生效。
- 新增 `dressedOf`：记下"别人脱之前的外观"，`/slappy redress` 一并穿回（`RedressLocal`）。
- **禁译**：`GlamourerSlotNames` 的 `"Head" / "Body" / "Hands" / ...` 是 Glamourer 状态 JSON 的属性名，翻成中文会导致 `WornNow()` 读不到装备，已加注释锁死。

### 6. DPS（`Dps.cs`）

- `DpsCommand`：本地角色（NPC / 人形化宠物）`ident = string.Empty`，不询问、不发同步，只在你自己的屏幕上做；`To` 为空时 `myDps.Where(m => m.To.Length > 0)` 天然不上报。

### 7. 对打（`Fight.cs`）

- 新增 `fightDummyAgainst` 把"陪练靶子"从 `testClone` 参数化：`FightDummyStart(nint against = 0)`，对 `LocalLookEditable(who)` 直接开打。命中、数字、击倒、再站起来全部绑实体角色，跟随对象消失自动收场。

### 8. 锁链 / 悬挂（`Leash.cs` / `Dangle.cs`）

- `Leash.cs` 的候选条件放开到人形化宠物（Ctrl / Alt 点击上锁链）。
- `Dangle.cs` 的 `petPerson` 让它在非过场时不被当成"只能挂 NPC"跳过。

### 9. 内置时间线 / 相机

沿用此前修正：`DrivesOwnTimeline` 统一判据、相机单写者（避免手机自拍视角乱晃）。

### 10. 程序集版本

`GenerateAssemblyInfo` 关闭的情况下，`AssemblyVersion` 不会自动生成，manifest 会写成 `0.0.0.0`、插件永远认为有新版本。`source/AssemblyInfo.cs` 显式声明三段版本，改版本时与 `GrabbySlappy.csproj` 的 `<Version>`、`version.txt` 一起改。

## 0.1.1385 跟进（相对 0.1.1190）

上游 0.1.1385 新增 4 个源文件与 5 组内嵌音效，未触及我方 SP 需求，因此在 1385 源码上整体重新移植了 SP 修复集：

| 新增文件 | 内容 |
| --- | --- |
| `DpsRates.cs` | DPS 速率档位 |
| `DpsSounds.cs` | DPS 音效（手指、抽搐、湿声、心跳等） |
| `SoloClimax.cs` | 单人高潮 |
| `SoundDemo.cs` | 音效试听 |

- 新资源：`GrabbySlappy.Sounds.dps_{finger,heart,squelch,stroke,throb}.{ogg,txt}`（10 个），已加入工程并随包。
- SP 修复集（`Humanized.cs` 判据、`Fight.cs` / `Undress.cs` / `HandHolding.cs` / `Dps.cs` 本地放行、`KeyConditions.cs` 中文职业名表）全部重新移植并逐项验证标记点。
- 顺带修掉两处 1190 遗留错误译文引起的编译错误（`Fight.cs` 里引用了不存在的 `fightDummyActor`）。
- `ServerInfoBar` tooltip 的半英文「not connected (waiting)」改为「未连接（等待中）」。

## 0.1.1434 跟进（相对 0.1.1385）

上游 0.1.1434 新增 5 个源文件与多项功能，**未采纳**我方 SP 需求（`Humanized.cs` 无 `IndexOf` / `LocalLookEditable`，`Fight.cs` / `Undress.cs` / `Dps.cs` 仍只认 `RemoteFor` 配对，`HandHolding.cs` 不识别本地可编辑对象），因此在 1434 源码上重新移植了 SP 修复集并汉化新增功能：

| 新增文件 | 内容 |
| --- | --- |
| `Actors.cs` | 演员控制：在你身旁生成你的克隆体或来自 MCDF 文件的外观；可控制动画、目标（头眼跟随）、DPS，命名 `Slappy Actor / Doll / Muse / Mate / Friend / Guest`，可回写 Penumbra / Glamourer / Customize+ |
| `GposeActions.cs` / `GposeStance.cs` / `GposeScene.cs` / `SceneAlign.cs` | GPose 场景、姿态、动作与对齐（`DPS Scene`、`Auto align`、`Clear all` 等） |

- 其它改动集中在 `GPose.cs`（+173/-49）、`GposeProfiles.cs`（+81/-16）、`OptionsWindow.cs`（+108/-31）、`SettingsWindow.cs`（+113/-17）、`Dps.cs`（+59/-34）、`Hands.cs`（+50/-3）、`Oral.cs`（+40/-3）、`PenisSoft.cs`（+31/-5）、`ClimaxHeart.cs`（+28/-5）、`CumAim.cs`（+22/-1）、`Kiss.cs`、`KissLegs.cs`、`PenisTipPick.cs`、`TimelineSequence.cs`、`Tits.cs`、`LeadWalk.cs` 等 37 个文件，共 1181 行。
- 新增可见文案 119 条 → `zhloc/zh_map15.tsv`。
- 版本号 `0.1.1434.0`，重新编译部署并全量复核。

## 0.1.1438 跟进（相对 0.1.1434）

上游 0.1.1438 新增 `DpsReset.cs`：DPS 各分节加入「重置」按钮（`Reset`），各滑块/下拉加重置箭头，Tooltip 为 `As it comes` / `Back to as it comes`；`OptionsWindow.cs`、`DpsWindows.cs`、`DpsSounds.cs`、`Hands.cs`、`HandDps.cs`、`Moans.cs`、`Dangle.cs`、`Knot.cs`、`Faces.cs`、`Plugin.cs` 随之调整。仍未采纳 SP 修复。

- 新增可见文案 5 条 → `zhloc/zh_map16.tsv`（`重置` / `默认值` / `恢复默认值` / `这里的所有项都是默认值` / `把这里的所有项恢复为默认值`）。
- 版本号 `0.1.1438.0`，`GrabbySlappy.csproj`、`AssemblyInfo.cs`、`GrabbySlappy.json` 同步，`TOTAL: 0  UNIQUE: 0`，成品 9 文件（dll 23,271,936 B）。

## 汉化

全部收在一份方案里，见 [`zhloc/HAN-localization.md`](zhloc/HAN-localization.md)。

- 总词库 `zhloc/zh.tsv` 2863 条，唯一真源；批次来源 `zh_fix.tsv`（人工裁决）> `zh_raw.tsv`（带内嵌引号/反斜杠的原文）> `zh_map16` > `zh_map15` > `zh_map14` > `zh_map13` > `zh_map12` > `zh_map11` > … > `zh_map`（1035 版逐行 diff）。
- 唯一入口 `zhloc/zh.py`：`merge` 合并词库、`scan` 列出未译可见串、`apply` 铺到任意源码目录、`harvest` 从汉化版回捞译文、`verify` 比对字面量、`stats` 统计。
- 上游发新版后：`python zhloc/zh.py merge` → `python zhloc/zh.py scan <源码目录>` → `python zhloc/zh.py apply <源码目录>` → `build.ps1`。
- 带引号字面替换，只命中 C# 字符串，不碰标识符、路径、注释。
- 保留原文：插件名、`DPS`、`Discord`、`Ko-Fi`、斜杠宏、`##` 之后的 ImGui id、物理键名、命令别名（`stop` / `letgo`）、`[Slappy & Grabby]` 调试日志、`GlamourerSlotNames` 的 JSON 属性名。
- 已修正的错译：`SelfCrossButtShape` 的 "the other cheek" 指臀不是脸颊；`Fight.cs` 两处汉化丢了插值符 `$"`；`GlamourerSlotNames` 被误译导致读不到装备。

## 编译与部署

```powershell
pwsh -File build.ps1                       # 产出 dist\ 与 latest.zip
pwsh -File build.ps1 -Deploy "D:\...\Dev"  # 顺便部署到游戏插件目录
```

编译产物：`GrabbySlappy.dll` 23,271,936 B（约 23.2 MB），另有 manifest、`deps.json` 与 6 个随包依赖（NAudio ×3、NVorbis、Newtonsoft.Json、Buttplug）。

## 验收清单

1. Glamourer 把宠物 / 坐骑画成人 → 牵手走开：不崩、不抽、腿不抖。
2. 同对象抱起：位置跟随正常，放下后恢复自己的动画；**自己（宿主）的尾巴不抽**。
3. 对方牵你（人形化伙伴）：不出现复制体，只走本体。
4. 对 NPC 与人形化宠物：抓取、拍打、亲（嘴唇）、脱衣、`/slappy redress`。
5. DPS：选中人形化宠物直接开始，提示带「（本地）」。
6. 对打：选中 NPC / 人形化宠物直接开打，击倒与起身正常。
7. 锁链：Ctrl / Alt 点击人形化宠物成功上锁链。
8. 设置窗口与主窗口全文中文，无英文残留（调试日志除外）。
9. 0.1.1385 新增：肛门 DPS（前后两向提示与消息）、DPS 速率/音效设置、单人高潮、音效试听窗口，全部中文。
10. 0.1.1434 新增：演员控制（克隆体 / MCDF 外观、动画与目标控制、DPS 场景）、GPose 场景 / 姿态 / 动作 / 自动对齐，全部中文。
11. 0.1.1438 新增：DPS 分节「重置」按钮与各滑块/下拉的重置箭头、「默认值 / 恢复默认值」Tooltip，全部中文。

## 已知限制

- 对其他玩家的本地外观修改无效（他们自己的游戏会盖回去），所以脱衣只对 NPC 与人形化宠物放行。
- 人形化宠物没有同步身份，DPS 与对打只在你自己的屏幕上发生，对方客户端不会看到。
- 拉拉菲尔体型沿用人形规则的排除项，人形化宠物一样适用。
