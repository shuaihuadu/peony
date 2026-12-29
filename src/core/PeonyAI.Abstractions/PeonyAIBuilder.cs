// Copyright (c) ShuaiHua Du. All rights reserved.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace PeonyAI;

/// <summary>
/// 保存应用启动时的服务注册表和配置，方便按顺序装配 Peony AI 的各个模块。
/// </summary>
public sealed class PeonyAIBuilder
{
    /// <summary>
    /// 获取当前应用的服务注册表（用于注册和查找各功能模块）。
    /// </summary>
    public IServiceCollection Services { get; }

    /// <summary>
    /// 获取当前应用的配置信息。
    /// </summary>
    public IConfiguration Configuration { get; }

    /// <summary>
    /// 创建 <see cref="PeonyAIBuilder"/> 实例。
    /// </summary>
    /// <param name="services">应用的服务注册表。</param>
    /// <param name="configuration">应用的配置信息。</param>
    internal PeonyAIBuilder(IServiceCollection services, IConfiguration configuration)
    {
        this.Services = services;
        this.Configuration = configuration;
    }
}
