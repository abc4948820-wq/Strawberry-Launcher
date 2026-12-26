//! 隧道限流：带宽用的异步令牌桶，以及按认证等级划分的限制策略。
//!
//! 令牌桶按字节计：每发送/接收 1 字节消耗 1 个令牌，令牌按 `rate`（字节/秒）
//! 匀速补充，最多积攒 `burst` 个（即允许的突发上限）。`acquire(n)` 在额度不足时
//! 会异步等待，可以直接配合 tokio 的异步转发循环使用。

use std::sync::Mutex;
use std::time::Duration;

use tokio::time::{Instant, sleep};

use crate::hongshi_auth::AuthLevel;

/// 异步令牌桶（线程安全，可跨任务共享）。
pub struct TokenBucket {
    /// 令牌补充速率（字节/秒）。
    rate: f64,
    /// 令牌容量上限（字节），即单次突发上限。
    capacity: f64,
    state: Mutex<State>,
}

/// 令牌桶内部状态。
struct State {
    /// 当前可用令牌数（字节）。
    tokens: f64,
    /// 上次补充令牌的时间。
    last_refill: Instant,
}

impl TokenBucket {
    /// 创建令牌桶。
    ///
    /// - `rate`：每秒补充的字节数；
    /// - `burst`：桶容量（字节），决定允许的最大突发量。
    pub fn new(rate: u64, burst: u64) -> Self {
        assert!(rate > 0, "rate must be positive");
        assert!(burst > 0, "burst must be positive");
        Self {
            rate: rate as f64,
            capacity: burst as f64,
            state: Mutex::new(State {
                tokens: burst as f64,
                last_refill: Instant::now(),
            }),
        }
    }

    /// 按过去的时间补充令牌。调用方需持有 `state` 锁。
    fn refill(&self, state: &mut State) {
        let now = Instant::now();
        let elapsed = now.duration_since(state.last_refill).as_secs_f64();
        if elapsed > 0.0 {
            state.tokens = (state.tokens + elapsed * self.rate).min(self.capacity);
            state.last_refill = now;
        }
    }

    /// 申请 `n` 字节的发送额度；额度不足时异步等待。
    ///
    /// 约定 `n <= burst`（转发时读缓冲远小于桶容量即可满足）。
    pub async fn acquire(&self, n: usize) {
        assert!(n > 0, "cannot acquire zero tokens");
        loop {
            let wait = {
                let mut state = self.state.lock().expect("token bucket lock poisoned");
                self.refill(&mut state);
                let need = n as f64;
                if state.tokens >= need {
                    state.tokens -= need;
                    return;
                }
                Duration::from_secs_f64((need - state.tokens) / self.rate)
            };
            sleep(wait).await;
        }
    }

    /// 当前可用令牌数（观测/测试用）。
    pub fn available(&self) -> f64 {
        let mut state = self.state.lock().expect("token bucket lock poisoned");
        self.refill(&mut state);
        state.tokens
    }
}

/// 单个隧道在某个认证等级下的限制策略。
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct TunnelLimits {
    /// 单向带宽上限（字节/秒）。
    pub bandwidth: u64,
    /// 单次隧道最长存活时间。
    pub lifetime: Duration,
}

impl TunnelLimits {
    /// 未验证用户：640 KiB/s（≈5 Mbps）、单次最长 2 小时。
    pub const NORMAL: Self = Self {
        bandwidth: 640 * 1024,
        lifetime: Duration::from_secs(2 * 60 * 60),
    };

    /// 已验证用户：1280 KiB/s（≈10 Mbps）、单次最长 6 小时。
    pub const VERIFY: Self = Self {
        bandwidth: 1280 * 1024,
        lifetime: Duration::from_secs(6 * 60 * 60),
    };

    /// 按认证等级取限制。
    pub fn for_level(level: AuthLevel) -> Self {
        match level {
            AuthLevel::Normal => Self::NORMAL,
            AuthLevel::Verify => Self::VERIFY,
        }
    }

    /// 令牌桶突发容量：半秒带宽。
    pub fn burst_bytes(&self) -> u64 {
        self.bandwidth / 2
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[tokio::test(start_paused = true)]
    async fn allows_initial_burst_without_waiting() {
        let bucket = TokenBucket::new(1_000, 1_000);
        let start = Instant::now();
        bucket.acquire(1_000).await;
        assert_eq!(start.elapsed(), Duration::ZERO);
    }

    #[tokio::test(start_paused = true)]
    async fn waits_for_refill() {
        let bucket = TokenBucket::new(1_000, 1_000);
        bucket.acquire(1_000).await;
        let start = Instant::now();
        bucket.acquire(1_000).await;
        assert!(
            start.elapsed() >= Duration::from_millis(999),
            "elapsed={:?}",
            start.elapsed()
        );
    }

    #[tokio::test(start_paused = true)]
    async fn enforces_average_rate() {
        let bucket = TokenBucket::new(1_000, 500);
        let start = Instant::now();
        for _ in 0..5 {
            bucket.acquire(500).await;
        }
        // 共 2500 B：初始突发 500 B，剩余 2000 B 需要 2 秒补充
        assert!(
            start.elapsed() >= Duration::from_millis(1_900),
            "elapsed={:?}",
            start.elapsed()
        );
    }

    #[test]
    fn limits_per_level() {
        assert_eq!(
            TunnelLimits::for_level(AuthLevel::Normal).bandwidth,
            640 * 1024
        );
        assert_eq!(
            TunnelLimits::for_level(AuthLevel::Verify).bandwidth,
            1280 * 1024
        );
        assert_eq!(TunnelLimits::NORMAL.lifetime, Duration::from_secs(2 * 3600));
        assert_eq!(TunnelLimits::VERIFY.lifetime, Duration::from_secs(6 * 3600));
    }
}
