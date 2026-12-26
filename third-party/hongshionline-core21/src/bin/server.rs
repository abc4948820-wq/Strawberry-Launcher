use std::net::{IpAddr, Ipv4Addr};
use std::ops::RangeInclusive;
use std::time::Duration;

use clap::{CommandFactory, Parser, error::ErrorKind};
use hongshi::limit::TunnelLimits;
use hongshi::server;

/// 服务器端启动参数
#[derive(Parser, Debug)]
struct Args {
    /// 监听端口
    #[arg(short, long, default_value_t = 9768)]
    listen_port: u16,

    /// 最小转发端口范围
    #[arg(short = 'm', long, default_value_t = 20000)]
    min_relay_port: u16,

    /// 最大转发端口范围
    #[arg(short = 'M', long, default_value_t = 60000)]
    max_relay_port: u16,

    /// 验证隧道最大带宽
    #[arg(short = 'B', long = "mvtb", default_value_t = 1280 /*因为10mbps = 1.25mb/s, 所以1024 * 1.25 = 1280*/ * 1024 /*单位: b*s^-1 */, )]
    max_verify_tunnel_bandwidth: u32,

    /// 未验证隧道最大带宽
    #[arg(short = 'b', long = "mntb", default_value_t = 640 /*因为5mbps = 0.625mb/s, 所以1024 * 0.625 = 640*/ * 1024 /*单位: b*s^-1 */, )]
    max_normal_tunnel_bandwidth: u32,

    /// 验证隧道最长存活时长
    #[arg(short = 'T', long = "mvtl", default_value_t = 60 * 60 * 6 /*单位: s */ , )]
    max_verify_tunnel_lifetime: u32,

    /// 未验证隧道最长存活时长
    #[arg(short = 't', long = "mntl", default_value_t = 60 * 60 * 2 /*单位: s */ , )]
    max_normal_tunnel_lifetime: u32,
}

#[tokio::main]
async fn main() -> Result<(), Box<dyn std::error::Error>> {
    let args = Args::parse(); // 获取args

    // 初始化日志系统
    tracing_subscriber::fmt().init();

    // 参数校验：TokenBucket 的突发容量是带宽的一半，太小的带宽会得到 0 容量
    if args.max_normal_tunnel_bandwidth < 2 || args.max_verify_tunnel_bandwidth < 2 {
        Args::command()
            .error(
                ErrorKind::InvalidValue,
                "tunnel bandwidth must be at least 2 bytes/s",
            )
            .exit();
    }
    if args.max_normal_tunnel_lifetime == 0 || args.max_verify_tunnel_lifetime == 0 {
        Args::command()
            .error(
                ErrorKind::InvalidValue,
                "tunnel lifetime must be greater than 0 seconds",
            )
            .exit();
    }

    // 效验，创建转发端口区间
    let mut port_range: RangeInclusive<u16> = 20000..=60000;
    if args.min_relay_port > args.max_relay_port {
        tracing::warn!(
            "`min_relay_port` is greater than `max_relay_port`, will use the default value."
        );
    } else {
        port_range = args.min_relay_port..=args.max_relay_port;
    };

    // 初始化，创建Server
    let mut server = server::Server::new(port_range, args.listen_port);
    let addr = IpAddr::V4(Ipv4Addr::new(0, 0, 0, 0));
    server.set_bind_addr(addr);
    server.set_bind_tunnels(addr);

    // 按认证等级设置隧道限制
    server.set_normal_limits(TunnelLimits {
        bandwidth: args.max_normal_tunnel_bandwidth as u64,
        lifetime: Duration::from_secs(args.max_normal_tunnel_lifetime as u64),
    });
    server.set_verify_limits(TunnelLimits {
        bandwidth: args.max_verify_tunnel_bandwidth as u64,
        lifetime: Duration::from_secs(args.max_verify_tunnel_lifetime as u64),
    });
    tracing::info!(
        normal_bandwidth = args.max_normal_tunnel_bandwidth,
        normal_lifetime = args.max_normal_tunnel_lifetime,
        verify_bandwidth = args.max_verify_tunnel_bandwidth,
        verify_lifetime = args.max_verify_tunnel_lifetime,
        "tunnel limits"
    );

    // 启动服务器
    server.listen().await?;

    Ok(())
}
