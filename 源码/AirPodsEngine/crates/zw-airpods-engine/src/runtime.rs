//! 掌外自研直连引擎的轻量运行时状态（不注册 SCM 服务，完全由掌外按需拉起）。
use std::sync::atomic::{AtomicBool, Ordering};

static HCI_READY: AtomicBool = AtomicBool::new(false);

pub fn begin_epoch() {
    HCI_READY.store(false, Ordering::Release);
}

pub fn hci_ready() -> bool {
    HCI_READY.load(Ordering::Acquire)
}

fn successful_command(event: &[u8]) -> bool {
    event.len() >= 6
        && event[0] == 0x0e
        && event[1] >= 4
        && event.len() >= usize::from(event[1]) + 2
        && event[5] == 0
}

pub fn observe_event(event: &[u8]) {
    if !hci_ready() && successful_command(event) {
        HCI_READY.store(true, Ordering::Release);
    }
}

/// 保留参考实现的 epoch 完成标记接口（本引擎不向 SCM 上报）。
pub fn attached() {}