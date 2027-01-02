---
id: testing-guide-peonyai-desktop-agent
title: Peony AI · 测试指引与规范
document_type: testing-guide
status: draft
authors:
  - name: GitHub Copilot
    role: agent
reviewers: []
created: 2026-12-30
updated: 2026-12-30
---

<!-- markdownlint-disable MD025 -->

# Peony AI · 测试指引与规范

> 本文档说明 Peony AI 的测试环境准备、三平台打包与启动方式、自动化测试执行、跨平台专项核查与缺陷提报规范。具体验收步骤见 [功能测试用例集](test-cases.md)。

## 1. 测试环境准备

### 1.1 基础依赖

| 依赖 | 最低要求 | 说明 |
| --- | --- | --- |
| .NET SDK | `.NET 11`（见 [global.json](../../global.json)） | 构建与运行后端宿主、迁移器及 MSTest |
| Node.js / npm | Node 22+ | 构建 Electron 桌面端、运行 Vitest / Playwright 与安装外部 CLI |
| 外部智能体 CLI（按需） | `codex` / `claude` / `pi` / `agy` | 测试外部运行时适配；GitHub Copilot 已内置官方 SDK |
| 模型凭据（按需） | OpenAI / Anthropic / Gemini / Azure / Ollama 任一 | 真实模型与工具调用端到端回归 |

### 1.2 获取最新待测版本

- **方式 A：直接安装发布产物**（推荐 QA 使用）
  - Windows：`Peony-<version>-win-x64.exe`
  - macOS：`Peony-<version>-mac-arm64.dmg` / `x64.dmg`（或 `.zip`）
  - Linux：`Peony-<version>-linux-x64.AppImage` / `.deb` / `.rpm`
- **方式 B：从 `dev` 分支源码构建并打包**

```bash
git checkout dev
git pull origin dev
dotnet build PeonyAI.slnx -c Release
```

按目标平台生成本地安装包（产物输出至 `src/app/desktop/release/`）：

- Windows（PowerShell）：`npm --prefix src/app/desktop run dist:win`
- macOS（Apple Silicon）：`npm --prefix src/app/desktop run dist:mac:arm64`
- macOS（Intel）：`npm --prefix src/app/desktop run dist:mac:x64`
- Linux（x64）：`npm --prefix src/app/desktop run dist:linux`

> 联调开发态也可通过 Aspire 一键拉起 API + Electron：
> `aspire run --apphost src/app/PeonyAI.AppHost/PeonyAI.AppHost.csproj --non-interactive --nologo`

### 1.3 测试数据隔离建议

