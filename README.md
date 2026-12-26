# Strawberry Launcher

> **本项目是基于 AxlMC 的衍生项目。**  
> Strawberry Launcher is a derivative project based on **AxlMC** (also known in the upstream source as **Axolotl Launcher**).
> 本项目与 AxlMC、Axolotl、Modrinth、Mojang、Microsoft 均无从属、赞助或官方关联。

---

## 项目简介

Strawberry Launcher 是一个基于 Tauri 2 + Vue 3 + Rust 的 Minecraft Java 版启动器，沿用 AxlMC/Modrinth Launcher 的代码基础，并进行了以下 Strawberry 品牌化修改：

- Strawberry 名称、图标、启动页、欢迎页、窗口标题和安装器图标
- 高分辨率像素风草莓图标，替换了原本低分辨率的图标资源
- 微软正版登录使用设备码流程（没有回调端口依赖），并保留 OAuth 令牌交换流程
- 所有界面中的 Axolotl/AxlMC 品牌文案改为 Strawberry Launcher，并移除了关于页的 Axolotl 3D 场景、团队列表和彩蛋游戏
- 原来的更新检查、公告、遥测和隐私/支持链接改为 `simplemcserver.com` 占位地址
- 关闭了内置自动更新，避免启动器自动更新回上游版本
- C# 在线安装器：自动识别当前 Windows 用户名、下载 ZIP、写入当前用户注册表、创建快捷方式并提供卸载程序

> 这个仓库是“源码发布版”：所有真实密钥、个人路径和第三方 OAuth Client ID 都已替换成中文占位符。  
> **在使用或构建之前，请先阅读下面的“需要填写的配置”章节。**

---

## 衍生与许可证声明

1. **上游项目：** 本项目基于 **AxlMC**（上游代码中也称为 **Axolotl Launcher**）衍生而来。原项目的版权属于 Axolotl Team 及其贡献者；更早的代码基础来自 Modrinth Launcher / Modrinth 代码库。
2. **许可证：** 本项目沿用上游的 **GPL-3.0-only** 许可证。完整许可证见根目录的 [`LICENSE`](./LICENSE) 和 [`LICENSES/`](./LICENSES/)。
3. **保留声明：** 源代码文件、第三方依赖和资源目录中原有的版权、SPDX 标识、许可证和署名通知均予以保留。发布二进制或修改版本时，必须继续遵守 GPL-3.0-only 的源码提供和许可证保留要求。
4. **非官方声明：** Strawberry Launcher 不是 AxlMC、Axolotl、Modrinth、Mojang 或 Microsoft 的官方产品，也未获得上述任何一方的背书。相关名称和商标归各自权利人所有。
5. 仓库中的部分上游说明文档（例如 `README-AxlMC-UPSTREAM.md`、`CODE_OF_CONDUCT.md`、`CONTRIBUTING.md`、`COPYING.md` 等）仍保留上游原始内容，以维持署名和许可证信息；它们不代表本衍生项目仍由 AxlMC 官方维护。

---

## 需要填写的配置

下面所有“在这里填写……”都不是可用配置，只是占位符。**请替换为你的真实值，不要把真实密钥提交到 GitHub。**

