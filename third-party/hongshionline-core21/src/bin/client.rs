//! hongshi-client
//! 与 server 不同，client 不应将任何错误抛出
//! client 提供给启动器合作方或客户端外壳拉起，需要严格规范协议
//!
//! 退出约定（stdout 输出一行 INFO 日志，字段 `exit`）：
//! - `exit=0`：客户端主动关闭隧道（stdin 收到 `close`）
//! - `exit=1`：服务器主动关闭隧道（到期/回收等）
//! - `exit=2`：错误退出

use std::io::{BufRead, Write};
use std::process::exit;

use clap::Parser;
use hongshi::client::{Client, CloseReason};
use tokio::sync::oneshot;
use uuid::Uuid;

/// 客户端版本号
const VERSION: u32 = 100;

/// 客户端启动参数
#[derive(Debug, Parser)]
struct Args {
    /// 监听的本地端口 必传
    #[arg(short, long)]
    listen_port: u16,

    /// 服务器控制端口
    #[arg(short, long, default_value_t = 9768)]
    control_port: u16,

    /// 连接的服务器地址 必传
    #[arg(short, long)]
    server_ip: String,

    /// 认证 uuid，主服务器下发的为验证用户 由启动器，外壳生成的为离线（未认证）用户
    #[arg(short, long)]
    uuid: String,

    /// 输出版本号，用于版本比对验证
    #[arg(short, long)]
    version: bool
}

/// 统一错误出口
fn throw_error(e: impl Into<anyhow::Error>) -> ! {
    let e = e.into();
    tracing::error!(error = %e, exit = 2);
    flush_stdout();
    exit(2)
}

/// 刷新 stdout
fn flush_stdout() {
    let _ = std::io::stdout().flush();
}

/// 等待 stdin 收到 `close` 指令
async fn wait_stdin_close() {
    let (tx, rx) = oneshot::channel();
    std::thread::spawn(move || {
        let stdin = std::io::stdin();
        let mut line = String::new();
        loop {
            line.clear();
            match stdin.lock().read_line(&mut line) {
                Ok(0) => break, // EOF不触发关闭
                Ok(_) => {
                    if line.trim() == "close" {
                        let _ = tx.send(());
                        return;
                    }
                }
                Err(_) => break,
            }
        }
        // 线程退出时不 drop sender，否则 `rx` 会立即就绪、被误判为收到 close
        std::mem::forget(tx);
    });

    if rx.await.is_err() {
        std::future::pending::<()>().await;
    }
}

#[tokio::main]
async fn main() {
    let args = Args::parse();

    //初始化日志
    tracing_subscriber::fmt()
        .json()
        .with_ansi(false)
        .flatten_event(true)
        .init();
    
    // 是否为输出版本模式
    if args.version {
        tracing::info!(version = VERSION);
        exit(0);
    }

    // 获取uuid
    let uuid = match Uuid::parse_str(&args.uuid) {
        Ok(uuid) => uuid,
        Err(e) => throw_error(e),
    };

    // 启动客户端
    let client = match Client::new(
        "127.0.0.1",
        args.listen_port,
        &args.server_ip,
        args.control_port,
        0, // 公网端口由服务端随机分配
        uuid,
    )
    .await
    {
        Ok(client) => client,
        Err(e) => throw_error(e),
    };

    // 输出连接地址
    tracing::info!(endpoint = client.get_link_addr());

    // 三种退出路径：
    // - 服务器主动关闭 / 网络错误：由 `listen` 返回
    // - 客户端主动关闭：stdin 收到 `close`，drop 掉 `listen` future（控制连接随之关闭）
    let exit_code: i32 = tokio::select! {
        result = client.listen() => match result {
            Ok(CloseReason::ServerClosed) => 1,
            Ok(CloseReason::ClientClosed) => 0,
            Err(e) => {
                tracing::error!(error = %e);
                2
            }
        },
        () = wait_stdin_close() => 0,
    };

    tracing::info!(exit = exit_code);
    flush_stdout();
    exit(exit_code)
}
