# Peony AI 测试体系

本目录维护 Peony AI 的测试指引、质量规范与完整功能测试用例，面向测试人员与开发者共同使用。需求与设计依据见 [需求说明](../01-requirements/requirements.md)、[架构设计](../02-architecture/architecture.md) 与 [详细设计](../03-detailed-design/detailed-design.md)。

## 文档入口

| 文档 | 内容 |
| --- | --- |
| [测试指引与规范](testing-guide.md) | 环境准备、三平台打包与启动、自动化测试执行、跨平台专项排查与缺陷提报规范 |
| [功能测试用例集](test-cases.md) | 覆盖全部模块与 Windows / macOS / Linux 三平台的完整手工与端到端测试用例（P0 / P1 / P2） |

## 测试分层

```mermaid
flowchart TB
    L1["L1 · 单元测试与集成测试<br/>MSTest (PeonyAI.Tests) · Vitest (desktop)"]
    L2["L2 · 桌面端自动化 E2E<br/>Playwright + Electron (src/app/desktop/tests)"]
    L3["L3 · 真实模型与外部运行时回归<br/>Peony / Codex / Claude Code / GitHub Copilot / Pi Agent / Antigravity"]
    L4["L4 · 三平台安装包实机验收<br/>Windows (.exe) · macOS (.dmg/.zip) · Linux (.AppImage/.deb/.rpm)"]
    L1 --> L2 --> L3 --> L4
```

## 优先级定义

- **P0（发布阻塞）**：核心启动、数据与凭据安全、默认工作区、主流模型对话、文件审批与恢复、外部运行时可用性及三平台安装启动。任意 P0 失败均不得发布。
- **P1（核心功能）**：自定义智能体、思考深度、外部运行时自带/自定义模型切换、Claude Code 角色模型分工、Skills/MCP、定时任务、对话管理与双语/主题切换。
- **P2（边界与体验）**：异常网络/断连重连、窄窗口布局、极端路径（含空格与中文）、自定义 CLI 路径覆写与恢复、大文件/空态与边界校验。

## 发布准出标准（Release Gate）

1. **后端构建与测试**：`dotnet build PeonyAI.slnx -c Release` 无警告/错误，`PeonyAI.Tests` 全部通过（0 失败、0 跳过）。
2. **前端构建与测试**：`npm --prefix src/app/desktop run build`、`npm --prefix src/app/desktop test -- --run` 与核心 E2E 全部通过。
3. **手工用例通过率**：[功能测试用例集](test-cases.md) 中所有 **P0 用例 100% 通过**，P1 用例无未确认的严重缺陷，未执行项须明确说明环境前置条件。
4. **三平台实机验收**：Windows（x64）、macOS（arm64/x64）、Linux（x64）均完成安装包启动、密钥持久化与退出子进程清理检查。
