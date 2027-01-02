---
id: SCOPE-AGENT-MODEL-SELECTION
title: 对话窗口智能体模型选择策略与运行时自有模型加载
document_type: scope
status: draft
authors:
  - name: GitHub Copilot
    role: agent
reviewers: []
created: 2026-12-30
updated: 2026-12-30
---

<!-- markdownlint-disable MD025 -->

# 对话窗口智能体模型选择策略与运行时自有模型加载 · 实施范围

## 1. 目标与依据

- **目标**：在聊天窗口中按智能体类型实施清晰的模型选择策略，支持加载外部运行时（Codex、GitHub Copilot、Claude Code、Google Antigravity）各自本机已配置的自有模型列表，并按模型能力联动推理程度滑块，同时区分「使用运行时自有模型」与「使用 Peony 配置的 AI 模型」两种执行路径。
- **依据**：
  - [docs/02-architecture/architecture.md](../../02-architecture/architecture.md)
  - [docs/03-detailed-design/detailed-design.md](../../03-detailed-design/detailed-design.md)
  - [docs/04-implementation/model-api-formats/scope.md](../model-api-formats/scope.md)

## 2. 智能体模型选择策略矩阵

| 智能体 | 策略类型 | 运行时自有模型列表来源 | 是否支持 Peony「AI模型」 | 未传 `modelProviderId` 时的后端行为 |
| --- | --- | --- | --- | --- |
| **Peony（内置）** | `PeonyOnly`（必选 Peony 模型） | 不适用 | 是（必选） | 使用智能体默认绑定模型，否则取第一个已启用 Peony 模型 |
| **自定义智能体** | `PeonyOnly`（必选 Peony 模型） | 不适用 | 是（必选） | 使用智能体默认绑定模型，否则取第一个已启用 Peony 模型 |
| **Pi Agent** | `PeonyOnly`（必选 Peony 模型） | 不适用 | 是（必选） | 自动回退到第一个已启用 Peony 模型（本地 `/compat/anthropic/{providerId}` 桥接） |
| **Codex** | `RuntimeOrPeony`（二选一） | `codex app-server` 的 `model/list` JSON-RPC（含 `supportedReasoningEfforts`） | 是（支持通过配置/桥接覆盖） | 走 Codex 本机默认配置与所选自有 `modelId` |
| **Claude Code** | `RuntimeOrPeony`（二选一） | 读取本机 `~/.claude/settings.json` 中的 `model` 及 `ANTHROPIC_DEFAULT_*_MODEL` 映射（含默认别名） | 是（`/compat/anthropic/{providerId}` 桥接） | 走 Claude Code 本机配置与所选自有 `modelId`，不劫持路由 |
| **GitHub Copilot** | `RuntimeOrPeony`（二选一） | `Microsoft.Copilot.SDK` `CopilotClient.ListModelsAsync()`（含 `SupportedReasoningEfforts`） | 是（通过 `SessionInferenceOptions.DefaultProvider` 指向本地 `/compat/anthropic/{providerId}`） | 走 Copilot 账号自带模型与所选自有 `modelId` |
| **Google Antigravity (`agy`)** | `RuntimeOnly`（仅限自身模型） | `agy models`（本机已通过 `agy login` 登录时） | 否（CLI 强绑定 Google 账号与托管后端，不支持自定义模型） | 走 `agy` 本机账号模型 |

### 对话窗口交互约定

1. **`PeonyOnly`（Peony / 自定义智能体 / Pi Agent）**：模型下拉框仅展示 Peony「设置 → AI模型」中已启用的模型（及底部「管理 AI 模型」入口），必选一项。
2. **`RuntimeOrPeony`（Codex / Claude Code / GitHub Copilot）**：模型下拉框分两组展示：
   - **分组 1：运行时自有模型**（例如 `Codex 模型` / `Claude Code 模型` / `Copilot 模型`），选中后提交 `modelProviderId = null`、`modelId = <运行时模型 id>`；若运行时未返回列表但可用，提供「使用运行时默认模型」项。
   - **分组 2：Peony AI 模型**（来自「设置 → AI模型」），选中后提交 `modelProviderId = <provider.id>`、`modelId = <provider.defaultModel>`。
3. **`RuntimeOnly`（Google Antigravity）**：仅展示运行时自有模型分组（无 Peony AI 模型分组）。
4. **推理程度滑块统一策略（方式 A，后端下发、前端零硬编码）**：
   - **优先级 1（运行时自有模型精确声明）**：Codex / GitHub Copilot / Claude Code 返回每个模型的 `supportedReasoningEfforts`；明确不支持推理的模型返回空数组 `[]`，前端自动隐藏滑块。
   - **优先级 2（Peony AI 模型自动推导）**：后端在 `ModelProviderConfig.SupportedReasoningEfforts` 按协议与常见模型自动推导（Anthropic/Claude 为 `[Low, Medium, High, ExtraHigh]`，Gemini 为 `[None, Low, Medium, High]`，常见非推理旧模型如 `gpt-4o` / `gpt-4.1` / `deepseek-chat` 为 `[]` 自动隐藏，其余推理/兼容模型为 `[None, Low, Medium, High, ExtraHigh]`），不在设置表单增加额外字段。
   - **优先级 3（运行时默认策略兜底）**：`AgentModelCatalog.DefaultReasoningEfforts` 声明每个运行时的默认支持档位（如 Antigravity 为 `[]`，Claude Code / Codex / Copilot 为 `[Low, Medium, High, ExtraHigh]`，Peony / Pi Agent 为 5 档）；当所选模型未单独返回档位时使用该默认值。

