# NexRestore

> 为 PCL、PCL CE 与 HMCL 恢复「下载 / 安装」能力的小工具。

![version](https://img.shields.io/badge/version-0.2-4A515B?style=flat-square)
![license](https://img.shields.io/badge/license-Apache--2.0-blue?style=flat-square)
![platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-0078D4?style=flat-square)
![runtime](https://img.shields.io/badge/.NET%20Framework-4.x-512BD4?style=flat-square)

![主界面（深色）](docs/screenshots/main-dark.png)

## 它能做什么

- **PCL 2.99.0 / 2.99.1 / 2.99.1.1**：解除内置的 MC 下载限制，恢复「安装 / 下载 / 补全」入口，并停用启动器自动更新 —— 否则更新会把补丁覆盖掉。改动前自动备份，还原按 SHA256 双向核对，文件被其他程序改过就拒绝覆盖。
  - 共 7 项补丁：下载页入口、Minecraft 版本列表、手动安装整合包、整合包格式分派、在线整合包安装、修改版本页、停用自动更新。
  - 补丁点按「类型 / 方法名 + IL 结构」定位，不依赖指令偏移或 MetadataToken；写入前做结构校验，写入后重新读回复核。
  - 遇到开发者密钥门禁（`ModSecret.HasDeveloperKey`）的版本直接把门禁改为恒真，并写入标记供自检识别；已在 2.99.0.0 与 2.99.1.1 上跑通完整流程。
- **PCL CE**：绕过中国大陆区域限制 —— 在 .NET 单文件 bundle 中定位内嵌的 `PCL.Core.dll`，把 `PCL.Core.App.Region.RegionAssessment::get_IsRestricted` 改成恒为 `false`。只改 3 个原始字节，元数据与 bundle 布局完全不动。
- **HMCL**：不碰程序文件，用子进程级 `HMCL_JAVA_OPTS` 启动。

三者的备份与校验记录都放在启动器同目录（`*.nexrestore.bak` / `*.nexrestore.json`），随启动器一起保存即可。

## 界面与交互

界面语言与实现方式对齐 [PCL](https://github.com/Meloong-Git/PCL)：渐变标题栏内嵌「启动器 / 关于」标签页，左栏是启动器列表与主操作，右侧是目标 / 执行 / 状态三张卡片。默认主题为黑灰（石墨）配色，可一键切到浅色。

- **默认窗口 960×540**（最小 800×450，仍锁 16:9）；按钮 8px 圆角、卡片 5px 圆角、标题栏 48px、卡片标题区 34px、正文 13px。
- **样式在 XAML 里**：`src/ui/Pcl.xaml` 是一份独立资源字典，含隐式 TextBlock / Label 样式、`ControlTemplate` + `Trigger`、以及沿用 PCL `PART_Track` / `PART_Indicator` 约定的进度条模板；构建时作为嵌入资源打包，运行时加载。
- **PCL 式自定义控件**：`MyButton` 与 `MyCard` 自己管理配色、标题、圆角与按压动画；`Ui.Button` / `Ui.Card` 工厂调用它们，业务代码不需要知道模板细节。
- **弹性只在按动时**：整块按钮（底板、光晕、文字一起）按下压到 0.95、抬手过冲到 1.03 后柔和落回 1；悬停只变底色，移出只做平滑复位。全局动效时长为 Fast 130 / Normal 200 / Slow 300 / Reveal 640ms。
- **扫描进度条是真的**：进度条 8px 高、深浅主题各有渐变填充笔刷；分母是扫描前枚举出的目录总数，分子是实际已遍历目录数，`Value` 用 260ms 缓入缓出补间推进，不再是插值估算。剩余时间仍按真实比例推算。
- 列表行是「类型标签 + 名称 / 状态」两级信息，完整路径放进 ToolTip 与目标下拉框；分步弹窗是居中的 PCL 式卡片。

<details>
<summary>更多截图</summary>

| 浅色主题 | 分步弹窗 |
| --- | --- |
| ![浅色](docs/screenshots/main-light.png) | ![弹窗](docs/screenshots/sheet-ce.png) |

| 关于与合规提示 | 扫描悬浮卡片 |
| --- | --- |
| ![关于](docs/screenshots/about.png) | ![扫描](docs/screenshots/scan-card.png) |

</details>

## 下载与使用

1. 到 [Releases](https://github.com/Nexservermc/NexRestore/releases) 下载 `NexRestore-0.2.exe`（单文件，无需安装）。
2. 双击运行，自动扫描桌面 / 文档 / 下载 / 常用安装目录；也可以点「添加程序」，或直接把启动器 exe 拖进窗口。
3. 选中启动器 → 点「恢复所选」→ 按三步弹窗选择操作 → 开始执行。
4. 想撤销：同样的位置选「还原所选」。

> 操作前请先退出启动器。PCL 的自动更新会在恢复时被一并停用 —— 如需升级，请手动下载新版后重新运行 NexRestore。PCL CE 自更新会用官方文件覆盖，需要重新绕过。

## 命令行

```powershell
# PCL 2.99.x
NexRestore-0.2.exe --inspect  "<PCL.exe>"   # 只读检查
NexRestore-0.2.exe --enable   "<PCL.exe>"   # 恢复下载功能（自动备份）
NexRestore-0.2.exe --restore  "<PCL.exe>"   # 还原到操作前

# PCL CE
NexRestore-0.2.exe --ce-inspect "<PCL CE.exe>"
NexRestore-0.2.exe --ce-enable  "<PCL CE.exe>"
NexRestore-0.2.exe --ce-restore "<PCL CE.exe>"

# 只读诊断
NexRestore-0.2.exe --il "<PCL.exe>" ModSecret HasDeveloperKey 0   # 导出方法 IL
NexRestore-0.2.exe --scan ["<目录>"]                              # 打印真实目录计数

# 通用：把结果写到文件
NexRestore-0.2.exe --inspect "<PCL.exe>" --report result.txt
```

## 构建与自检

需要 .NET Framework 4.x（系统自带 `csc.exe`，C# 5）。首次构建会从 NuGet 拉 Mono.Cecil 0.11.6 并内嵌；`src/ui/Pcl.xaml` 会作为嵌入资源打进 exe。

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build.ps1
# 产物：release\NexRestore-0.2.exe
```

离屏渲染各状态为 PNG，用来核对布局与主题：

```powershell
release\NexRestore-0.2.exe --shots .\shots
```

目录结构：

```
assets/     Logo、图标（背景为纯色渐变，两张背景图不再打包）
scripts/    build.ps1（编译、嵌入 XAML 与 Cecil）、make-icon.ps1
src/ui/     Pcl.xaml（PCL 式资源字典：隐式样式 / 控件模板 / 进度条模板）
src/        Theme（三层设计令牌、双主题、圆形扩散、弹性动画）
            UiKit（组件工厂 / 下拉框 / 主题开关）、PclControls（MyButton / MyCard）
            Widgets（居中弹窗 / 真实进度扫描条）、MainWindow
            Patcher（PCL：7 项补丁 / 版本自适应 / 自动更新拦截）
            CePatcher、LauncherDiscovery / LauncherActions
docs/       截图与发行说明
```

## 合规提示

- PCL CE 的区域限制是上游出于面向中国大陆的合规与授权考虑加入的（上游 issue #3673 / #3676），本工具仅在你自己的机器上改写这一个判断。
- 请只在你拥有或获授权的启动器与游戏环境中使用；**对外分发「绕过版」可能违反 Minecraft 在中国的区域授权条款或相关法律**，后果由使用者自行承担。
- 本工具不提供、不托管任何游戏本体、启动器程序或下载源，也不包含任何破解、破解补丁或账号数据。
- 修改程序文件存在风险，请先退出启动器并保留备份。

## 代码来源与致谢

本项目参考了以下四个开源项目，感谢原作者：

| 项目 | 作者 | 用到的部分 |
| --- | --- | --- |
| [PCL](https://github.com/Meloong-Git/PCL) | 龙腾猫跃 | UI 视觉语言与控件组织方式：标题栏内嵌标签、卡片布局、按钮 / 进度条的模板思路。本项目不是 PCL 的修改版，与其官方无关；仅按其在库内《合理使用指南》的要求署名。 |
| [PCL-Helper](https://github.com/Turing-Mirror/PCL-Helper) | Turing Mirror Software / 图灵镜 | PCL 2.99 的 IL 改写（下载入口、整合包分派与安装、资源安装、版本修改卡片）、启动器识别与目录扫描的基础实现。原项目为 MIT，许可全文保留在 [NOTICE](NOTICE)。 |
| [PCL-CE-ChinaCheck-Bypass](https://github.com/NeverGonnaY0uUp/PCL-CE-ChinaCheck-Bypass) | NeverGonnaY0uUp | PCL CE 单文件 bundle 的定位思路（apphost 签名 → header → manifest → 内嵌 `PCL.Core.dll`）与 `RegionAssessment.get_IsRestricted` 的 3 字节补丁方案。本项目用 Mono.Cecil + 手工 PE 节表映射重新实现，并接进图形界面与备份 / 还原流程。 |
| [Campfire](https://github.com/Xocio/Campfire) | Xocio | 用「类型 / 方法名 + IL 形状」定位 PCL2 补丁点、写前结构校验与写后复核的方案。本项目的 PCL 补丁表据此重写，使 2.99.0 / 2.99.1 / 2.99.1.1 都能处理；Campfire 为 GPL-3.0，本项目只参考思路、未复制代码。 |

四个上游项目彼此独立，本项目与其作者无隶属关系，也不代表他们的立场；界面中不展示上游名称，署名仅在本文件与 [NOTICE](NOTICE) 中保留。

## 许可证

- 代码以 [Apache License 2.0](LICENSE) 发布，© 2026 Nexservermc。
- PCL、PCL CE、HMCL 均为其各自作者的作品，本项目与它们及 Mojang Studios、Microsoft 均无关联。
