//! Server implementation for the `hongshi` service.

use std::net::{IpAddr, Ipv4Addr};
use std::{io, ops::RangeInclusive, sync::Arc, time::Duration};

use anyhow::Result;
use dashmap::DashMap;
use tokio::io::{AsyncRead, AsyncReadExt, AsyncWrite, AsyncWriteExt};
use tokio::net::{TcpListener, TcpStream};
use tokio::time::{Instant, sleep, timeout};
use tracing::{Instrument, info, info_span, warn};
use uuid::Uuid;

use crate::hongshi_auth::{AuthLevel, auth_uuid};
use crate::limit::{TokenBucket, TunnelLimits};
use crate::shared::{ClientMessage, ConnHeader, Delimited, ServerMessage};

/// 数据转发时的读缓冲大小。
const RELAY_BUF_SIZE: usize = 16 * 1024;

/// State structure for the server.
pub struct Server {
    /// Range of TCP ports that can be forwarded.
    pub port_range: RangeInclusive<u16>,

    /// 隧道 ID → 等待主人认领的访客连接。
    pub conns: Arc<DashMap<Uuid, PendingConn>>,

    /// IP address where the control server will bind to.
    pub bind_addr: IpAddr,

    /// IP address where tunnels will listen on.
    pub bind_tunnels: IpAddr,

    /// 控制连接端口
    pub listen_port: u16,

    /// uuid 认证等级缓存，避免每条访客数据连接都请求主服务器。
    auth_cache: DashMap<Uuid, AuthLevel>,

    /// 普通用户的隧道限制（默认 4 Mbps / 3 小时）。
    normal_limits: TunnelLimits,

    /// 已验证用户的隧道限制（默认 10 Mbps / 6 小时）。
    verify_limits: TunnelLimits,
}

/// 等待隧道主人认领的访客连接。
pub struct PendingConn {
    /// 访客侧 TCP 连接。
    pub stream: TcpStream,
    /// 这条访客连接所属的隧道（限流/到期等状态）。
    tunnel: Arc<Tunnel>,
}

/// 单条隧道的运行时状态。
struct Tunnel {
    /// 隧道所有者（控制连接首包里的 uuid）。
    owner: Uuid,
    /// 认证等级。
    level: AuthLevel,
    /// 限制策略。
    limits: TunnelLimits,
    /// 上行（访客 → 主机）令牌桶。
    up: TokenBucket,
    /// 下行（主机 → 访客）令牌桶。
    down: TokenBucket,
    /// 到期时间，超过后服务端主动关闭隧道。
    deadline: Instant,
}

impl Server {
    /// Create a new server with a specified port range and control port.
    pub fn new(port_range: RangeInclusive<u16>, listen_port: u16) -> Self {
        assert!(!port_range.is_empty(), "must provide at least one port");
        Server {
            port_range,
            conns: Arc::new(DashMap::new()),
            bind_addr: IpAddr::V4(Ipv4Addr::UNSPECIFIED),
            bind_tunnels: IpAddr::V4(Ipv4Addr::UNSPECIFIED),
            listen_port,
            auth_cache: DashMap::new(),
            normal_limits: TunnelLimits::NORMAL,
            verify_limits: TunnelLimits::VERIFY,
        }
    }

    /// Set the IP address where tunnels will listen on.
    pub fn set_bind_addr(&mut self, bind_addr: IpAddr) {
        self.bind_addr = bind_addr;
    }

    /// Set the IP address where the control server will bind to.
    pub fn set_bind_tunnels(&mut self, bind_tunnels: IpAddr) {
        self.bind_tunnels = bind_tunnels;
    }

    /// 设置普通用户的隧道限制。
    pub fn set_normal_limits(&mut self, limits: TunnelLimits) {
        self.normal_limits = limits;
    }

    /// 设置已验证用户的隧道限制。
    pub fn set_verify_limits(&mut self, limits: TunnelLimits) {
        self.verify_limits = limits;
    }

    /// 取某个认证等级对应的隧道限制。
    fn limits_for(&self, level: AuthLevel) -> TunnelLimits {
        match level {
            AuthLevel::Normal => self.normal_limits,
            AuthLevel::Verify => self.verify_limits,
        }
    }

