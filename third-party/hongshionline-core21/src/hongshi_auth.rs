//! 与 hongshi 主服务器（sign.shithub.site）交互的 uuid 认证接口。

use std::time::Duration;

use reqwest::Client;
use uuid::Uuid;

/// 认证等级。
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum AuthLevel {
    /// 普通用户（未验证/游客）
    Normal,
    /// 已验证用户
    Verify,
}

/// 主服务器验证接口地址
const MAIN_SERVER: &str = "https://sign.shithub.site/user/verify";

/// 校验 uuid 并返回认证等级
pub async fn auth_uuid(uuid: Uuid) -> anyhow::Result<AuthLevel> {
    let client = Client::new();
    // 构建请求并设置请求头
    let response = tokio::time::timeout(
        Duration::from_secs(2),
        client
            .get(MAIN_SERVER)
            .header("X-Uuid", uuid.to_string())
            .send(),
    )
    .await??;

    if response.status().as_u16() != 200 {
        return Ok(AuthLevel::Normal);
    }
    Ok(AuthLevel::Verify)
}
