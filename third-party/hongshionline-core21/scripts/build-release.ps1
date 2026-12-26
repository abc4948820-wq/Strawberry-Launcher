#requires -Version 5.1
<#
.SYNOPSIS
    构建 hongshi 发布产物（Windows + Linux）。

.DESCRIPTION
    产出到 dist/：
      - Windows x86_64（原生 msvc）: hongshi-client / hongshi-server
      - Linux x86_64 musl（静态）   : hongshi-client / hongshi-server
      - Linux aarch64 musl（静态）  : hongshi-client
    并生成 SHA256SUMS.txt。

    macOS 无法从 Windows 交叉编译（缺少 Apple SDK / Xcode），
    需要用 macOS 机器或 GitHub Actions 的 macos runner 构建。

.NOTES
    前置依赖：
      1. rustup target add x86_64-unknown-linux-musl aarch64-unknown-linux-musl
      2. 安装 zig 并加入 PATH（https://ziglang.org/download/）
      3. cargo install cargo-zigbuild
#>

$ErrorActionPreference = 'Continue'
Set-StrictMode -Version Latest

$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

# 原生命令（cargo/zig）会把进度输出到 stderr，PowerShell 5.1 在 Stop 模式下会误判成异常，
# 所以统一包一层：输出照常打印，退出码非 0 才报错。
function Invoke-Cargo([string[]]$cargoArgs) {
    & cargo @cargoArgs 2>&1 | ForEach-Object { Write-Host $_ }
    if ($LASTEXITCODE -ne 0) {
        throw "命令失败: cargo $($cargoArgs -join ' ') (exit $LASTEXITCODE)"
    }
}

$versionLine = Select-String -Path (Join-Path $root 'Cargo.toml') -Pattern '^version = "(.*)"$' | Select-Object -First 1
if (-not $versionLine) { throw 'Cargo.toml 里找不到 package.version' }
$version = $versionLine.Matches[0].Groups[1].Value

function Require-Command([string]$name, [string]$hint) {
    if (-not (Get-Command $name -ErrorAction SilentlyContinue)) {
        throw "缺少命令 $name。$hint"
    }
}

Require-Command 'cargo' '请安装 Rust 工具链。'
Require-Command 'cargo-zigbuild' '请执行: cargo install cargo-zigbuild'
Require-Command 'zig' '请安装 zig 并加入 PATH（https://ziglang.org/download/）'

$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null

Write-Host "==> [1/5] Windows x86_64 (原生 release)"
Invoke-Cargo @('build', '--release', '--bin', 'client', '--bin', 'server')
Copy-Item (Join-Path $root 'target\release\client.exe') (Join-Path $dist "hongshi-client-v$version-windows-x86_64.exe") -Force
Copy-Item (Join-Path $root 'target\release\server.exe') (Join-Path $dist "hongshi-server-v$version-windows-x86_64.exe") -Force

Write-Host "==> [2/5] Linux x86_64 (musl 静态)"
Invoke-Cargo @('zigbuild', '--release', '--bin', 'client', '--bin', 'server', '--target', 'x86_64-unknown-linux-musl')
Copy-Item (Join-Path $root 'target\x86_64-unknown-linux-musl\release\client') (Join-Path $dist "hongshi-client-v$version-linux-x86_64-musl") -Force
Copy-Item (Join-Path $root 'target\x86_64-unknown-linux-musl\release\server') (Join-Path $dist "hongshi-server-v$version-linux-x86_64-musl") -Force

Write-Host "==> [3/5] Linux aarch64 (musl 静态)"
Invoke-Cargo @('zigbuild', '--release', '--bin', 'client', '--target', 'aarch64-unknown-linux-musl')
Copy-Item (Join-Path $root 'target\aarch64-unknown-linux-musl\release\client') (Join-Path $dist "hongshi-client-v$version-linux-aarch64-musl") -Force

Write-Host "==> [4/5] Rust 库 (rlib)"
$libDist = Join-Path $dist 'lib'
New-Item -ItemType Directory -Force $libDist | Out-Null

Invoke-Cargo @('build', '--release', '--lib')
Copy-Item (Join-Path $root 'target\release\libhongshi.rlib') (Join-Path $libDist "libhongshi-v$version-windows-x86_64.rlib") -Force

Invoke-Cargo @('zigbuild', '--release', '--lib', '--target', 'x86_64-unknown-linux-musl')
Copy-Item (Join-Path $root 'target\x86_64-unknown-linux-musl\release\libhongshi.rlib') (Join-Path $libDist "libhongshi-v$version-linux-x86_64-musl.rlib") -Force

Invoke-Cargo @('zigbuild', '--release', '--lib', '--target', 'aarch64-unknown-linux-musl')
Copy-Item (Join-Path $root 'target\aarch64-unknown-linux-musl\release\libhongshi.rlib') (Join-Path $libDist "libhongshi-v$version-linux-aarch64-musl.rlib") -Force

$rustcVersion = (& rustc -V)
$cargoVersion = (& cargo -V)
$zigVersion = (& zig version)
@(
    'hongshi rlib build info'
    "version    = $version"
    "rustc      = $rustcVersion"
    "cargo      = $cargoVersion"
    "zig        = $zigVersion"
    "built_at   = $(Get-Date -Format o)"
    ''
    '注意：rlib 是 Rust 内部产物，只能被「相同 rustc 版本 + 相同依赖版本」的工程使用。'
    '推荐官方客户端直接以 path / git 依赖本 crate（Cargo 会自动构建正确的 rlib）：'
    '  [dependencies]'
    '  hongshi = { path = "../hongshionline21" }   # 或 git = "...", tag = "v0.6.0"'
) | Set-Content (Join-Path $libDist 'BUILD-INFO.txt') -Encoding UTF8

Write-Host '==> [5/5] 源码包 (.crate，可发布到 crates.io / 私有 registry)'
Invoke-Cargo @('package', '--no-verify', '--allow-dirty')
Copy-Item (Join-Path $root "target\package\hongshi-$version.crate") (Join-Path $dist "hongshi-v$version-src.crate") -Force

Write-Host '==> SHA256SUMS.txt'
Get-ChildItem $dist -File -Recurse |
    Where-Object { $_.Name -ne 'SHA256SUMS.txt' } |
    Sort-Object FullName |
    ForEach-Object {
        $relative = $_.FullName.Substring($dist.Length + 1).Replace('\', '/')
        '{0}  {1}' -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash, $relative
    } |
    Set-Content (Join-Path $dist 'SHA256SUMS.txt') -Encoding ASCII

Write-Host "==> 完成，产物在 $dist"
Get-ChildItem $dist -File -Recurse | Select-Object FullName, Length | Format-Table -AutoSize
