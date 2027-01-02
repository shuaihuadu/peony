// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Agents.GithubCopilot;

/// <summary>
/// 提供将 GitHub Copilot 适配器注册到依赖注入容器的扩展方法。
/// </summary>
public static class GithubCopilotServiceCollectionExtensions
{
    /// <summary>
    /// 注册 <see cref="GithubCopilotAgentAdapter"/> 作为智能体适配器。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <returns>更新后的服务集合。</returns>
    public static IServiceCollection AddPeonyAIGithubCopilot(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IAgentAdapter, GithubCopilotAgentAdapter>();
        services.AddSingleton(new IntegratedAgentPackageDescriptor(
            "github-copilot",
            "builtin",
            ManualGuidance: "GitHub Copilot 使用应用内置的官方 SDK 运行时，随 Peony 版本一并更新。"));
        return services;
    }
}
