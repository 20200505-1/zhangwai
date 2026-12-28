//! 掌外 AirPods 直连引擎（v1.1.0）。
//!
//! 引擎的可执行入口与全部实现位于 `src/main.rs`：以 Windows GUI 子系统构建，
//! 由掌外按需通过隐藏宿主任务启动，不分配控制台窗口、不注册 Windows 服务。
//! 此文件仅保留为 Cargo 库目标占位，不再编译旧版 DLL 导出（旧 ZwAap/AirPodsNative.dll 路线已废弃）。