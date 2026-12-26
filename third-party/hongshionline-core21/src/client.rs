//! Client implementation for the `hongshi` service.

use std::sync::Arc;

use anyhow::{Context, Result, bail};
use tokio::{io::AsyncWriteExt, net::TcpStream, time::timeout};
use tracing::{Instrument, info, info_span, warn};
use uuid::Uuid;

use crate::shared::{ClientMessage, ConnHeader, Delimited, NETWORK_TIMEOUT, ServerMessage};

/// `listen` 结束的原因（隧道是被谁关闭的）。
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum CloseReason {
    /// 服务器主动关闭了隧道（到期、被回收等）。
    ServerClosed,
    /// 客户端主动关闭隧道（调用方 drop 掉 `listen` future 即可触发，不会由 `listen` 返回）。
    ClientClosed,
}

/// State structure for the client.
pub struct Client {
    /// Control connection to the server.
    conn: Option<Delimited<TcpStream>>,

    /// Destination address of the server.
    to: String,

    // Local host that is forwarded.
    local_host: String,

    /// Local port that is forwarded.
    local_port: u16,

    /// Port that is publicly available on the remote.
    remote_port: u16,

    /// 客户端 uuid，用于每条连接的身份认证。
    uuid: Uuid,

    /// 服务器控制端口
    control_port: u16,
}

impl Client {
    /// Create a new client.
    ///
    /// `control_port` 是服务端的控制端口；`requested_port` 是希望服务端分配的公网端口，
    /// 传 0 表示由服务端随机分配。
    pub async fn new(
        local_host: &str,
        local_port: u16,
        to: &str,
        control_port: u16,
        requested_port: u16,
        uuid: Uuid,
    ) -> Result<Self> {
        let mut stream = Delimited::new(connect_with_timeout(to, control_port).await?);

        // 首包：uuid 身份声明，之后才是业务消息
        stream.send(ConnHeader { uuid }).await?;
        stream.send(ClientMessage::Hello(requested_port)).await?;

        let remote_port = match stream.recv_timeout().await? {
            Some(ServerMessage::Hello(remote_port)) => remote_port,
            Some(ServerMessage::Error(message)) => bail!("server error: {message}"),
            Some(_) => bail!("unexpected initial non-hello message"),
            None => bail!("unexpected EOF"),
        };
        info!(remote_port, "connected to server");
        info!("listening at {to}:{remote_port}");

        Ok(Client {
            conn: Some(stream),
            to: to.to_string(),
            local_host: local_host.to_string(),
            local_port,
            remote_port,
            uuid,
            control_port,
        })
    }

    /// Returns the port publicly available on the remote.
    pub fn remote_port(&self) -> u16 {
        self.remote_port
    }

    /// Start the client, listening for new connections.
    ///
    /// 返回 `CloseReason::ServerClosed` 表示隧道由服务器主动关闭；
    /// 返回 `Err` 表示网络/协议错误。客户端主动关闭由调用方 drop 本 future 实现。
    pub async fn listen(mut self) -> Result<CloseReason> {
        let mut conn = self.conn.take().unwrap();
        let this = Arc::new(self);
        loop {
            match conn.recv().await? {
                Some(ServerMessage::Hello(_)) => warn!("unexpected hello"),
                Some(ServerMessage::Challenge(_)) => warn!("unexpected challenge"),
                Some(ServerMessage::Heartbeat) => (),
                Some(ServerMessage::Connection(id)) => {
                    let this = Arc::clone(&this);
                    tokio::spawn(
                        async move {
                            info!("new connection");
                            match this.handle_connection(id).await {
                                Ok(_) => info!("connection exited"),
                                Err(err) => warn!(%err, "connection exited with error"),
                            }
                        }
                        .instrument(info_span!("proxy", %id)),
                    );
                }
                Some(ServerMessage::Error(err)) => {
                    warn!(%err, "server closed tunnel");
                    return Ok(CloseReason::ServerClosed);
                }
                None => return Ok(CloseReason::ServerClosed),
            }
        }
    }

    async fn handle_connection(&self, id: Uuid) -> Result<()> {
        let mut remote_conn =
            Delimited::new(connect_with_timeout(&self.to[..], self.control_port).await?);

        // 数据连接同样先发 uuid 首包，再认领访客连接
        remote_conn.send(ConnHeader { uuid: self.uuid }).await?;
        remote_conn.send(ClientMessage::Accept(id)).await?;

        let mut local_conn = connect_with_timeout(&self.local_host, self.local_port).await?;
        let mut parts = remote_conn.into_parts();
        debug_assert!(parts.write_buf.is_empty(), "framed write buffer not empty");
        local_conn.write_all(&parts.read_buf).await?; // mostly of the cases, this will be empty
        tokio::io::copy_bidirectional(&mut local_conn, &mut parts.io).await?;
        Ok(())
    }

    /// 获取连接地址
    pub fn get_link_addr(&self) -> String {
        format!("{}:{}", self.to, self.remote_port)
    }
}

async fn connect_with_timeout(to: &str, port: u16) -> Result<TcpStream> {
    match timeout(NETWORK_TIMEOUT, TcpStream::connect((to, port))).await {
        Ok(res) => res,
        Err(err) => Err(err.into()),
    }
    .with_context(|| format!("could not connect to {to}:{port}"))
}
