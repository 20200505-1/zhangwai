# 掌外 ZhangwaiHub

**Windows 10 / 11 绿色免安装的外设电量、设备控制与桌面体验工具。**

掌外把多品牌外设电量与控制、按需插件市场、自研任务栏透明引擎、任务栏歌词与灵动岛面板、外观自定义和缓存清理，集中在一个浅色液态玻璃风格的托盘工具里。无广告、无强制登录，配置与数据保存在本机程序目录的 `data` 文件夹。

- 官网：<https://20200505-1.github.io/zhangwai/>
- 下载：<https://github.com/20200505-1/zhangwai/releases/latest> ｜ <https://gitee.com/MrZhaoik/zhangwai/releases/download/v1.0.0/ZhangwaiHub-v1.0.0.zip>
- 问题反馈：<https://github.com/20200505-1/zhangwai/issues> ｜ <https://gitee.com/MrZhaoik/zhangwai/issues>
- 当前版本：**v1.0.0**（2026-12-28）

## 下载与升级

1. 从 [GitHub Releases](https://github.com/20200505-1/zhangwai/releases/latest) 或 [Gitee Releases](https://gitee.com/MrZhaoik/zhangwai/releases/latest) 下载 `ZhangwaiHub-v1.0.0.zip`。
2. 解压到任意目录，运行 `掌外.exe` 即可，无需安装。
3. 升级时用新包覆盖程序文件；`data` 目录中的配置、设备资料、已安装插件与已接收文件保持不变。

Windows 10 / 11（x64），依赖系统自带的 .NET Framework 4.x。

## v1.0.0 更新（首个公开版本）

- **版本号统一**：首个公开版本，内部迭代编号统一为对外版本号 `v1.0.0`。
- **关于掌外**：设置页底部新增「关于掌外」卡片，显示当前版本，提供「检查软件更新」「问题反馈」「访问官网」「GitHub」「Gitee」入口。
- **感谢捐赠**：关于卡片内附感谢说明与微信 / 支付宝二维码；二维码仅在软件内展示，官网不展示。
- **软件更新检查**：同时查询 GitHub / Gitee 最新 Release，比较版本号后提示；只在用户确认后打开发布页，不自动下载或替换运行中的程序。
- **设备连接弹窗提速**：监听 `WM_DEVICECHANGE` 并在用户空闲后恢复输入时唤醒 HID / 蓝牙轮询，弹窗由数秒缩短到百毫秒级。
- 保留任务栏透明、任务栏歌词、插件市场、优化清理等既有能力与配置。

完整记录见 [CHANGELOG.md](CHANGELOG.md) 与随包 `使用说明.txt`。

## 主要功能

- **统一外设中心**：蓝牙、2.4G 与系统电池信息集中展示，分项电量、低电量变色提醒、设备连接弹窗、历史电量趋势。
- **多品牌设备控制**：华为 FreeBuds（降噪 / 通透 / 三档强度 / 手势 / 空间音频等）、前行者 X87、华为星跃鼠标 GT、JBL Flip 6、索尼 WI-SP500、Apple AirPods（按需插件）等，按已验证能力开放，不伪造未验证功能。
- **插件市场**：显示插件安装状态、占用大小与外部依赖，可手动启动、删除与安装；连接新设备时自动匹配对应驱动插件。
  - Apple AirPods 控制插件：自研 Rust 直连引擎（WinUSB + usbip-win2 + L2CAP AAP），启用前确认并自动还原原厂驱动；usbip-win2 约 25 MB 按需下载。
  - JBL 便携音响品牌插件：39 款型号目录，Flip 6 支持音乐模式、自定义三频、Feedback Tone、PartyBoost 与系统音量。
  - 小度智能音箱品牌插件：29 款型号资料与局域网 DuerOS-Render 控制。
- **自研任务栏透明引擎**：内嵌透明引擎，多场景（桌面 / 有窗口 / 最大化等）、多种外观与透明度、颜色与系统托盘文字明暗自动适配。
- **任务栏歌词与灵动岛**：内嵌任务栏 / 沉浸任务栏 / Dock 栏 / 悬浮歌词四种模式；悬浮样式含透明歌词条、胶囊、灵动岛面板；播放控制、封面、逐字填充、超长歌词单向滚动；识别 QQ 音乐、酷狗音乐、酷我音乐、网易云音乐等系统媒体会话，兼容 LxMine 同源歌词与封面。
- **外观与优化清理**：主题色、液态玻璃界面、自定义背景图、设置页流畅过渡动画；一键清理歌词封面缓存、运行日志、临时残留与过期系统临时文件。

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
  Plugins/             JBL、小度等插件源码
  TaskbarEngine/       任务栏透明引擎源码
  donate_wechat.png / donate_alipay.png  关于卡片内嵌二维码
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

掌外为个人开发者作品，不代表任何厂商官方立场。掌外与华为、Apple、JBL、哈曼卡顿、小度、百度、索尼、前行者、罗技、雷蛇等品牌无隶属、合作、代理或背书关系；相关品牌名称、图标与商标归各自权利人所有。

功能与可控制项取决于具体设备型号、固件、连接方式与系统环境；未真机验证的专属控制不开放，部分型号仅显示电量或设备资料。系统媒体会话识别取决于播放器是否向 Windows 提供 SMTC 会话。

## 第三方组件与许可

本项目以 **GPL-3.0-only** 发布。AirPods 引擎参考 Gumko/airpods-native-win（MIT）；usbip-win2 为首次启用按需下载的官方安装包（BSD-2-Clause）；headsetcontrol / WirelessBattery 等组件遵循各自许可证。详细来源、许可证与改动说明见 [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt) 与源码目录内各 `LICENSE*` / `NOTICE*` 文件。

## 感谢支持

如果掌外帮到了你，欢迎点亮 Star、提交 Issue 或把好用的功能分享给需要的朋友。捐赠二维码仅在软件「设置 → 关于掌外」中展示，官网不展示任何收款码；每一份心意都会用于后续开发、设备测试与服务开销。