    /// Start the server, listening for new connections.
    pub async fn listen(self) -> Result<()> {
        let listen_port = self.listen_port; // 拷贝一份端口
        let this = Arc::new(self);
        let listener = TcpListener::bind((this.bind_addr, listen_port)).await?;
        info!(addr = ?this.bind_addr, "server listening");

        loop {
            let (stream, addr) = listener.accept().await?;
            let this = Arc::clone(&this);
            tokio::spawn(
                async move {
                    info!("incoming connection");
                    if let Err(err) = this.handle_connection(stream).await {
                        warn!(%err, "connection exited with error");
                    } else {
                        info!("connection exited");
                    }
                }
                .instrument(info_span!("control", ?addr)),
            );
        }
    }

    async fn create_listener(&self, port: u16) -> Result<TcpListener, &'static str> {
        let try_bind = |port: u16| async move {
            TcpListener::bind((self.bind_tunnels, port))
                .await
                .map_err(|err| match err.kind() {
                    io::ErrorKind::AddrInUse => "port already in use",
                    io::ErrorKind::PermissionDenied => "permission denied",
                    _ => "failed to bind to port",
                })
        };
        if port > 0 {
            // Client requests a specific port number.
            if !self.port_range.contains(&port) {
                return Err("client port number not in allowed range");
            }
            try_bind(port).await
        } else {
            // Client requests any available port in range.
            //
            // In this case, we bind to 150 random port numbers. We choose this value because in
            // order to find a free port with probability at least 1-δ, when ε proportion of the
            // ports are currently available, it suffices to check approximately -2 ln(δ) / ε
            // independently and uniformly chosen ports (up to a second-order term in ε).
            //
            // Checking 150 times gives us 99.999% success at utilizing 85% of ports under these
            // conditions, when ε=0.15 and δ=0.00001.
            for _ in 0..150 {
                let port = fastrand::u16(self.port_range.clone());
                match try_bind(port).await {
                    Ok(listener) => return Ok(listener),
                    Err(_) => continue,
                }
            }
            Err("failed to find an available port")
        }
    }

    /// 对首包里的 uuid 做认证，返回认证等级。
    ///
    /// 结果按 uuid 缓存，避免每个访客的数据连接都请求一次主服务器。
    /// 认证服务出错时先按 `Normal` 放行（接口未定，后续再决定 fail-open/fail-closed）。
    async fn authenticate(&self, uuid: Uuid) -> AuthLevel {
        if let Some(level) = self.auth_cache.get(&uuid) {
            return *level;
        }
        let level = match auth_uuid(uuid).await {
            Ok(level) => level,
            Err(err) => {
                warn!(%uuid, %err, "uuid 认证失败，按 Normal 放行");
                AuthLevel::Normal
            }
        };
        self.auth_cache.insert(uuid, level);
        level
    }

    async fn handle_connection(&self, stream: TcpStream) -> Result<()> {
        let mut stream = Delimited::new(stream);

        //  连接首包：客户端 uuid 身份声明（NUL 分隔 JSON）
        let Some(header) = stream.recv_timeout::<ConnHeader>().await? else {
            return Ok(());
        };
        if header.uuid.is_nil() {
            warn!("rejecting connection with nil uuid");
            stream
                .send(ServerMessage::Error("invalid uuid".to_owned()))
                .await?;
            return Ok(());
        }
        let level = self.authenticate(header.uuid).await;
        info!(uuid = %header.uuid, ?level, "client authenticated");

        //  之后的业务消息沿用原协议：Hello 建隧道 / Accept 认领访客连接
        match stream.recv_timeout().await? {
            Some(ClientMessage::Authenticate(_)) => {
                warn!("unexpected authenticate");
                Ok(())
            }
            Some(ClientMessage::Hello(port)) => {
                let limits = self.limits_for(level);
                let listener = match self.create_listener(port).await {
                    Ok(listener) => listener,
                    Err(err) => {
                        stream.send(ServerMessage::Error(err.into())).await?;
                        return Ok(());
                    }
                };
                let host = listener.local_addr()?.ip();
                let port = listener.local_addr()?.port();
                let tunnel = Arc::new(Tunnel {
                    owner: header.uuid,
                    level,
                    limits,
                    up: TokenBucket::new(limits.bandwidth, limits.burst_bytes()),
                    down: TokenBucket::new(limits.bandwidth, limits.burst_bytes()),
                    deadline: Instant::now() + limits.lifetime,
                });
                info!(
                    ?host,
                    ?port,
                    uuid = %header.uuid,
                    ?level,
                    bandwidth = limits.bandwidth,
                    lifetime = ?limits.lifetime,
                    "new tunnel"
                );
                stream.send(ServerMessage::Hello(port)).await?;

                loop {
                    // 隧道到期：主动关闭隧道，并通知客户端（客户端会以 exit=1 退出）
                    if Instant::now() >= tunnel.deadline {
                        info!(
                            uuid = %header.uuid,
                            level = ?tunnel.level,
                            bandwidth = tunnel.limits.bandwidth,
                            "tunnel expired, closing"
                        );
                        let _ = stream
                            .send(ServerMessage::Error("tunnel expired".to_owned()))
                            .await;
                        return Ok(());
                    }
                    if stream.send(ServerMessage::Heartbeat).await.is_err() {
                        // Assume that the TCP connection has been dropped.
                        return Ok(());
                    }
                    const TIMEOUT: Duration = Duration::from_millis(500);
                    if let Ok(result) = timeout(TIMEOUT, listener.accept()).await {
                        let (stream2, addr) = result?;
                        info!(?addr, ?port, "new connection");

                        let id = Uuid::new_v4();
                        let conns = Arc::clone(&self.conns);

                        conns.insert(
                            id,
                            PendingConn {
                                stream: stream2,
                                tunnel: Arc::clone(&tunnel),
                            },
                        );
                        tokio::spawn(async move {
                            // Remove stale entries to avoid memory leaks.
                            sleep(Duration::from_secs(10)).await;
                            if conns.remove(&id).is_some() {
                                warn!(%id, "removed stale connection");
                            }
                        });
                        stream.send(ServerMessage::Connection(id)).await?;
                    }
                }
            }
            Some(ClientMessage::Accept(id)) => {
                info!(%id, "forwarding connection");
                match self.conns.remove(&id) {
                    Some((_, pending)) => {
                        // 验证：只有创建该隧道的主人才能认领它的访客连接
                        if pending.tunnel.owner != header.uuid {
                            warn!(
                                %id,
                                owner = %pending.tunnel.owner,
                                client = %header.uuid,
                                "uuid 与隧道所有者不匹配，拒绝认领"
                            );
                            return Ok(());
                        }
                        let tunnel = pending.tunnel;
                        let mut stream2 = pending.stream;
                        let parts = stream.into_parts();
                        debug_assert!(parts.write_buf.is_empty(), "framed write buffer not empty");
                        stream2.write_all(&parts.read_buf).await?;
                        let _ = parts.io.set_nodelay(true);
                        let _ = stream2.set_nodelay(true);
                        relay_limited(parts.io, stream2, tunnel).await?;
                    }
                    None => warn!(%id, "missing connection"),
                }
                Ok(())
            }
            None => Ok(()),
        }
    }
}

