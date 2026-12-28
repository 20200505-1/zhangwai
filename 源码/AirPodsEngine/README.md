# 掌外 AirPods 直连引擎（zw-airpods-engine）

掌外 ZhangwaiHub 自研的 AirPods 直连控制引擎（v1.1.0）：**不注册 Windows 服务、不依赖 `airpods-hci-service` 或其它桥接软件**，由掌外按需启动并在退出时自动还原原厂蓝牙驱动。

## 体验优化（v1.1.0）

- **无控制台/无黑框**：可执行文件为 Windows GUI 子系统（`windows_subsystem = "windows"`），由掌外按需任务或隐藏宿主拉起时不会弹出命令框；被掌外调用时通过继承的 stdout 管道返回 JSON。
- **按需启动、无常驻服务**：不注册任何常驻服务；掌外只在用户点击「启用 AirPods 控制」并确认蓝牙接管提示后，才通过按需任务启动隐藏宿主，退出/停止时立即退出并还原驱动。
- **异常安全**：panic hook 与看门狗都会卸载 USB/IP 并还原原厂蓝牙驱动，避免适配器停留在 WinUSB 状态。
- **不认错耳机**：`--target-addr` 按卡片蓝牙地址锁定目标 AirPods；若目标不在场不会误控另一副 AirPods（`target_found` 字段明确标记）。
- **独立插件按需安装（v18.38）**：引擎不再随基础包放在 `掌外\AirPodsEngine`，而是作为 `apple-airpods` 插件包（`plugins-repo\apple-airpods-1.1.0.zip`，约 0.36 MB）分发；掌外识别到 AirPods 后在后台下载并安装到 `plugins\apple-airpods\`（只安装插件，不自动接管蓝牙）；旧版 `AirPodsEngine` 目录首次启动会自动迁移。
- **精简体积（v18.37.1）**：不再携带 25 MB 的 usbip-win2 安装包；首次在未安装 usbip-win2 的电脑启用时，掌外自动从 GitHub 官方 Release（镜像加速 + 官方直连回退）下载 `USBip-0.9.8.1-x64.exe` 到 `D:\Software\USBip`，校验 SHA-256 后静默安装，安装成功后自动清理安装包与 `Program Files\USBip` 下的 `.pdb` 调试符号（约 18.6 MB）。

## 原理

Windows 用户态 Winsock 不开放经典蓝牙 L2CAP PSM 0x1001，因此引擎沿用并重写了 MIT 参考工程
[Gumko/airpods-native-win](https://github.com/Gumko/airpods-native-win) 的内核旁路思路：

1. 将 USB 蓝牙适配器临时绑定到系统自带 `winusb.inf`（Secure Boot 保持开启，无需 Test Mode）；
2. 引擎本地 `127.0.0.1:3240` 以 USB/IP 协议导出该适配器；
3. 通过官方签名的 `usbip-win2`（BSD-2-Clause）挂载回系统，由 Windows 原生蓝牙栈继续工作；
4. 在 L2CAP 层注入私有本地 CID `0x7F01`，仅拦截已配对目标 AirPods ACL 上的 PSM `0x1001` 信令，
   建立 AAP 通道；其它蓝牙设备与 A2DP 音频原样放行；
5. 通过命名管道 `\\.\pipe\zw-airpods-v1` 与掌外通信（JSON 行：`status` / `send_aap` / `set_safe_mode` / `aap_frame`）；
6. 3 次异常退出看门狗、正常退出、父进程退出（`--parent-pid`）或收到 `%LOCALAPPDATA%\ZhangwaiHub\airpods-stop.request`
   时，都会自动卸载 USB/IP 并恢复 OEM 蓝牙驱动。

首次使用且系统尚未安装 usbip-win2 时，掌外设置页的「启用 AirPods 控制」会在确认蓝牙接管提示后自动下载官方 `USBip-0.9.8.1-x64.exe`（约 25 MB，放到 `D:\Software\USBip`，SHA-256 `38CAD6D4432B52D5BB9409D9AD03B72FDFFC4ADA4CD3A48FBECA1A2752A8518A`）、提权静默安装并清理安装包与 PDB；系统已安装过 usbip-win2 的电脑（如本机）不会触发下载。也可手动下载放到 `D:\Software\USBip\USBip-0.9.8.1-x64.exe` 后重试。

## 命令行

```
zw-airpods-engine --run-console [--auto-takeover] [--parent-pid PID] [--target-addr HEX] [--pcap FILE]
zw-airpods-engine --parent-pid PID       等价于 --run-console --auto-takeover
zw-airpods-engine --status [--target-addr HEX]       只读状态文本
zw-airpods-engine --status-json [--target-addr HEX]  供掌外 UI 解析的 JSON 状态
zw-airpods-engine --selftest             协议与十六进制回环自检
zw-airpods-engine --reconnect-audio      请求 Windows 蓝牙回连 AirPods A2DP（用户态，无需管理员）
zw-airpods-engine --disconnect-audio     请求 Windows 蓝牙断开 AirPods A2DP（用户态，无需管理员）
zw-airpods-engine --bind-winusb          手动接管适配器到 WinUSB（管理员）
zw-airpods-engine --restore-bluetooth    紧急恢复原厂蓝牙驱动（管理员）

