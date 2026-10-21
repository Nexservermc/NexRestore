# NexRestore

> 为 PCL、PCL CE 与 HMCL 恢复「下载 / 安装」能力的小工具。单文件运行，毛玻璃界面，深色与浅色双主题。

![version](https://img.shields.io/badge/version-0.1-5B8DFF?style=flat-square)
![license](https://img.shields.io/badge/license-Apache--2.0-blue?style=flat-square)
![platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-0078D4?style=flat-square)
![runtime](https://img.shields.io/badge/.NET%20Framework-4.x-512BD4?style=flat-square)

![主界面（深色）](docs/screenshots/main-dark.png)

## 它能做什么

- **PCL 2.99**：解除内置的 MC 下载限制，恢复「安装 / 下载 / 补全」入口；改动前自动备份，还原按 SHA256 双向核对，文件被别人改过就不覆盖。
- **PCL CE**：绕过中国大陆区域限制 —— 在 .NET 单文件 bundle 中定位内嵌的 `PCL.Core.dll`，把 `PCL.Core.App.Region.RegionAssessment::get_IsRestricted` 改成恒为 `false`（只改 3 个原始字节，元数据与 bundle 布局完全不动），安装、下载、补全、整合包都不再被拦。
- **HMCL**：不碰程序文件，用子进程级 `HMCL_JAVA_OPTS` 启动。

三者的备份、校验记录都放在启动器同目录，随启动器一起保存即可。

## 界面

- 默认 1120×630（16:9，缩放保持比例），窗口圆角，面板统一毛玻璃半透明
- 右上角太阳 / 月亮切主题；切换时新主题从开关位置**圆形扩散**铺满窗口，反向切换原路收回
- 扫描时页面顶部有计时小条；离开页面后计时条横向撑开成悬浮胶囊显示剩余时间，点一下展开操作卡片，闲置数秒自动收回
- 分步底部弹窗：内容横向滑动切换，高度随内容平滑过渡；未选启动器就点「恢复」会校验（输入框轻晃、边框变红、提示从下方滑入，改好后自动收起）
- 自绘下拉框：展开时列表以当前选中项为中心对齐，空列表贴在输入框下方不遮挡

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

1. 到 [Releases](https://github.com/Nexservermc/NexRestore/releases) 下载 `NexRestore-0.1.exe`（单文件，无需安装，也不需要 .NET 运行时以外的任何依赖）。
2. 双击运行，自动扫描桌面 / 文档 / 下载 / 常用安装目录，也可以点「添加程序」或直接把启动器 exe 拖进窗口。
3. 选中启动器 → 点「恢复所选」→ 按三步弹窗选择操作 → 开始执行。
4. 想撤销：同样的位置选「还原所选」。

> 操作前请先退出启动器。PCL CE 自更新会用官方文件覆盖，需要重新绕过。

## 命令行

```powershell
# PCL 2.99
NexRestore-0.1.exe --inspect  "<PCL.exe>"   # 只读检查
NexRestore-0.1.exe --enable   "<PCL.exe>"   # 恢复下载功能（自动备份）
NexRestore-0.1.exe --restore  "<PCL.exe>"   # 还原

# PCL CE
NexRestore-0.1.exe --ce-inspect "<PCL CE.exe>"
NexRestore-0.1.exe --ce-enable  "<PCL CE.exe>"
NexRestore-0.1.exe --ce-restore "<PCL CE.exe>"

# 通用：把结果写到文件
... --report result.txt
```

## 构建

需要 .NET Framework 4.x（系统自带 `csc.exe`，C# 5）。首次构建会从 NuGet 拉 Mono.Cecil 0.11.6 并内嵌。

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build.ps1
# 产物：release\NexRestore-0.1.exe
```

界面自检（离屏渲染各状态为 PNG，不弹窗、不抢鼠标）：

```powershell
release\NexRestore-0.1.exe --shots .\shots
```

目录结构：

```
assets/     深浅两张背景、Logo、图标
scripts/    build.ps1（编译）、make-icon.ps1（生成 ico）
src/        Theme（调色板 + 圆形扩散）、UiKit（样式 / 下拉框 / 主题开关）
            Widgets（底部弹窗 / 扫描计时）、MainWindow
            Patcher（PCL）、CePatcher（PCL CE）、LauncherDiscovery / LauncherActions
docs/       截图与发行说明
```

## 合规提示

- PCL CE 的区域限制是上游出于面向中国大陆的合规与授权考虑加入的（上游 issue #3673 / #3676），本工具仅在你自己的机器上改写这一个判断。
- 请只在你拥有或获授权的启动器与游戏环境中使用；**对外分发「绕过版」可能违反 Minecraft 在中国的区域授权条款或相关法律**，后果由使用者自行承担。
- 本工具不提供、不托管任何游戏本体、启动器程序或下载源，也不包含任何破解、破解补丁或账号数据。
- 修改程序文件存在风险，请先退出启动器并保留备份。

## 代码来源与致谢

本项目是在两份开源代码的基础上重写而来，感谢原作者：

| 项目 | 作者 | 用到的部分 |
| --- | --- | --- |
| [PCL-Helper](https://github.com/Turing-Mirror/PCL-Helper) | Turing Mirror Software / 图灵镜 | PCL 2.99 的 IL 定位与改写（下载入口、整合包分派与安装、资源安装、版本修改卡片）、启动器识别与目录扫描的基础实现。本项目在其基础上重构了工程结构、重写了全部界面并补上 PCL CE 支持。原项目为 MIT，许可全文保留在 [NOTICE](NOTICE)。 |
| [PCL-CE-ChinaCheck-Bypass](https://github.com/NeverGonnaY0uUp/PCL-CE-ChinaCheck-Bypass) | NeverGonnaY0uUp | PCL CE 单文件 bundle 的定位思路（apphost 32 字节签名 → header → manifest → 内嵌 `PCL.Core.dll`）与 `RegionAssessment.get_IsRestricted` 的 3 字节补丁方案（IL 改 `ldc.i4.0; ret` + 方法头 CodeSize 压到 2）。本项目用 Mono.Cecil + 手工 PE 节表映射重新实现，并集成为图形界面的操作项与备份/还原流程。 |

两个上游项目彼此独立，本项目与其作者无隶属关系，也不代表他们的立场；界面中不展示上游名称，署名仅在本文件与 [NOTICE](NOTICE) 中保留。

## 许可证

- 代码以 [Apache License 2.0](LICENSE) 发布，© 2026 Nexservermc。
- PCL、PCL CE、HMCL 均为其各自作者的作品，本项目与它们及 Mojang Studios、Microsoft 均无关联。
