// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 描述智能体运行时支持哪些交互能力，供后端编排与桌面界面统一判断，避免按名称硬编码。
/// </summary>
/// <param name="SupportsStreaming">获取是否支持边生成边输出流式回复。</param>
/// <param name="SupportsApproval">获取是否支持在敏感操作前弹出确认卡片。</param>
/// <param name="SupportsSessionResume">获取是否支持在同一文件夹内继续上次的原生会话。</param>
/// <param name="SupportsCustomInstructions">获取是否支持自定义系统指令。</param>
/// <param name="SupportsFolderlessChat">获取是否支持不选择工作文件夹直接进行纯文本对话。</param>
/// <param name="SupportsReplyRegeneration">获取是否支持为最新一轮文本回复生成备选内容。</param>
public sealed record AgentCapabilities(
    bool SupportsStreaming,
    bool SupportsApproval,
    bool SupportsSessionResume,
    bool SupportsCustomInstructions,
    bool SupportsFolderlessChat = false,
    bool SupportsReplyRegeneration = false);