`--target-addr HEX`：仅选择该经典蓝牙地址的 AirPods（例如 `40B3FA64A4B0`）。掌外打开哪张 AirPods 设置页就传入哪张卡片的蓝牙地址，
避免同时配对多副 AirPods 时误选已连接的另一副。
```

## 目录结构

- `Cargo.toml`：Rust workspace（`airpods-protocol` + `zw-airpods-engine`）
- `crates/airpods-protocol/`：AAP / BLE / 状态协议模块（源自 Gumko/airpods-native-win，MIT；管道名改为 `zw-airpods-v1`）
- `crates/zw-airpods-engine/`：引擎主体（L2CAP 中间人、USB/IP 导出、WinUSB 主机、看门狗、IPC、PnP 发现、中文状态 CLI）
  - 去掉参考工程的 SCM 服务注册与 `airpods-audio` 依赖
  - `audio_ctl.rs`：仅供内部使用的 CoreAudio `KSPROPSETID_BtAudio` 单次连接/断开（移植自参考工程 coreaudio.rs，MIT）；
    接管前一次性释放全部蓝牙音频渲染端点（A2DP / HFP）句柄，避免 Windows 要求重启；引擎上线后由掌外调用 `--reconnect-audio` 触发回连
  - 新增 `--target-addr`、`--parent-pid`、`--status-json`、`--selftest`、`--reconnect-audio`、`--disconnect-audio`、`stop.request` 停止请求、`%ProgramData%\ZW-AirPods` 状态目录

## 构建（本机工具链固定在 D:\Software\Rust）

```powershell
$env:RUSTUP_HOME='D:\Software\Rust\rustup'
$env:CARGO_HOME='D:\Software\Rust\cargo'
$env:CARGO_TARGET_DIR='D:\Software\Rust\target\airpods-engine'
$env:Path='D:\Software\Rust\cargo\bin;D:\Software\Rust\w64devkit\bin;' + $env:Path
Set-Location '源码\AirPodsEngine'
cargo test --workspace        # 38 项测试
cargo build --release
# 或直接运行构建脚本：自动测试、编译并复制 zw-airpods-engine.exe 到 dist\AirPodsEngine\
pwsh -NoProfile -File .\build.ps1
# 再回到项目根执行 源码\build-plugins.ps1，把 dist\AirPodsEngine 打进 掌外\plugins-repo\apple-airpods-1.1.0.zip
```

> 构建目录必须是纯 ASCII 路径（`CARGO_TARGET_DIR`），否则 MinGW 链接器会因中文路径解析失败。
> 若 GCC 16 的 w64devkit 缺少 `libgcc_eh.a`，可将 `libgcc.a` 复制为 `libgcc_eh.a`（GCC 16 已合并 EH 符号）。

## 测试边界

- 已通过：`cargo test --workspace`（38 项协议 / L2CAP / USB/IP / 看门狗 / PnP / IPC 测试）、`--selftest`、`--status-json`（含 `--target-addr 40B3FA64A4B0` 目标锁定）、PE 子系统校验为 GUI、掌外 `--selftest` 中 `[plugin] ensureApple=True detectOk=True` 与 `[airpods-engine] inPlugin=True legacyBundledGone=True ok=True`（自检会实际走插件迁移/按需安装流程）；已实测旧版 `AirPodsEngine` 目录迁移、无插件时自动从本地插件仓库安装、以及经临时本机 HTTP 仓库模拟远程索引/下载/SHA 校验安装（测试后已恢复配置，未上传到任何网站）。
- 需管理员权限与真实 AirPods 联调：WinUSB 驱动接管、usbip-win2 挂载、真实耳机 AAP 控制。未在非管理员会话或 AirPods 未连接时伪造成功。
- 不支持的适配器：MediaTek `13D3:3563`（与参考工程一致，仅 BLE 电量）；其余需支持 USB/IP 导出的 USB 蓝牙（Intel `8087:0036` 实测可识别）。