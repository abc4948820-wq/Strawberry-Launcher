$ErrorActionPreference = 'Stop'

# ===== 请按你的电脑环境修改以下路径 =====
# 不要把自己的真实个人路径提交到公开仓库。
$jdk17 = '在这里填写你的 JDK 17 安装目录，例如 C:\Program Files\Java\jdk-17'
$rustToolchain = '在这里填写你的 Rust 工具链 bin 目录，例如 C:\Users\你的用户名\.rustup\toolchains\stable-x86_64-pc-windows-msvc\bin'
$mingwBin = '在这里填写你的 MinGW 64 位 bin 目录；没有就留空字符串'
$npmBin = '在这里填写你的 npm 全局命令目录，例如 C:\Users\你的用户名\AppData\Roaming\npm'
$nodeDir = '在这里填写你的 Node.js 安装目录，例如 C:\Program Files\nodejs'

$env:JAVA_HOME = $jdk17
$env:Path = "$rustToolchain;$jdk17\bin;$mingwBin;$npmBin;$nodeDir;$env:Path"
$env:CARGO_HOME = '在这里填写你的 Cargo 主目录，例如 C:\Users\你的用户名\.cargo'
$env:RUSTUP_HOME = '在这里填写你的 Rustup 主目录，例如 C:\Users\你的用户名\.rustup'
$env:GRADLE_USER_HOME = '在这里填写你的 Gradle 缓存目录，例如 C:\Users\你的用户名\.gradle'
$env:AXOLOTL_SKIP_BLOCKBENCH_BUILD = '1'
$env:CARGO_HTTP_MULTIPLEXING = 'false'
$env:CARGO_HTTP_TIMEOUT = '120'

Push-Location $PSScriptRoot
try {
    & pnpm app:dev
} finally {
    Pop-Location
}