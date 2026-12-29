# 掌外 ZhangwaiHub

**Windows 10 / 11 绿色免安装的外设电量、设备控制与桌面体验工具。**

掌外把多品牌外设电量与控制、按需插件市场、自研任务栏透明引擎、任务栏歌词与灵动岛面板、外观自定义和缓存清理，集中在一个浅色液态玻璃风格的托盘工具里。无广告、无强制登录，配置与数据保存在本机程序目录的 `data` 文件夹。

- 官网：<https://20200505-1.github.io/zhangwai/>
- 下载：<https://github.com/20200505-1/zhangwai/releases/latest> ｜ <https://gitee.com/MrZhaoik/zhangwai/releases/download/v1.0.5/ZhangwaiHub-v1.0.5.zip>
- 问题反馈：<https://github.com/20200505-1/zhangwai/issues> ｜ <https://gitee.com/MrZhaoik/zhangwai/issues>
- 当前版本：**v1.0.5**（2026-12-29）

## 下载与升级

1. 从 [GitHub Releases](https://github.com/20200505-1/zhangwai/releases/latest) 或 [Gitee Releases](https://gitee.com/MrZhaoik/zhangwai/releases/latest) 下载 `ZhangwaiHub-v1.0.5.zip`。
2. 解压到任意目录，运行 `掌外.exe` 即可，无需安装。
3. 升级时用新包覆盖程序文件；`data` 目录中的配置、设备资料、已安装插件与已接收文件保持不变。

Windows 10 / 11（x64），依赖系统自带的 .NET Framework 4.x。

## v1.0.5 更新

- **问题反馈附带脱敏日志**：设置页「问题反馈」改为液态玻璃反馈窗口，填写问题描述后自动收集软件版本、系统环境、当前任务栏歌词 / 媒体会话状态、`poll.log` 末尾与关键错误行、崩溃记录、AirPods 引擎日志和配置摘要；自动隐藏用户名路径、MAC 地址、序列号、密码 / 令牌等敏感信息。
- **一键反馈**：点击「附带日志并提交到 GitHub」会复制完整脱敏反馈内容并打开预填标题与诊断摘要的新建 Issue；完整日志包保存到 `data\feedback\ZhangwaiHub-feedback-时间.zip`，可直接拖入 Issue 附件；也可单独复制反馈内容或保存完整日志包。日志包只在本机生成，是否上传由用户决定。
- **透明悬浮歌词点击 / 悬停修复**：背景不透明度设为 0 或使用透明歌词条时，悬浮歌词条与胶囊会铺设不可见的命中层，仍可悬停显示控制并点击暂停 / 播放、拖动，不再被 Windows 分层窗口穿透到任务栏。
- **QQ 音乐等平台适配**：读取 SMTC 专辑封面并优先用于悬浮歌词与弹窗；在线歌词按当前播放平台优先匹配 QQ 音乐 / 酷狗音乐 / 网易云音乐，支持「歌名 - 歌手」标题清洗、QQ 音乐多进程窗口唤起与媒体键回退，非 QQ 来源仍自动回退网易云 / LRCLIB。

## v1.0.4 更新

- **任务栏歌词清晰度**：内嵌媒体卡改用 GDI 提示字形整像素渲染并缓存，歌名与歌词统一 14.8px 半粗；浅色玻璃上增加文字区暗底渐变与单层柔影，已唱 `#60AAFF` / 未唱纯白分离裁剪，逐字高亮更清晰。
- **歌词实时同步与逐字高亮**：修正歌词与播放进度偏差，切句、逐字填充和进度条随播放实时推进；弹窗当前句同步逐字高亮，「翻译 / 下一句」开关即时生效。
- **液态玻璃迷你播放器**：点击任务栏内嵌卡弹出三行歌词播放器，支持进度条、播放控制、可调透明度与底边锚点弹簧动画；星标收藏本地持久化，并新增「我的收藏」面板。
- **通用外设发现**：新增 USB / 2.4G 耳机与通用 PnP 外接设备自动发现；无专用协议时如实展示资料与官方入口，不伪造电量。
- **西伯利亚 XIBERIA 品牌插件**：`xiberia-brand` v1.0.3 覆盖 36F9 / 10D6:4801 等型号，按型号匹配官方驱动，统一控制播放与麦克风。
- **兼容目录与网页驱动**：内置 BatteryHub / HeadsetControl 兼容参考与品牌官方入口；CROCIRIS HUB 键鼠优先匹配官方网页驱动。
- **设备资料与体验**：补齐 AirPods Pro 2（Lightning / USB-C）官方规格；蓝牙轮询 350ms，连接弹窗弹出 340ms / 缩回 240ms；设置页细节整理。

v1.0.0 首个公开版本记录见 [CHANGELOG.md](CHANGELOG.md) 与随包 `使用说明.txt`。

## 主要功能

- **统一外设中心**：蓝牙、2.4G、通用 USB 音频与系统即插即用外设集中发现，分项电量、低电量变色提醒、设备连接弹窗、历史电量趋势；无专用协议时如实展示资料与官方入口。
- **多品牌设备控制**：华为 FreeBuds（降噪 / 通透 / 三档强度 / 手势 / 空间音频等）、前行者 X87、华为星跃鼠标 GT、JBL Flip 6、索尼 WI-SP500、Apple AirPods（按需插件）、西伯利亚 XIBERIA（按需插件）等，按已验证能力开放，不伪造未验证功能。
- **插件市场**：显示插件安装状态、占用大小与外部依赖，可手动启动、删除与安装；连接新设备时自动匹配对应驱动插件。
  - Apple AirPods 控制插件：自研 Rust 直连引擎（WinUSB + usbip-win2 + L2CAP AAP），启用前确认并自动还原原厂驱动；usbip-win2 约 25 MB 按需下载。
  - JBL 便携音响品牌插件：39 款型号目录，Flip 6 支持音乐模式、自定义三频、Feedback Tone、PartyBoost 与系统音量。
  - 小度智能音箱品牌插件：29 款型号资料与局域网 DuerOS-Render 控制。
  - 西伯利亚 XIBERIA 品牌插件：覆盖 36F9、10D6:4801 等 USB / 2.4G 型号，按型号匹配标准版免驱 / X HUB / 旧版 7.1 驱动，统一控制播放音量与麦克风。
- **自研任务栏透明引擎**：内嵌透明引擎，多场景（桌面 / 有窗口 / 最大化等）、多种外观与透明度、颜色与系统托盘文字明暗自动适配。
- **任务栏歌词与灵动岛**：内嵌任务栏 / 沉浸任务栏 / Dock 栏 / 悬浮歌词四种模式；悬浮样式含透明歌词条、胶囊、灵动岛面板；播放控制、封面、逐字填充、超长歌词单向滚动；点击内嵌媒体卡弹出深色液态玻璃迷你播放器，支持三行歌词、进度条、可调透明度与本地收藏夹；识别 QQ 音乐、酷狗音乐、酷我音乐、网易云音乐等系统媒体会话，兼容 LxMine 同源歌词与封面。
- **驱动与兼容目录**：按具体 VID:PID 统一匹配网页驱动、品牌官方入口与 BatteryHub / HeadsetControl 同类软件兼容参考；不自动安装第三方程序。
- **外观与优化清理**：主题色、液态玻璃界面、自定义背景图、设置页流畅过渡动画；一键清理歌词封面缓存、运行日志、临时残留与过期系统临时文件。
- **问题反馈与诊断日志**：设置页「问题反馈」可填写描述并附带自动脱敏的运行日志、崩溃记录、当前媒体会话与系统环境；一键复制脱敏反馈并预填 GitHub Issue，支持保存完整日志 zip 包。

## 截图

| 主界面 | 华为 FreeBuds |
| --- | --- |
| ![主界面](docs/assets/app-main.png) | ![华为 FreeBuds](docs/assets/freebuds.png) |

部分截图使用演示或离线数据，仅用于功能展示，不代表真实设备读数。

## 仓库结构

```text
docs/                  官网静态页面（GitHub Pages）
源码/                  掌外 C# 主程序、构建脚本与各插件 / 引擎源码
  build.ps1            编译 掌外.exe（Windows 自带 csc.exe）
  build-plugins.ps1    构建按需插件包
  AppUpdateService.cs  软件版本检查（GitHub / Gitee Release）
  SettingsForm.cs      设置页（含「关于掌外」卡片）
  AirPodsEngine/       AirPods 直连引擎源码（Rust）
  Plugins/             JBL、小度、西伯利亚等插件源码
  XiberiaDevices.cs    西伯利亚 XIBERIA 型号与官方驱动策略
  CrocirisDevices.cs   CROCIRIS HUB 官方键鼠网页驱动目录
  CompatCatalog.cs     BatteryHub / HeadsetControl 兼容目录与品牌官方入口
  TaskbarEngine/       任务栏透明引擎源码
LICENSE                GPL-3.0-only
THIRD_PARTY_NOTICES.txt 第三方开源组件与参考项目声明
CHANGELOG.md           版本更新日志
```

## 构建

环境：Windows 10 / 11，PowerShell 7（或 Windows PowerShell），系统自带 .NET Framework 4.x 的 `csc.exe`；插件与引擎另有各自的构建脚本。

```powershell
# 编译主程序到 ..\掌外\掌外.exe
.\源码\build.ps1

# 构建插件包（可选）
.\源码\build-plugins.ps1
```

主程序自检：

```powershell
.\掌外\掌外.exe --selftest
```

自检结果写入 `%TEMP%\peripheral_battery_selftest.txt`，不会修改真实设备配置。

## 隐私与数据

- 配置、缓存、日志与设备资料保存在程序目录的 `data` 文件夹，不上传云端。
- 软件不收集个人账号信息；检查更新仅读取公开 Release 元数据。
- Apple 控制仅在用户确认后按需安装并临时接管蓝牙，停止或退出时自动还原原厂驱动。

## 免责声明

掌外为个人开发者作品，不代表任何厂商官方立场。掌外与华为、Apple、JBL、哈曼卡顿、小度、百度、索尼、前行者、西伯利亚、CROCIRIS、罗技、雷蛇等品牌无隶属、合作、代理或背书关系；相关品牌名称、图标与商标归各自权利人所有。

功能与可控制项取决于具体设备型号、固件、连接方式与系统环境；未真机验证的专属控制不开放，部分型号仅显示电量或设备资料。系统媒体会话识别取决于播放器是否向 Windows 提供 SMTC 会话。

## 第三方组件与许可

本项目以 **GPL-3.0-only** 发布。AirPods 引擎参考 Gumko/airpods-native-win（MIT）；usbip-win2 为首次启用按需下载的官方安装包（BSD-2-Clause）；headsetcontrol / WirelessBattery 等组件遵循各自许可证。详细来源、许可证与改动说明见 [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt) 与源码目录内各 `LICENSE*` / `NOTICE*` 文件。

## 感谢支持

如果掌外帮到了你，欢迎点亮 Star、提交 Issue 或把好用的功能分享给需要的朋友。捐赠二维码仅在软件「设置 → 关于掌外」中展示，官网不展示任何收款码；每一份心意都会用于后续开发、设备测试与服务开销。