// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Persistence.EntityFrameworkCore;

/// <summary>表示模型提供方的连接与认证配置；密钥由操作系统安全存储管理，不保存到本实体。</summary>
[Comment("模型提供方配置，不含密钥")]
internal sealed class ModelProviderEntity
{
    /// <summary>获取或设置模型提供方的唯一标识。</summary>
    [Key, Required, Comment("提供方标识")]
    public required string Id { get; set; }

    /// <summary>获取或设置模型提供方的展示名称。</summary>
    [Required, Comment("展示名称")]
    public required string Name { get; set; }

    /// <summary>获取或设置模型提供方使用的协议类型。</summary>
    [Comment("协议类型")]
    public ModelApiFormat ApiFormat { get; set; }

    /// <summary>获取或设置服务端点类型。</summary>
    [Comment("服务端点类型")]
    public ModelEndpointType EndpointType { get; set; }

    /// <summary>获取或设置服务端点；未指定时为 <see langword="null"/>。</summary>
    [Comment("服务端点")]
    public string? BaseUrl { get; set; }

    /// <summary>获取或设置默认使用的模型名称。</summary>
    [Required, Comment("默认模型")]
    public required string DefaultModel { get; set; }

    /// <summary>获取或设置模型提供方是否启用。</summary>
    [Comment("是否启用")]
    public bool Enabled { get; set; }

    /// <summary>获取或设置配置最近一次更新的时间。</summary>
    [Comment("更新时间")]
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// 获取或设置连接模型提供方时使用的认证方式。
    /// </summary>
    [Comment("认证方式")]
    public ModelAuthenticationMethod AuthenticationMethod { get; set; }

    /// <summary>
    /// 获取或设置平台与认证方式专属的非敏感扩展参数（JSON 对象文本，不含任何密钥）；未配置时为 <see langword="null"/>。
    /// </summary>
    [Comment("平台与认证扩展配置（JSON，不含密钥）")]
    public string? Options { get; set; }
}
