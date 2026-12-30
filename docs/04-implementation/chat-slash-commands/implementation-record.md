---
id: implementation-record-chat-slash-commands
title: 聊天窗口 / Slash Command 实施记录
document_type: implementation-record
status: draft
authors:
  - name: GitHub Copilot
    role: agent
reviewers: []
created: 2026-12-31
updated: 2026-12-31
---

<!-- markdownlint-disable MD025 -->

# 聊天窗口 `/` Slash Command 实施记录

## 1. 已实现内容

- **命令注册表与解析引擎**：新增 `src/app/desktop/src/views/slash-commands.ts`，实现光标处 `/query` 触发解析（`parseSlashTrigger`）、触发片段清理（`removeSlashTrigger`）、内置快捷命令与已启用本机 `SkillDescriptor` 统一构建（`buildSlashCommands`）、按名称/别名/说明优先级模糊过滤（`filterSlashCommands`）、直接回车命令与 `/mode` / `/effort` 参数解析，以及技能芯片提示词拼装（`composePromptWithSkills`）。
- **分组命令面板组件**：新增 `src/app/desktop/src/views/slash-command-popover.tsx`，分组展示「快捷操作 / 本机技能」，支持高亮滚动跟随与鼠标悬停/点击。
- **主对话区接入**：在 `src/app/desktop/src/views/home-view.tsx` 接入 `hostClient.listSkills()`、技能芯片区（可单独移除、支持多选）、`↑`/`↓`/`Tab`/`Enter`/`Esc` 键盘导航（兼容 IME `isComposing`），以及未匹配 `/xxx` 自动透传给当前智能体。
- **双语与样式**：在 `src/app/desktop/src/shared/i18n/resources.ts` 与 `src/app/desktop/src/styles/app.css` 补全中英文文案及浅/深色样式。

## 2. 验证结果

- `npx eslint src/views/slash-commands.ts src/views/slash-command-popover.tsx src/views/slash-commands.test.ts src/views/home-view.tsx src/shared/i18n/resources.ts`：0 错误、0 警告。
- `npm --prefix src/app/desktop test -- --run`：7 个测试文件、49/49 通过（含新增 `slash-commands.test.ts` 5 项测试）。
- `npm --prefix src/app/desktop run build`：`tsc -b && electron-vite build` 通过。

## 3. 未验证项

- 实机桌面端 IME 中文输入法回车与多技能芯片发送的端到端视觉体验待在桌面窗口内实测确认。