| 文件 | 占位符/位置 | 需要填写什么 |
|---|---|---|
| `packages/app-lib/src/state/minecraft_auth.rs` | `MICROSOFT_CLIENT_ID` | 你的 Microsoft Azure 应用注册中的 **Application (client) ID**。用于 Minecraft 正版登录。 |
| `packages/app-lib/src/state/minecraft_auth.rs` | `MICROSOFT_CLIENT_SECRET` | 你的 Azure 应用 **客户端密钥 (Client Secret)**。如果使用公共客户端/设备码流程且不需要密钥，可留空；使用机密客户端时请填写。 |
| `packages/app-lib/src/api/ai.rs` | `githubcopilot` 的 `client_id` | 你的 **GitHub Copilot OAuth Client ID**（仅在使用该 AI 提供商时需要） |
| `packages/app-lib/src/api/ai.rs` | `chatgpt` 的 `client_id` | 你的 **OpenAI/ChatGPT OAuth Client ID**（若使用该 AI 登录方式） |
| `packages/app-lib/src/api/ai.rs` | `supergrok` 的 `client_id` | 你的 **xAI/Grok OAuth Client ID** |
| `packages/app-lib/src/state/discord.rs` | `DiscordIpcClient::new(...)` 里的应用 ID | 你的 **Discord Application ID**。如果不使用 Discord Rich Presence，请保持占位符并关闭相关功能/移除该调用。 |
| `packages/app-lib/src/api/third_party_accounts.rs` | `REDIRECT_URI`、`CLIENT_ID`、`HOST` | 你的第三方账号（mcimg 等）OAuth 配置。至少把 `CLIENT_ID` 替换为你自己的 Client ID，并按服务商要求注册 `axolotl://oauth/callback`（或同步修改回调地址）。不使用该功能可忽略。 |
| `packages/app-lib/src/api/translation.rs` | `GOOGLE_TRANSLATE_API_KEY` | 你的 **Google Cloud Translation API Key**。不使用 Google 翻译时可忽略。 |
| `scripts/axolotl/brand-guard.mjs` | 正则中的 PostHog Key 占位符 | 该文件是上游的品牌检查脚本。如果要在本地运行它并检查是否误含上游遥测标识，请填入你自己的 PostHog 项目 Key；不运行该脚本可忽略。 |
| `run-dev.ps1` | 文件顶部的路径变量 | 你电脑上的 JDK 17、Rust 工具链、MinGW、Node.js、npm、Cargo、Rustup、Gradle 路径。脚本里的占位符不是可用路径。 |
| `.env*` / 环境变量 | `CURSEFORGE_API_KEY` 等 | CurseForge API Key 通过环境变量或设置界面提供，本仓库没有硬编码。 |
| `apps/app/tauri-release.conf.json` | updater 的 `pubkey`、`endpoints` | 当前使用的是上游/旧配置的更新签名公钥与占位更新地址。发布自己的自动更新前，必须替换为你自己的签名公钥和更新服务器。当前启动器内置检查更新已在代码中关闭。 |
| `apps/app-frontend/src/config.ts` | `website`、`repositoryUrl`、`supportUrl`、社区链接 | 当前指向 `simplemcserver.com` 占位地址；请改为你的真实站点/仓库/支持地址。 |
| 更新/公告/遥测地址 | `apps/app/src/updater_impl.rs`、`apps/app-frontend/src/components/ui/RemoteAnnouncements.vue`、`packages/app-lib/src/telemetry.rs` 等 | 当前改为 `simplemcserver.com` 下的占位路径；如果服务器没有对应接口，请自行实现或关闭这些功能。 |

### 微软正版登录配置说明

当前主登录流程使用微软 **Device Code Flow（设备码流程）**：

1. 在 Azure 门户创建/使用你的应用注册（支持个人 Microsoft 账户）。
2. 在“身份验证”中启用 **Allow public client flows**（允许公共客户端流）。
3. 如果还要启用浏览器登录回退，请添加重定向 URI：  
   `http://localhost:25585/callback`
4. 填入 `MICROSOFT_CLIENT_ID`；如应用是机密客户端，再填入 `MICROSOFT_CLIENT_SECRET`。
5. 用户点击“Microsoft 账户”后，启动器内会显示 8 位验证码；打开 `https://www.microsoft.com/link` 输入验证码完成登录。

浏览器登录/令牌刷新/设备码轮询的 OAuth 代码都会使用这些常量。

---

## 上传到 GitHub

这份桌面源码目录已经初始化本地 Git 仓库（`main` 分支）并完成了首次提交，可以直接推送到 GitHub。由于源码文件较多（约 9000 个），**不建议通过 GitHub 网页逐个上传**，请使用 Git 命令或 GitHub Desktop。

1. 在 GitHub 上新建一个**空的**仓库（不要勾选添加 README、.gitignore 或 License）。
2. 在本目录打开终端，添加远程地址并推送：

   ```powershell
   git remote add origin https://github.com/<你的GitHub用户名>/<仓库名>.git
   git push -u origin main
   ```

   如果已经添加过远程地址，可以改成：

   ```powershell
   git remote set-url origin https://github.com/<你的GitHub用户名>/<仓库名>.git
   git push -u origin main
   ```

3. 也可以使用 **GitHub Desktop**：`Add Local Repository` → 选择本目录 → `Publish repository`。
4. 首次提交使用的是通用作者名 `Strawberry Launcher`。如果你希望提交显示在自己的 GitHub 账号名下，请先设置身份，然后修改首次提交：

   ```powershell
   git config user.name "你的名字"
   git config user.email "你的GitHub邮箱"
   git commit --amend --reset-author --no-edit
   ```

