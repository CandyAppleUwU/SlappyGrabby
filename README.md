# Slappy & Grabby SP

Dalamud插件。小猫娘不要玩哦。

本仓库是 [CandyAppleUwU/SlappyGrabby](https://github.com/CandyAppleUwU/SlappyGrabby) 的中文 SP 版（基线 **0.1.1438**）：完整源代码 + 全量汉化 + 人形化宠物/坐骑/NPC 兼容修复。

## 安装

游戏内添加仓库链接： `/xlsettings` → **插件** → **第三方插件** ，然后添加以下第三方插件仓库：

```
https://raw.githubusercontent.com/noidontwantowork/DalamudPlugins/main/pluginmaster.json
```

回车、勾选并保存，然后在 `/xlplugins` 里找到 **Slappy & Grabby SP** 。

启动宏命令： `/slappy`

## SP 版做了什么

配合 [Glamourer SP](https://github.com/noidontwantowork/Glamourer-SP) 的「坐骑/宠物/召唤物应用设计」，被变成人形的宠物不会再让卫月崩溃：

- 牵手 / 抱起 / 脱衣 / DPS 对人体型宠物、坐骑、召唤物与 NPC 全部放行，走**本体直接摆位**，不生成复制体。
- 「对方牵你」的反向路径同样只认本体；`StartClone` 与 `WalkWithPair` 两处入口都有硬判据，复制路线彻底关掉。
- 抱起时不再写宿主（你自己）的尾巴骨骼，尾巴抽搐消失。
- 界面全量汉化：主窗口、设置、按键、DPS、玩具、抱起姿势、时间线、开发面板、聊天提示与语音名。术语 `DPS` 与资源名保持原样。
- 跟进上游 0.1.1434 / 0.1.1438 新增功能并汉化：演员控制（你的克隆体 / MCDF 外观，动画与目标控制、DPS 场景）、GPose 场景 / 姿态 / 动作 / 自动对齐、肛门 DPS、DPS 速率与音效、单人高潮、音效试听、DPS 分节「重置」与各滑块「默认值 / 恢复默认值」。

## 构建

需要 .NET 10 SDK 与 XIVLauncherCN 的 Dalamud dev 目录（`%APPDATA%\XIVLauncherCN\addon\Hooks\dev`）。

```powershell
pwsh -File build.ps1                       # 产出 dist\ 与 latest.zip
pwsh -File build.ps1 -Deploy "D:\...\Dev"  # 顺便部署到游戏插件目录
```

## 目录

| 路径 | 内容 |
| --- | --- |
| [`source/`](source) | 170 个 `.cs`、420 个内嵌资源（音效 / 锁链模型 / 图标）、`GrabbySlappy.csproj`、`lib/` 里的随包依赖 |
| [`DEVNOTES.md`](DEVNOTES.md) | 开发说明：判据、崩溃根因、逐项改动、验收清单 |
| [`zhloc/`](zhloc) | 汉化方案：`zh.tsv` 总词库（2863 条）+ 分源词表（`zh_map` ～ `zh_map16`）+ `zh.py`（merge / apply / scan）+ [HAN-localization.md](zhloc/HAN-localization.md) |
| [`tools/`](tools) | `extract-res.ps1` / `extract_res_cecil.ps1`：从发行版 dll 重新提取内嵌资源；`diff_sp.py` / `diffver.py` / `diff1385_1434.py`：比对 SP 改动与上游版本差异；`mk15.py` / `mkctx1434.py`：生成 1434 汉化批次 |
| [`build.ps1`](build.ps1) | 编译 → 打包 `latest.zip` |
| `latest.zip` | 当前构建产物，`publish` workflow 拿它发 `latest` release |

上游更新后重新汉化只要三步：

```powershell
python zhloc\zh.py merge                  # 合并分源词表 → zh.tsv
python zhloc\zh.py apply  <上游源码目录>   # 套用
python zhloc\zh.py scan   <上游源码目录>   # 复核残留 → untranslated.tsv
```

## 许可

源代码沿用上游 GPL-3.0，见 [`LICENSE`](LICENSE)。

原作者：CandyApple · 上游：<https://github.com/CandyAppleUwU/SlappyGrabby>
