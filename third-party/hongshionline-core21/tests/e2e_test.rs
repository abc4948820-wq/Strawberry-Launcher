use std::net::SocketAddr;
use std::time::Duration;

use anyhow::{Result, anyhow};
use hongshi::{
    client::{Client, CloseReason},
    limit::TunnelLimits,
    server::Server,
    shared::{CONTROL_PORT, ConnHeader, Delimited, ServerMessage},
};
use lazy_static::lazy_static;
use tokio::io::{AsyncReadExt, AsyncWriteExt};
use tokio::net::{TcpListener, TcpStream};
use tokio::sync::Mutex;
use tokio::time;
use uuid::Uuid;

lazy_static! {
    /// Guard to make sure that tests are run serially, not concurrently.
    static ref SERIAL_GUARD: Mutex<()> = Mutex::new(());
}

/// Spawn the server, waiting until the control port is actually accepting.
///
/// 固定 sleep 在机器负载高时会不够（Windows 上还可能遇到端口释放滞后），
/// 所以这里轮询到端口真正可连为止；失败时直接报错而不是让后面的测试偶发失败。
async fn spawn_server() {
    spawn_server_with_limits(None).await;
}

/// 同 `spawn_server`，但可以先给普通用户设置自定义的隧道限制（测试限流/到期用）。
async fn spawn_server_with_limits(limits: Option<TunnelLimits>) {
    let mut server = Server::new(1024..=65535, CONTROL_PORT);
    if let Some(limits) = limits {
        server.set_normal_limits(limits);
    }
    tokio::spawn(server.listen());
    for _ in 0..200 {
        if TcpStream::connect(("127.0.0.1", CONTROL_PORT))
            .await
            .is_ok()
        {
            return;
        }
        time::sleep(Duration::from_millis(10)).await;
    }
    panic!("server did not start listening on port {CONTROL_PORT}");
}

/// Spawns a client with randomly assigned ports, returning the listener and remote address.
async fn spawn_client(uuid: Uuid) -> Result<(TcpListener, SocketAddr)> {
    let listener = TcpListener::bind("localhost:0").await?;
    let local_port = listener.local_addr()?.port();
    let client = Client::new("localhost", local_port, "localhost", CONTROL_PORT, 0, uuid).await?;
    let remote_addr = ([127, 0, 0, 1], client.remote_port()).into();
    tokio::spawn(client.listen());
    Ok((listener, remote_addr))
}

#[tokio::test]
async fn basic_proxy() -> Result<()> {
    let _guard = SERIAL_GUARD.lock().await;

    spawn_server().await;
    let (listener, addr) = spawn_client(Uuid::new_v4()).await?;

    tokio::spawn(async move {
        let (mut stream, _) = listener.accept().await?;
        let mut buf = [0u8; 11];
        stream.read_exact(&mut buf).await?;
        assert_eq!(&buf, b"hello world");

        stream.write_all(b"I can send a message too!").await?;
        anyhow::Ok(())
    });

    let mut stream = TcpStream::connect(addr).await?;
    stream.write_all(b"hello world").await?;

    let mut buf = [0u8; 25];
    stream.read_exact(&mut buf).await?;
    assert_eq!(&buf, b"I can send a message too!");

    // Ensure that the client end of the stream is closed now.
    assert_eq!(stream.read(&mut buf).await?, 0);

    // Also ensure that additional connections do not produce any data.
    let mut stream = TcpStream::connect(addr).await?;
    assert_eq!(stream.read(&mut buf).await?, 0);

    Ok(())
}

/// 首包必须是带 uuid 的 JSON；旧协议的 `Hello` 首包应被拒绝。
#[tokio::test]
async fn rejects_first_packet_without_uuid() -> Result<()> {
    let _guard = SERIAL_GUARD.lock().await;

    spawn_server().await;

    let mut attacker = TcpStream::connect(("localhost", CONTROL_PORT)).await?;
    attacker.write_all(b"{\"Hello\":8080}\0").await?;

    let mut buf = [0u8; 64];
    let n = time::timeout(Duration::from_secs(3), attacker.read(&mut buf)).await??;
    assert_eq!(n, 0, "server should close a connection without uuid header");
    Ok(())
}

/// nil uuid 应被服务端明确拒绝（返回错误帧）。
#[tokio::test]
async fn rejects_nil_uuid() -> Result<()> {
    let _guard = SERIAL_GUARD.lock().await;

    spawn_server().await;

    let stream = TcpStream::connect(("localhost", CONTROL_PORT)).await?;
    let mut stream = Delimited::new(stream);
    stream.send(ConnHeader { uuid: Uuid::nil() }).await?;

    match stream.recv_timeout::<ServerMessage>().await? {
        Some(ServerMessage::Error(message)) => assert!(message.contains("invalid uuid")),
        other => panic!("expected error for nil uuid, got {other:?}"),
    }
    Ok(())
}

