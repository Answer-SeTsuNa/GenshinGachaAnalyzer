# 安装向导资源

欢迎页与完成页使用 `WizardPortrait.bmp`。侧栏以木偶主题的深色背景、星芒与金色圆弧衬托 `GenshinGachaAnalyzer.WinUI/Resources/Themes/Sandrone.png` 原立绘。输出为 480 × 918 的 24 位 BMP。内页直接使用应用的 `App.rounded.png`。

安装程序使用 `Setup.ico`，由应用的 `AppIcon.png` 和下载角标组成，含 16 到 256 像素的 11 个尺寸。主程序与它的快捷方式继续使用原图标。

在已有主题资源的 Windows 工作区执行 `pwsh -File scripts/Create-InstallerAssets.ps1` 即可重新生成侧栏和安装图标。日常构建直接使用此处的成品。

图像版权归各自权利人所有，不适用项目代码的 MIT 许可。
