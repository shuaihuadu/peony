---
id: model-api-formats-extensible-cloud-providers
title: 模型配置可扩展云厂商底座与预设目录（阶段 1）
document_type: task-brief
status: draft
authors:
  - name: GitHub Copilot
    role: agent
reviewers: []
created: 2026-12-29
updated: 2026-12-29
---

<!-- markdownlint-disable MD025 -->

# 模型配置可扩展云厂商底座与预设目录（阶段 1）· AI 任务简报

## 1. 目标与依据

- **目标**：将模型配置升级为「厂商预设 + 平台端点规则 + 独立认证策略 + 协议适配」四层正交底座：
  1. 持久化与领域模型支持可扩展的非敏感配置项（`Options`）与多键安全凭据包，不再每接一家云厂商就加表列。
  2. 补齐 Azure AI Foundry 与 Azure AI Project（支持 `/api/projects/{project}` 路径与 `DefaultAzureCredential` / `AzureCli` / `ClientSecret` / `ApiKey`）端点规则。
  3. 后端提供 `GET /api/models/providers/catalog` 只读目录接口，桌面端「设置 → 模型与密钥」按目录渲染厂商预设和动态字段表单。
- **依据**：[实施范围第 9 节](../scope.md#9-拟议决策可扩展云厂商与预设目录阶段-1)、[需求说明](../../../01-requirements/requirements.md)、[架构设计](../../../02-architecture/architecture.md)、[详细设计](../../../03-detailed-design/detailed-design.md)。
- **现有能力**：复用清单见[实施范围第 9 节](../scope.md#9-拟议决策可扩展云厂商与预设目录阶段-1)。

## 2. 修改范围

- **允许修改或新建**：
  - 抽象层：`src/core/PeonyAI.Abstractions/Core/Models/`（`ModelProviderConfig`、`ModelEndpointType`、`IModelSecretStore` 及新增目录/字段契约类型）。
  - 核心层：`src/core/PeonyAI/Models/`（端点规则策略、连接解析器、内存多键密钥存储、模型目录提供器）、`src/core/PeonyAI/Services/ModelProviderService.cs`、`src/core/PeonyAI/PeonyAIBuilderExtensions.cs`。
  - 持久化层：`src/providers/persistence/PeonyAI.Persistence.EntityFrameworkCore/`（`ModelProviderEntity`、配置与映射）及三个数据库 Provider（SQLite / PostgreSQL / SQL Server）通过 `dotnet ef migrations add` 生成的新增量迁移。
  - API 层：`src/webapi/PeonyAI.Api/Controllers/ModelProvidersController.cs` 及对应请求/响应 DTO。
  - 桌面端：`src/app/desktop/src/shared/network/host-client.ts`、`src/app/desktop/src/shared/i18n/resources.ts`、`src/app/desktop/src/views/settings-view.tsx`（及拆出的模型配置表单子组件）、`src/app/desktop/electron/main.ts`（如有需要保持 `safeStorage` 兼容）。
  - 测试：`tests/PeonyAI.Tests/PeonyMafAndModelsTests.cs`、`tests/PeonyAI.Tests/EntityFrameworkRepositoryTests.cs`、`tests/PeonyAI.Tests/WebApiIntegrationTests.cs`、`src/app/desktop/src/shared/network/host-client.test.ts`、`src/app/desktop/tests/model-provider.spec.ts`。
- **不做与禁止修改**：
  - 不在本轮引入 AWS SDK（Bedrock）或 Google Vertex AI SDK，也不新增 `AwsBedrockConverse` 协议实现（留待阶段 2）。
  - 不改变现有 4 种协议的 SDK 调用逻辑、任务执行链路或 Electron `contextIsolation`/`sandbox` 安全配置。
  - 不手写 EF Migration 文件，不直接操作用户现有开发/安装版数据库。
- **编码前必读**：
  - [AGENTS.md](../../../../AGENTS.md)
  - [Copilot 项目规则](../../../../.github/copilot-instructions.md)
  - [karpathy-guidelines](../../../../.github/skills/karpathy-guidelines/SKILL.md)
  - [C# 规范](../../../../.github/instructions/csharp.instructions.md)
  - [.NET 测试规范](../../../../.github/instructions/dotnet-testing.instructions.md)
  - [桌面端规范](../../../../.github/instructions/desktop.instructions.md)

## 3. 实施步骤与验证

| 步骤 | 实现要求与位置 | 对应验证 |
| --- | --- | --- |
| 1. 抽象契约与多键凭据 | 在 `PeonyAI.Abstractions` 为 `ModelProviderConfig` 增加 `IReadOnlyDictionary<string, string>? Options`（保留 `TenantId`/`ClientId`/`SubscriptionId` 兼容同步）；为 `IModelSecretStore` 增加多键读写（`SetSecrets`/`GetSecrets`），保留既有单键方法兼容；定义预设与字段元数据记录。 | `dotnet build PeonyAI.slnx` 0 错误 0 警告；补充多键读写、清除和单键回退单测。 |
| 2. 持久化扩展列 | 在 `ModelProviderEntity` 增加 `Options`（命名不带 `Json` 后缀），在三个 Provider 中按规范显式映射 JSON 列类型（PostgreSQL `jsonb`、SQL Server `json`、SQLite 文本），使用 `dotnet ef migrations add` 生成增量迁移。 | 临时 SQLite 实测旧库升级与新库读写往返；三个 Provider 执行 `dotnet ef migrations has-pending-model-changes` 检查。 |
| 3. 端点规则与目录服务 | 将 `IModelEndpointRule` 接入 DI 注册；扩展 Azure 端点规则支持 Azure OpenAI、Azure AI Foundry 与 Azure AI Project（含 `/api/projects/{project}` 路径校验与解析）；新增 `ModelProviderCatalog` 输出厂商预设（OpenAI、Anthropic、DeepSeek、Google Gemini、Ollama、Azure OpenAI / Foundry、Azure AI Project、自定义）及各平台/认证方式的动态字段定义。 | `PeonyMafAndModelsTests` 覆盖 Azure Foundry / AI Project 路由与认证校验、多键凭据轮换失效、未知策略拒绝。 |
| 4. WebApi 目录接口 | 在 `ModelProvidersController` 新增 `GET /api/models/providers/catalog`，更新 `PUT /api/models/providers/{id}/secret` 支持单值 `secret` 或多键 `secrets`；保持既有错误码和双语 Problem Details 契约。 | `WebApiIntegrationTests` 覆盖目录接口结构、多键密钥写入与脱敏返回、非法组合 400 校验。 |
| 5. 桌面端预设与动态表单 | 在 `src/app/desktop/src/views/` 拆出独立的模型配置表单子组件，基于 `/api/models/providers/catalog` 渲染厂商预设卡片与动态字段；Electron `safeStorage` 兼容保存与回读多键凭据，不回显明文；同步补齐 `zh-CN` / `en-US` 双语文案与浅深色样式。 | `npm --prefix src/app/desktop run build`、`lint`、`test` 及 `model-provider.spec.ts` 真实 Electron 用例（覆盖预设切换、DeepSeek/Ollama/Azure Foundry/AI Project 保存重载、双语与窄窗口深色）。 |

## 4. 验收与交付

- **完成条件**：
  - 用户在「设置 → 模型与密钥」选择 OpenAI / DeepSeek / Anthropic / Ollama 等预设时，自动填好协议、端点和默认认证，只需填 API Key（或无需密钥）和模型名即可保存并测试连接。
  - 选择 Azure AI Foundry 或 Azure AI Project 时，可选 `DefaultAzureCredential`、`AzureCli`、`ClientSecret`、`ApiKey`，表单动态展示所需字段，认证参数变化时自动失效旧缓存与密钥。
  - 现有已保存的模型配置与密钥不受影响，不暴露明文密钥。
- **测试依据**：`tests/PeonyAI.Tests/PeonyMafAndModelsTests.cs`、`tests/PeonyAI.Tests/EntityFrameworkRepositoryTests.cs`、`tests/PeonyAI.Tests/WebApiIntegrationTests.cs`、`src/app/desktop/tests/model-provider.spec.ts`。

```shell
dotnet build PeonyAI.slnx --configuration Release
dotnet test --project tests/PeonyAI.Tests/PeonyAI.Tests.csproj --configuration Release --no-build
npm --prefix src/app/desktop run build
npm --prefix src/app/desktop run lint -- --ignore-pattern 'resources/local-host/**'
npm --prefix src/app/desktop run test
npm --prefix src/app/desktop run test:e2e -- tests/model-provider.spec.ts
```

实施完成后更新 `docs/04-implementation/model-api-formats/scope.md` 对应验证记录。

## 5. 风险与待确认项

- **已确认（2026-12-29）**：Owner 选定 **方案 B（重建精简）**——移除 `model_providers` 表中的 `tenant_id` / `subscription_id` / `client_id` 三个 Azure 专属列，统一收拢为 `options` JSON 列（10 列表结构），并由 EF CLI 重新生成 SQLite、PostgreSQL、SQL Server 三个 Provider 的 `InitialWorkspace` 迁移；开发库不原地升级。
- **首批预设清单**：OpenAI、Anthropic、DeepSeek、Google Gemini、Ollama、Azure OpenAI / AI Foundry、Azure AI Project、自定义兼容接口（共 8 项）。
- **阶段 2 留待后续**：Google Vertex AI 与 AWS Bedrock 的实际 SDK 和认证接入放在阶段 2，届时不再修改数据库结构。