/// 受令牌桶限制的双向转发（`copy_bidirectional` 不支持限速）。
///
/// 上行 = 访客 → 主机，下行 = 主机 → 访客，各用一个令牌桶。
async fn relay_limited(host: TcpStream, visitor: TcpStream, tunnel: Arc<Tunnel>) -> io::Result<()> {
    let (mut host_r, mut host_w) = host.into_split();
    let (mut visitor_r, mut visitor_w) = visitor.into_split();

    let up = pump_limited(&mut visitor_r, &mut host_w, &tunnel.up);
    let down = pump_limited(&mut host_r, &mut visitor_w, &tunnel.down);
    tokio::try_join!(up, down)?;
    Ok(())
}

/// 单向转发：读到 n 字节 → 申请带宽令牌 → 写给对端；读到 EOF 时关闭对端写半边。
async fn pump_limited<R, W>(reader: &mut R, writer: &mut W, bucket: &TokenBucket) -> io::Result<()>
where
    R: AsyncRead + Unpin,
    W: AsyncWrite + Unpin,
{
    let mut buf = vec![0u8; RELAY_BUF_SIZE];
    loop {
        let n = reader.read(&mut buf).await?;
        if n == 0 {
            // 半关闭：这个方向结束了，通知对端
            writer.shutdown().await?;
            return Ok(());
        }
        bucket.acquire(n).await;
        writer.write_all(&buf[..n]).await?;
    }
}
