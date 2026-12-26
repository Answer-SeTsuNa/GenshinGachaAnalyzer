# 角色主题取色

主按钮和侧栏选中项共用一组颜色。底色、文字根据明暗模式调整，保留五星金、四星紫和出金抽数的颜色含义。

下表中的坐标从原图左上角 (0, 0) 开始，以像素计。头像来自游戏内角色资源，原图在项目的 `GenshinGachaAnalyzer.WinUI/Resources/Items` 目录中。色值取自标注位置的单个像素，仅用于本工具的界面设计。

| 主题 | 主按钮 | 选中项细边 | 其他参考色 |
| --- | --- | --- | --- |
| 木偶 | [官方立绘](https://fastcdn.hoyoverse.com/content-v2/hk4e/164628/b7ac8ad4f04ac902fe72d21fea626b85_7160228098189552413.png)墨黑袖子 #252530 (1110,1050)，深色下改用象牙白 #F5EBD8 | 金饰 #C09F70 (1420,782) 调整为 #B99A64 | 发色 #B8A898 (1138,305)、茶杯 #FFF2E4 (775,609)、头饰阴影 #E6DFEE (1189,136) 用于背景调色 |
| 神里绫华 | [白鹭之庭](https://sdk.hoyoverse.com/upload/ann/2023/12/20/3cfe00ca48aff9adc4b6649840fe13f5_8346387720772218888.png)和服 #8DCEEF (604,200) | 同图绳结 #EA7C9C (504,329) | 同图深靛 #22255F (615,264) |
| 可莉 | [闪焰的驻足](https://sdk.hoyoverse.com/upload/ann/2023/06/20/2a24af6b85c4627d0872cc64ec10b3ff_8407076048862972639.jpg)外套 #C0300D (584,264) | 同图衣边 #F1F0DE (568,341) | 头像 10000029 帽檐 #3A211E (113,65) |
| 钟离 | 头像 10000030 领饰 #FFBF22 (126,217) | [陵薮市朝](https://sdk.hoyoverse.com/upload/ann/2025/11/04/146ff4ba52605431d0086cb5d18c1440_4528556376432618835_transformed.jpg)衣摆 #7C624B (469,303) | 同图衣襟 #24201D (537,200) |
| 芙芙（芙宁娜） | 头像 10000089 帽子 #4245B6 (110,15) | 同头像胸饰 #8CBDF7 (128,200) | [众水的颂诗](https://sdk.hoyoverse.com/upload/ann/2025/10/10/94deca2c72cc691053e64a9b54f25d32_5410749139626901271_transformed.jpg)外套 #10154C (635,178)，发色 #FCFDFF (613,75) |
| 牛牛（瓦雷莎） | 头像 10000111 发色 #FFB7BB (74,83) | [饫宴角戏](https://sdk.hoyoverse.com/upload/ann/2025/12/08/6204e5bbef0c15cc42fc0719ebe5a73a_21634477180572852_transformed.jpg)流苏 #2F797C (668,310) | 头像发饰 #7FE3D5 (185,72)，衣服 #363135 (144,251) |

六套主题的侧栏均采用原神官网电脑版角色立绘，每位角色分别适配常规窗口和矮窗口。折叠侧栏或缺少原画时显示应用图标。[立绘来源与 SHA256 清单](THEME_ASSETS.json)记录每张原图。运行 `scripts/Sync-OfficialThemeAssets.ps1` 可校验并补齐 `GenshinGachaAnalyzer.WinUI/Resources/Themes` 中的立绘。发布脚本会自动执行这一步。原图随程序分发，源码包不包含原图，程序运行时无需下载。

主导航参考芙芙启动器 1.7.3.0（`95ea844e`）的 `MainWindow.Navigation.cs` 和 `AccountPage.xaml`。侧栏保持固定，旧页在 300 毫秒内退场。木偶利用这段时间预先布局新页，等旧页退场且新页加载完成后再显示。新页从下方 40 个逻辑像素处上移，600 毫秒内减速到位。所有页面保持原尺寸，不缩放或回弹。总览与详情之间沿用芙芙祈愿分析的短过渡，上移 16 个逻辑像素，持续 320 毫秒。

连续点击时复用正在播放的退场动画，只显示最后选定的页面。如果在入场途中再次切换，退场缩短至 160 毫秒。关闭 Windows 动画后立即切换。复刻日历只创建可视区域及其附近的列表行。

运行 `scripts/Verify-Ui.ps1` 可生成六套明暗模式的配色图 `palettes.png`、常规和矮窗口的立绘对照图 `theme-headers.png`，并检查文字对比度、连续切页、日历滚动和详情往返。开启系统动画时还会保存退场、入场、上浮和停稳四个阶段的截图 `transition-exit.png`、`transition-start.png`、`transition.png` 和 `transition-end.png`。

原先选用女皇主题的本地设置会沿用冰蓝配色，显示为神里绫华。元素图标在本地随程序分发。

## 原图来源

- 冰：[cryo.b810caa.png](https://wiki.hoyolab.com/_nuxt/img/cryo.b810caa.png)
- 火：[pyro.2267e27.png](https://wiki.hoyolab.com/_nuxt/img/pyro.2267e27.png)
- 水：[hydro.3e969aa.png](https://wiki.hoyolab.com/_nuxt/img/hydro.3e969aa.png)
- 雷：[electro.be07020.png](https://wiki.hoyolab.com/_nuxt/img/electro.be07020.png)
- 岩：[geo.2498e06.png](https://wiki.hoyolab.com/_nuxt/img/geo.2498e06.png)

来源文件及 SHA256 保存于 Resources/Elements/sources.json。木偶参考[官网角色原画](https://genshin.hoyoverse.com/en/character/snezhnaya?char=15)及[官网角色介绍](https://genshin.hoyoverse.com/en/news/detail/165011)；其余角色信息可见[绫华](https://wiki.hoyolab.com/pc/genshin/entry/32)、[可莉](https://wiki.hoyolab.com/pc/genshin/entry/3457)、[钟离](https://wiki.hoyolab.com/pc/genshin/entry/3840)、[芙宁娜](https://wiki.hoyolab.com/pc/genshin/entry/4376)、[瓦雷莎](https://wiki.hoyolab.com/pc/genshin/entry/7488)。这次只改主题，未更新游戏卡池快照或改写抽卡记录。

## 材质与其他素材

- 亚克力材质参考 FufuLauncher 1.7.0.3 的背景分层；[原项目](https://github.com/CodeCubist/FufuLauncher)，MIT 全文见 FufuLauncher.LICENSE。
- [Microsoft DWM_SYSTEMBACKDROP_TYPE](https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/ne-dwmapi-dwm_systembackdrop_type)：Desktop Acrylic 需要 Windows 11 22621。
- 卡池图片、物品身份继续来自胡桃 Snap.Metadata；来源和许可证见 THIRD_PARTY_NOTICES.md。
- 应用图标由作者提供，正式资源为 AppIcon.png 与多尺寸 App.ico。

原神元素图标、其他游戏美术与角色名的权利归米哈游 / HoYoverse 或对应原权利人。MIT 只覆盖本项目代码，不自动授予素材权利；没有把官方图标标为本项目原创或 MIT 素材。