推送前再次确认所有真实密钥/个人路径都已经替换，不要把真实的 Azure Client Secret、Discord App ID、AI OAuth Client ID、Google Translate API Key 等提交到公开仓库。

> 为避免推送后自动运行 AxlMC 的上游工作流（发布、同步到 CNB/网站、AI PR 审查、上游缓存等），本 GitHub 副本已移除 `.github/` 目录；同时因为相关源码目录已直接包含在仓库中，也移除了 `.gitmodules`。如需 CI、Issue 模板、赞助链接或子模块配置，请按你自己的仓库需求重新添加。

---

## 构建与运行

### 环境要求

- Windows 10/11 x64（建议）
- Node.js 24 或更新版本
- pnpm 10
- Rust 稳定版工具链（MSVC，建议 1.94 或更新）
- Visual Studio 2022 Build Tools（C++ 桌面开发负载）
- JDK 17（用于构建/运行需要 Java 的部分）
- Microsoft Edge WebView2 Runtime

### 开发运行

1. 先完成上面的密钥和路径占位符替换。
2. 在仓库根目录安装依赖：

   ```powershell
   pnpm install
   ```

3. 运行开发模式（先按你的机器修改 `run-dev.ps1` 中的路径）：

   ```powershell
   .\run-dev.ps1
   ```

   或直接：

   ```powershell
   pnpm app:dev
   ```

### 发布构建

```powershell
pnpm app:build
```

安装器源码位于 `installer/`：

- `Program.cs`：下载、校验、解压、写入注册表、快捷方式和卸载逻辑
- `InstallerUi.cs`：深色圆角安装器 UI

可用 Windows 自带的 .NET Framework `csc.exe` 编译安装器（示例参数）：

```powershell
csc /nologo /codepage:65001 /target:winexe /platform:anycpu /out:StrawberryLauncherSetup.exe \
  /win32icon:apps\app\icons\icon.ico \
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll \
  /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:Microsoft.CSharp.dll \
  installer\Program.cs installer\InstallerUi.cs
```

安装器默认从 `https://simplemcserver.com/api/download/launcher/windows/release` 下载软件本体 ZIP；请把该地址改成你自己的下载地址，或修改安装器中的默认 URL。

---

## 目录结构

```text
apps/
  app/                 Tauri 2 / Rust 桌面应用外壳
  app-frontend/        Vue 3 前端界面
  installer-ui/        Tauri 自带安装器 UI（本项目使用 installer/ 下的 C# 安装器）
  telemetry-worker/    上游遥测 Worker 示例
packages/
  app-lib/             Rust 后端（认证、下载、实例、设置、AI 等）
  assets/              品牌、图标和静态资源
  ui/                  Vue 组件库
installer/             C# 在线安装器源码
third-party/           上游插件工作区及依赖源码
scripts/               构建与维护脚本
run-dev.ps1            本地开发启动脚本（含中文路径占位符）
LICENSE                GPL-3.0-only 许可证
LICENSES/              第三方许可证
```

> `node_modules/`、`target/`、`.turbo/`、`dist/` 等构建缓存/产物没有放进仓库。

---

## 安全注意事项

- 不要把 Azure Client Secret、Discord App ID、AI OAuth Client ID、Google API Key 或其他真实凭据提交到公开仓库。
- `run-dev.ps1` 中的路径只是占位符；不要把包含个人用户名/目录的本地脚本直接提交。
- 建议使用环境变量、本地未跟踪的配置文件或 CI Secrets 管理发布密钥。
- 发布二进制时请同时提供符合 GPL-3.0-only 的对应源代码和许可证文件。
- 本项目仍包含上游代码中的一些 Axolotl/AxlMC 内部标识、历史版权声明、许可证文件和说明文档；这些是保留的署名/许可证信息，不代表官方维护关系。

---

## 致谢与来源

- **AxlMC / Axolotl Team**：本项目直接基于其代码衍生，感谢上游维护者和贡献者。
- **Modrinth**：Axolotl/AxlMC 的早期代码基础来自 Modrinth Launcher。
- **所有上游开源依赖和贡献者**：详见 `LICENSE`、`LICENSES/`、`COPYING.md` 及各源码文件中的版权声明。
