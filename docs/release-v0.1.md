# NexRestore 0.1

给 PCL、PCL CE 和 HMCL 补回「下载 / 安装」能力的小工具。单文件运行，毛玻璃界面，深色与浅色双主题。

**下载**：`NexRestore-0.1.exe`（约 6.9 MB，双击即用）· Windows 10 / 11 · 需要 .NET Framework 4.x（系统自带）

## 这一版能做什么

- **PCL 2.99**：恢复被关掉的下载 / 安装入口，改动前自动备份，还原时按 SHA256 双向校验
- **PCL CE**：绕过中国大陆区域限制（安装、下载、补全、整合包不再被拦），只改 3 个原始字节，元数据与 bundle 布局不动，同样支持备份与还原
- **HMCL**：用子进程级 `HMCL_JAVA_OPTS` 启动，不改程序本体
- 批量选择、检查状态、启动启动器，支持把 exe 拖进窗口

## 界面

- 1120×630（16:9）圆角窗口，毛玻璃半透明面板
- 深色 / 浅色主题，切换时从开关位置圆形扩散，反向原路收回
- 扫描计时小条：离开页面后横向撑开成悬浮胶囊显示剩余时间，点击展开操作卡片，闲置自动收回
- 分步底部弹窗：内容横向滑动、高度平滑过渡；未选启动器时输入框轻晃、边框变红、提示从下方滑入

## 使用提示

1. 先退出启动器再操作。
2. 备份与校验记录（`*.nexrestore*.bak` / `*.json`）请和启动器一起保存。
3. PCL CE 自更新会用官方文件覆盖，需要重新绕过。

## 已知限制

- 仅验证 PCL 2.99.0.0 与当前 CI 构建的 PCL CE；其他版本会先做结构校验，不通过就拒绝执行，不会写坏文件。
- PCL CE 若启用 `EnableCompressionInSingleFile`（内嵌 DLL 压缩存储）会被拒绝。
- Windows 10 的窗口圆角是系统级 1 位裁剪，放大看边缘有轻微锯齿。

## 代码来源

- [PCL-Helper](https://github.com/Turing-Mirror/PCL-Helper)（Turing Mirror Software / 图灵镜，MIT）：PCL 的 IL 改写与启动器识别基础实现
- [PCL-CE-ChinaCheck-Bypass](https://github.com/NeverGonnaY0uUp/PCL-CE-ChinaCheck-Bypass)（NeverGonnaY0uUp）：PCL CE 单文件 bundle 定位与 3 字节补丁方案

本项目在其基础上重写了工程结构、全部界面，并补充了 PCL CE 支持。完整署名见仓库根目录 `NOTICE`。

## 合规提示

区域限制是上游出于面向中国大陆的合规与授权考虑加入的，请只在你拥有或获授权的环境中使用；对外分发「绕过版」可能违反相关条款，后果自负。

---

完整说明见 [README](https://github.com/Nexservermc/NexRestore#readme)。