- 打包版默认数据目录：
  - Windows：`%APPDATA%\Peony\`
  - macOS：`~/Library/Application Support/Peony/`
  - Linux：`~/.config/Peony/`（或 `$XDG_CONFIG_HOME/Peony/`）
- 如需模拟“全新首次启动”，可先退出应用并备份/移走上述目录；**切勿直接删除用户真实工作文件夹中的业务文件**。

---

## 2. 自动化测试执行规范

### 2.1 后端单元测试与集成测试（MSTest）

```bash
dotnet build PeonyAI.slnx -c Release
dotnet test tests/PeonyAI.Tests/PeonyAI.Tests.csproj -c Release --no-build
```

覆盖测试集（位于 [tests/PeonyAI.Tests/](../../tests/PeonyAI.Tests/)）：

| 测试文件 | 覆盖范围 |
| --- | --- |
| `AgentRegistryAndApprovalTests.cs` | 智能体注册、策略元数据、`SupportedModelRoles`、Windows `.cmd` 包装、自定义 CLI 路径、空模型缓存防护、审批策略 |
| `PeonyMafAndModelsTests.cs` | 内置 MAF 执行器、4 种模型 API 格式、Azure 认证策略、Anthropic 桥接翻译与跨提供方路由 |
| `EntityFrameworkRepositoryTests.cs` | SQLite 真实数据库持久化、迁移、并发与仓储约束 |
| `FileGuardServiceTests.cs` | 目录越界校验、自动备份与单文件/整任务恢复 |
| `WebApiIntegrationTests.cs` | REST + SSE 接口契约、鉴权令牌、版本头与分页 |
| `ApiErrorCatalogTests.cs` | `PeonyErrors` 全量错误码的 `zh-CN` / `en-US` 资源完整性 |
| `ExtensionsAndSchedulingTests.cs` | Skills 多路径扫描、内置工具开关、定时任务触发与历史 |
| `McpClientTests.cs` | MCP 客户端连接与工具包装 |
| `ArchitectureRefactorTests.cs` | 模块依赖边界与核心装配约束 |

### 2.2 前端单元测试与构建检查（Vitest + TypeScript）

```bash
npm --prefix src/app/desktop test -- --run
npm --prefix src/app/desktop run build
```

### 2.3 桌面端自动化端到端测试（Playwright + Electron）

```bash
npm --prefix src/app/desktop run test:e2e
```

覆盖用例文件（位于 [src/app/desktop/tests/](../../src/app/desktop/tests/)）：
- `desktop-layout.spec.ts`：主布局、侧栏、对话流、待办、回复操作与窄窗口适配
- `agent-composer.spec.ts`：智能体切换、模型选择弹窗、思考深度滑块与发送交互
- `model-provider.spec.ts`：模型提供方配置、协议/认证组合与凭据 IPC
- `settings-workflows.spec.ts`：个人资料、默认工作区、自定义智能体与定时任务
- `task-artifacts.spec.ts`：右侧成果抽屉预览与文件改动恢复

### 2.4 测试编写与修复红线

- 遵循 [.NET 测试规则](../../.github/instructions/dotnet-testing.instructions.md)：验证真实可观察行为，不以删弱断言或跳过测试换取通过。
- 发现原有测试失败时，先判断是业务回归还是契约变更，明确说明原因后再修复。
- 数据库与迁移测试必须在独立临时库上验证真实关系约束，不修改本机用户数据。

---

## 3. 跨平台专项测试规范

### 3.1 Windows 专项

- **`.cmd`/`.bat` CLI 拉起**：验证通过 `npm` / `pnpm` / `volta` / `bun` / `scoop` / `nvm-windows` 安装的 `codex.cmd`、`claude.cmd`、`pi.cmd` 可正常探测版本、列出模型并执行多轮工具调用。
- **含空格与中文路径**：工作目录与自定义 CLI 路径包含空格或中文（如 `C:\Users\Test User\桌面\测试目录`）时，文件读写、审批、备份恢复与外部进程参数转义均正常。
- **凭据安全存储**：确认模型 API Key 经 Windows DPAPI（Electron `safeStorage`）加密保存，重启后自动恢复且磁盘无明文。

### 3.2 macOS 专项

- **GUI 启动环境变量隔离**：从 Finder / Applications 双击启动 `.app`（非终端启动）时，验证 `nvm` / Homebrew / `volta` / `bun` 安装的外部 CLI 仍能被自动识别。
- **外观与品牌**：核对窗口标题、Dock 图标（Peony 图标）、深浅色主题切换及 Keychain 密钥持久化。

### 3.3 Linux 专项

- **多格式包验收**：分别验证 `.AppImage`、`.deb`、`.rpm` 安装启动与卸载。
- **钥匙串可用性**：在具备 `libsecret`（GNOME Keyring / KWallet）与无钥匙串环境下分别检查安全存储提示行为（不可用时拒绝明文降级）。

### 3.4 进程与安全边界专项

- **仅回环监听与 Token 校验**：确认内嵌 `.NET` 宿主仅监听 `127.0.0.1` 随机端口；未带 `X-PeonyAI-Token` 访问 `/api/*` 返回 `401`。
- **退出清理**：在任务运行中或 MCP 连接中关闭应用，检查任务管理器 / `ps` 中无残留 `PeonyAI.Api`、`codex`、`claude`、`copilot` 或 MCP 孤儿进程。

---

## 4. 缺陷分级与回传规范

### 4.1 缺陷严重级别

| 级别 | 定义 | 示例 |
| --- | --- | --- |
| **S1（致命/阻塞）** | 应用无法启动、崩溃、数据丢失、凭据明文泄露、核心对话完全不可用 | 本地宿主无法拉起、文件恢复损坏原文件 |
| **S2（严重）** | 主要模块不可用或结果错误，无合理替代方案 | Windows 上 Codex/Copilot 无法加载模型或工具调用全失败 |
| **S3（一般）** | 次要功能异常、交互不符合预期或有明确绕过方式 | 弹窗样式错位、部分文案未翻译、缓存未及时刷新 |
| **S4（建议）** | 视觉微调、文案润色或体验增强建议 | 按钮间距优化、补充快捷提示 |

### 4.2 问题回传必带信息

提报缺陷时请附上以下 5 项，避免反复沟通：

1. **基础环境**：操作系统及版本（如 Windows 11 24H2 / macOS 15.x arm64）、测试版本（Git commit hash 或安装包版本号）。
2. **复现步骤与预期/实际结果**：精确到所选智能体、模型提供方（格式/端点/认证方式）、协作模式与输入内容。
3. **截图或录屏**：含出错弹窗、右下角轻提示及「设置 → 智能体 / 后端服务」状态页。
4. **本机 CLI 路径信息**（涉及外部智能体时）：
   - Windows（PowerShell）：`where.exe codex; where.exe claude; where.exe pi; where.exe agy`
   - macOS / Linux：`which codex claude pi agy`
5. **后端宿主日志关键片段**：检索并截取包含 `warn:`、`fail:`、`Exception`、`Failed to list runtime models`、`AnthropicMessagesBridge` 的日志段落（**回传前请遮蔽任何 API Key、Token 或个人敏感路径**）。
