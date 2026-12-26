# 木偶祈愿分析 · WinUI 3 正式版

当前仓库只保留 WinUI 3 程序。它继续使用原有的数据目录、`settings.json` 与本机登录目录，不自动复制、清空或迁移旧数据库。

## 构建与发布

在 Windows x64 上使用 .NET 10 SDK，执行 `./scripts/Publish-WinUI.ps1`。脚本先运行 Release 编译与 Core 测试（官方 xUnit 进程内执行器），再发布到 `artifacts/publish/v<版本>-winui-x64`，入口为 `GenshinGachaAnalyzer.WinUI.exe`，移动时需保留整个目录。

## 数据位置

正式版使用：

- 档案：`%APPDATA%\GenshinGachaAnalyzer\gacha.db`（商店版为 `%USERPROFILE%\木偶祈愿档案`）
- 设置：同目录 `settings.json`（主题、明暗、UID 隐藏、游戏路径）
- 本机登录：`%LOCALAPPDATA%\GenshinGachaAnalyzer\desktop-sessions`（按 UID 用当前 Windows 用户的 DPAPI 加密）
- 备份与日志：数据目录下 `backups/`、`logs/`、`catalog/snapshot.json`

首次启动没有账号时显示内存中的演示档案，不写入磁盘。选择 UID、导入 UIGF 或从游戏 / 米游社获取后才写入正式档案。

## 隔离验收

验收只在新建的空目录与合成档案上运行，不读取或修改真实 AppData。运行前设置进程环境变量 `MARIONETTE_DISPLAY` 为该屏工作区左上角物理坐标（格式 `x,y`），`MARIONETTE_VERIFY` 为新的空目录绝对路径，并把 `GenshinGachaAnalyzer.Tests/Fixtures/synthetic-ui-v4.1.json` 复制为该目录内的 `input.json`。验收会在该目录下创建 `isolated` 数据目录，检查页面与主题、共用 settings、UID 隐藏、UIGF 往返、账号切换、备份、清空隔离和测试授权保存与移除，结束时写入 `ok.txt`。启动日常版本时不传入验收目录；若验收目录指向真实数据目录或已含 `gacha.db`，程序拒绝启动。

## 当前已知边界

米游社官方账号网页登录、部分多账号批量同步的错误重试、整库恢复向导、个人壁纸与界面缩放、自动升级渠道，以及导入导出高级选项仍按 WinUI 版本计划继续补齐。开发者日志当前使用弹层查看。