#[tokio::test]
async fn invalid_address() -> Result<()> {
    // We don't need the serial guard for this test because it doesn't create a server.
    async fn check_address(to: &str) -> Result<()> {
        match Client::new("localhost", 5000, to, CONTROL_PORT, 0, Uuid::new_v4()).await {
            Ok(_) => Err(anyhow!("expected error for {to}")),
            Err(_) => Ok(()),
        }
    }
    tokio::try_join!(
        check_address("google.com"),
        check_address("nonexistent.domain.for.demonstration"),
        check_address("malformed !$uri$%"),
    )?;
    Ok(())
}

#[tokio::test]
async fn very_long_frame() -> Result<()> {
    let _guard = SERIAL_GUARD.lock().await;

    spawn_server().await;
    let mut attacker = TcpStream::connect(("localhost", CONTROL_PORT)).await?;

    // Slowly send a very long frame.
    for _ in 0..10 {
        let result = attacker.write_all(&[42u8; 100000]).await;
        if result.is_err() {
            return Ok(());
        }
        time::sleep(Duration::from_millis(10)).await;
    }
    panic!("did not exit after a 1 MB frame");
}

/// 隧道到期后，服务端主动关闭并通知客户端（客户端侧对应 exit=1）。
#[tokio::test]
async fn tunnel_expires_and_notifies_client() -> Result<()> {
    let _guard = SERIAL_GUARD.lock().await;

    spawn_server_with_limits(Some(TunnelLimits {
        bandwidth: 512 * 1024,
        lifetime: Duration::from_millis(300),
    }))
    .await;

    let listener = TcpListener::bind("localhost:0").await?;
    let local_port = listener.local_addr()?.port();
    let client = Client::new(
        "localhost",
        local_port,
        "localhost",
        CONTROL_PORT,
        0,
        Uuid::new_v4(),
    )
    .await?;

    let reason = time::timeout(Duration::from_secs(3), client.listen()).await??;
    assert_eq!(reason, CloseReason::ServerClosed);
    Ok(())
}

/// 带宽限制：64 KiB/s、突发 32 KiB，传 64 KiB 至少需要 0.4 秒。
#[tokio::test]
async fn bandwidth_is_limited() -> Result<()> {
    let _guard = SERIAL_GUARD.lock().await;

    spawn_server_with_limits(Some(TunnelLimits {
        bandwidth: 64 * 1024,
        lifetime: Duration::from_secs(3600),
    }))
    .await;
    let (listener, addr) = spawn_client(Uuid::new_v4()).await?;

    const PAYLOAD: usize = 64 * 1024;
    let host = tokio::spawn(async move {
        let (mut stream, _) = listener.accept().await?;
        let mut buf = vec![0u8; PAYLOAD];
        stream.read_exact(&mut buf).await?;
        anyhow::Ok(())
    });

    let mut visitor = TcpStream::connect(addr).await?;
    let payload = vec![7u8; PAYLOAD];
    let start = std::time::Instant::now();
    visitor.write_all(&payload).await?;

    let joined = time::timeout(Duration::from_secs(5), host).await?;
    joined??;
    assert!(
        start.elapsed() >= Duration::from_millis(400),
        "elapsed={:?}，带宽限制似乎没有生效",
        start.elapsed()
    );
    Ok(())
}

#[test]
#[should_panic]
fn empty_port_range() {
    let min_port = 5000;
    let max_port = 3000;
    let _ = Server::new(min_port..=max_port, CONTROL_PORT);
}

#[tokio::test]
async fn half_closed_tcp_stream() -> Result<()> {
    // Check that "half-closed" TCP streams will not result in spontaneous hangups.
    let _guard = SERIAL_GUARD.lock().await;

    spawn_server().await;
    let (listener, addr) = spawn_client(Uuid::new_v4()).await?;

    let (mut cli, (mut srv, _)) = tokio::try_join!(TcpStream::connect(addr), listener.accept())?;

    // Send data before half-closing one of the streams.
    let mut buf = b"message before shutdown".to_vec();
    cli.write_all(&buf).await?;

    // Only close the write half of the stream. This is a half-closed stream. In the
    // TCP protocol, it is represented as a FIN packet on one end. The entire stream
    // is only closed after two FINs are exchanged and ACKed by the other end.
    cli.shutdown().await?;

    srv.read_exact(&mut buf).await?;
    assert_eq!(buf, b"message before shutdown");
    assert_eq!(srv.read(&mut buf).await?, 0); // EOF

    // Now make sure that the other stream can still send data, despite
    // half-shutdown on client->server side.
    let mut buf = b"hello from the other side!".to_vec();
    srv.write_all(&buf).await?;
    cli.read_exact(&mut buf).await?;
    assert_eq!(buf, b"hello from the other side!");

    // We don't have to think about CLOSE_RD handling because that's not really
    // part of the TCP protocol, just the POSIX streams API. It is implemented by
    // the OS ignoring future packets received on that stream.

    Ok(())
}
