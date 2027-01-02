// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Controllers;

/// <summary>消息通道密钥同步请求载荷。</summary>
/// <param name="Secrets">按字段名映射的敏感凭据字典；值为空时清除该字段。</param>
public sealed record SetChannelSecretsRequest(IReadOnlyDictionary<string, string?> Secrets);
