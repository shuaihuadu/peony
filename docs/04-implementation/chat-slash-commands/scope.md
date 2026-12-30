---
id: scope-chat-slash-commands
title: 聊天窗口 / Slash Command 实施范围
document_type: implementation-scope
status: draft
authors:
  - name: GitHub Copilot
    role: agent
reviewers: []
created: 2026-12-31
updated: 2026-12-31
---

<!-- markdownlint-disable MD025 -->

# 聊天窗口 `/` Slash Command 实施范围

## 1. 目标

在主页对话输入框中提供 `/` 斜杠命令联想面板与执行机制：
- 支持内置快捷操作（新建对话、清空草稿、切换文件夹/智能体/模型/协作模式/思考深度、停止运行）；
- 支持通过 `/<skill-name>` 选取本机已启用的 `SKILL.md` 技能，并以可移除的技能芯片（Option B）挂载到本轮请求；
- 对未匹配 Peony 内置快捷操作的 `/xxx`（如 Claude Code / Codex 原生斜杠命令）保持原样透传给当前智能体，不拦截不报错。

## 2. 现有能力复用

- `hostClient.listSkills()`（`GET /api/skills`）：获取本机已扫描的 `SkillDescriptor` 列表并过滤 `enabled === true`。
- `home-view.tsx` 既有状态与弹窗：`openPopover`（`folder` / `agent` / `model` / `reasoning` / `mode`）、`draftMode`、`draftReasoningEffort`、`reasoningStops`、`stopTask`、`attachedFiles`。
- `attached-files` / `attached-chip` 芯片区视觉体系与 `resources.ts` 双语资源。

## 3. 新增与修改边界

- 新增 `src/app/desktop/src/views/slash-commands.ts`：纯逻辑模块（光标处 `/query` 触发解析、统一 `SlashCommand` 注册表、模糊匹配与排序、`/mode` / `/effort` 参数解析、带技能芯片的提示词拼装）。
- 新增 `src/app/desktop/src/views/slash-command-popover.tsx`：独立分组命令面板组件，支持 `↑`/`↓`/`Enter`/`Tab`/`Esc` 键盘导航与双语/浅深色适配。
- 新增 `src/app/desktop/src/views/slash-commands.test.ts`：Vitest 单元测试。
- 修改 `src/app/desktop/src/views/home-view.tsx`、`src/app/desktop/src/shared/i18n/resources.ts`、`src/app/desktop/src/styles/app.css`：接入技能芯片、命令弹窗与直接回车命令分发。

## 4. 不包含范围

- 不修改后端数据库结构或破坏现有 `POST /api/tasks` / `POST /api/tasks/{id}/messages` 契约。
- 不在首期向外部运行时动态抓取其私有命令列表（保持未知 `/xxx` 直接透传）。