## 3. 当前基线与复用

| 路径 / 符号 | 当前能力 | 复用或调整方式 |
| --- | --- | --- |
| `PeonyAI.Abstractions/Core/Agents/` | 定义 `IAgentAdapter`、`AgentDescriptor`、`AgentRunRequest`、`AgentReasoningEffort` | 新增可选接口 `IRuntimeModelCatalogProvider` 及模型目录契约 `AgentRuntimeModelInfo`、`AgentModelCatalog`、`AgentModelSelectionPolicy` |
| `PeonyAI/Agents/ExternalAgentEnvironmentResolver.cs` | 为 `claude-code`、`pi-agent` 注入子进程环境变量，当前未传 `ModelProviderId` 时对所有策略自动回退 | 调整为仅对 `PeonyOnly` 策略（如 `pi-agent`）在 `ModelProviderId` 为空时自动回退；`claude-code` / `github-copilot` / `codex` 仅在显式传入 `ModelProviderId` 时才接管模型路由 |
| `PeonyAI/Services/AgentService.cs` & `AgentsController.cs` | 提供 `GET /api/agents` 目录查询 | 新增 `GET /api/agents/{id}/models`（带短时内存缓存与失败降级），返回智能体策略与运行时自有模型列表 |
| `PeonyAI.Codex/CodexAgentAdapter.cs` | 通过 `codex app-server` 执行 `thread/start` 与 `turn/start` | 实现 `IRuntimeModelCatalogProvider`（调用 `model/list`）；在 `thread/start` / `turn/start` 透传 `model`，并支持 Peony 模型覆盖 |
| `PeonyAI.GithubCopilot/GithubCopilotAgentAdapter.cs` | 基于 `Microsoft.Copilot.SDK` 创建/续跑会话 | 实现 `IRuntimeModelCatalogProvider`（调用 `ListModelsAsync()`）；透传 `SessionOptionsBase.Model`，选 Peony 模型时配置 `SessionInferenceOptions.DefaultProvider` |
| `PeonyAI.ClaudeCode/ClaudeCodeAgentAdapter.cs` | 构造 `claude` CLI 参数与 `--settings` 覆盖 | 实现 `IRuntimeModelCatalogProvider`（读取 `~/.claude/settings.json`）；仅在注入了 Peony 桥接环境变量时才写 `--settings` 覆盖 |
| `PeonyAI.Antigravity/AntigravityAgentAdapter.cs` | 通过 `agy acp` 驱动 Antigravity | 声明 `RuntimeOnly` 策略并尽力解析 `agy models`（未登录或无输出时安全返回空列表） |
| `src/app/desktop/src/views/home-view.tsx` | 展示智能体、模型下拉与推理程度滑块 | 按 `GET /api/agents/{id}/models` 返回的策略与自有模型列表分组渲染，正确提交 `modelProviderId` / `modelId` 并联动滑块 |

## 4. 范围

- **包含**：
  - 抽象层模型策略与运行时模型目录契约。
  - 后端 `GET /api/agents/{id}/models` 接口与进程内缓存。
  - Codex、GitHub Copilot、Claude Code、Google Antigravity 的自有模型查询与透传；GitHub Copilot / Claude Code / Pi Agent 走 Peony AI 模型桥接；Codex 选自有模型直连、选 Peony 模型按配置覆盖。
  - 桌面端聊天窗口分组模型选择器与推理程度滑块联动。
  - 对应后端 MSTest 单元测试与桌面端构建/Lint/E2E 验证。
- **不包含**：
  - 在设置页中编辑外部 CLI 原生配置文件（如 `~/.codex/config.toml`、`~/.claude/settings.json`）。
  - 为 Google Antigravity 实现第三方自定义模型桥接（底层 CLI 不支持）。

## 5. 完成条件

- `dotnet build PeonyAI.slnx -c Release --no-restore` 0 错误 0 警告，全部 MSTest 通过（含新增的模型策略、自有模型解析、环境变量接管边界单测）。
- `npm --prefix src/app/desktop run lint`、`test`、`build` 及 `test:e2e` 全部通过。
- 在桌面端切换不同智能体时，模型下拉框按上述策略正确分组展示；选择 Codex / Claude Code / GitHub Copilot 自有模型时不劫持本机配置，选择 Peony AI 模型时走本地桥接。
