// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 集中定义 Peony AI 所有业务错误码，前后端统一按这些固定错误码识别失败原因。
/// </summary>
public static class PeonyErrors
{
    /// <summary>
    /// 获取未填写对话内容（提示词为空）的错误。
    /// </summary>
    public static ErrorDescriptor PromptRequired { get; } = new("task.prompt_required", ErrorKind.InvalidRequest);

    /// <summary>
    /// 获取对话标题为空或超过长度上限的错误。
    /// </summary>
    public static ErrorDescriptor InvalidTaskTitle { get; } = new("task.invalid_title", ErrorKind.InvalidRequest);

    /// <summary>
    /// 获取对话仍在运行或等待确认、暂时不能删除的错误。
    /// </summary>
    public static ErrorDescriptor TaskDeleteUnavailable { get; } = new("task.delete_unavailable", ErrorKind.Conflict);

    /// <summary>
    /// 获取当前操作必须先选择工作文件夹的错误。
    /// </summary>
    public static ErrorDescriptor TaskWorkspaceRequired { get; } = new("task.workspace_required", ErrorKind.InvalidRequest);

    /// <summary>
    /// 获取当前智能体不支持在对话中途更换工作文件夹的错误。
    /// </summary>
    public static ErrorDescriptor TaskWorkspaceFixed { get; } = new("task.workspace_fixed", ErrorKind.Conflict);

    /// <summary>
    /// 获取发送消息时所选文件夹已过期的错误，需要刷新后重试。
    /// </summary>
    public static ErrorDescriptor TaskWorkspaceChanged { get; } = new("task.workspace_changed", ErrorKind.Conflict);

    /// <summary>
    /// 获取当前回复不满足重新生成条件的错误。
    /// </summary>
    public static ErrorDescriptor TaskReplyUnavailable { get; } = new("task.reply_unavailable", ErrorKind.Conflict);

    /// <summary>
    /// 获取点赞或点踩反馈值无效的错误。
    /// </summary>
    public static ErrorDescriptor InvalidTaskReplyFeedback { get; } = new("task.invalid_reply_feedback", ErrorKind.InvalidRequest);

    /// <summary>
    /// 获取保存智能体时未填写名称的错误。
    /// </summary>
    public static ErrorDescriptor AgentNameRequired { get; } = new("agent.name_required", ErrorKind.InvalidRequest);

    /// <summary>
    /// 获取消息通道配置无效或提供方未注册的错误。
    /// </summary>
    public static ErrorDescriptor InvalidChannelConfiguration { get; } = new("channel.invalid_configuration", ErrorKind.InvalidRequest);

    /// <summary>
    /// 获取未填写文件夹路径的错误。
    /// </summary>
    public static ErrorDescriptor FolderPathRequired { get; } = new("folder.path_required", ErrorKind.InvalidRequest);

    /// <summary>
    /// 获取本机磁盘上找不到目标文件夹的错误。
    /// </summary>
    public static ErrorDescriptor DirectoryNotFound { get; } = new("folder.directory_not_found", ErrorKind.InvalidRequest);

    /// <summary>
    /// 获取找不到已登记文件夹记录的错误。
    /// </summary>
    public static ErrorDescriptor FolderNotFound { get; } = new("folder.not_found", ErrorKind.NotFound);

    /// <summary>
    /// 获取未填写技能目录路径的错误。
    /// </summary>
    public static ErrorDescriptor SkillPathRequired { get; } = new("skill.path_required", ErrorKind.InvalidRequest);

    /// <summary>
    /// 获取模型服务格式、平台与认证方式组合不受支持的错误。
    /// </summary>
    public static ErrorDescriptor UnsupportedModelProvider { get; } = new("model.unsupported_provider", ErrorKind.InvalidRequest);

    /// <summary>
    /// 获取只有 Azure 平台才支持 Entra 身份认证的错误。
    /// </summary>
    public static ErrorDescriptor UnsupportedEntraAuthentication { get; } = new("model.entra_requires_azure_openai", ErrorKind.InvalidRequest);

    /// <summary>
    /// 获取 Azure 服务地址格式无效的错误。
    /// </summary>
    public static ErrorDescriptor InvalidAzureEndpoint { get; } = new("model.invalid_azure_endpoint", ErrorKind.InvalidRequest);

    /// <summary>
    /// 获取 Azure 模型未填写部署名称的错误。
    /// </summary>
    public static ErrorDescriptor DeploymentRequired { get; } = new("model.deployment_required", ErrorKind.InvalidRequest);

    /// <summary>
    /// 获取租户编号或客户端编号格式无效的错误。
    /// </summary>
    public static ErrorDescriptor InvalidClientIdentity { get; } = new("model.invalid_client_identity", ErrorKind.InvalidRequest);

    /// <summary>
    /// 获取 Azure CLI 租户编号格式无效的错误。
    /// </summary>
    public static ErrorDescriptor InvalidTenantId { get; } = new("model.invalid_tenant_id", ErrorKind.InvalidRequest);

    /// <summary>
    /// 获取 Azure CLI 订阅编号无效或在当前认证方式下不适用的错误。
    /// </summary>
    public static ErrorDescriptor InvalidSubscriptionId { get; } = new("model.invalid_subscription_id", ErrorKind.InvalidRequest);

    /// <summary>
    /// 获取定时计划填写了无法识别时区的错误。
    /// </summary>
    public static ErrorDescriptor UnsupportedTimeZone { get; } = new("schedule.unsupported_time_zone", ErrorKind.InvalidRequest);

    /// <summary>
    /// 获取定时计划执行频率或时间规则无效的错误。
    /// </summary>
    public static ErrorDescriptor InvalidScheduleTrigger { get; } = new("schedule.invalid_trigger", ErrorKind.InvalidRequest);

    /// <summary>
    /// 获取该智能体不支持自定义外部 CLI 可执行文件路径的错误。
    /// </summary>
    public static ErrorDescriptor AgentExecutableUnsupported { get; } = new("agent.executable_unsupported", ErrorKind.InvalidRequest);

    /// <summary>
    /// 获取指定的外部 CLI 可执行文件在本机磁盘上不存在或不是绝对路径的错误。
    /// </summary>
    public static ErrorDescriptor AgentExecutableNotFound { get; } = new("agent.executable_not_found", ErrorKind.InvalidRequest);

    /// <summary>
    /// 获取服务内部发生意外异常的通用错误。
    /// </summary>
    public static ErrorDescriptor InternalError { get; } = new("common.internal_error", ErrorKind.Internal);
}
