// Copyright (c) ShuaiHua Du. All rights reserved.

using Microsoft.Extensions.AI;

namespace PeonyAI;

/// <summary>
/// 定义系统内置工具的扩展注册契约。
/// </summary>
public interface IBuiltInToolProvider
{
    /// <summary>
    /// 获取当前提供器公开的内置工具描述。
    /// </summary>
    BuiltInToolDescriptor Descriptor { get; }

    /// <summary>
    /// 为当前任务执行上下文构造可供模型调用的 <see cref="AITool"/> 实例；纯描述型占位工具可返回 <see langword="null"/>。
    /// </summary>
    /// <param name="context">单轮任务执行上下文。</param>
    /// <returns>构造好的工具实例，或 <see langword="null"/>。</returns>
    AITool? CreateTool(BuiltInToolExecutionContext context) => null;
}
