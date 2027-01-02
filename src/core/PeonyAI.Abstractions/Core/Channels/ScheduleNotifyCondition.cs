// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 描述定时任务执行结果触发外部通知的条件。
/// </summary>
public enum ScheduleNotifyCondition
{
    /// <summary>不发送外部通知。</summary>
    Never = 0,

    /// <summary>仅在执行失败或取消时通知。</summary>
    OnFailure = 1,

    /// <summary>仅在执行成功时通知。</summary>
    OnSuccess = 2,

    /// <summary>无论成功或失败均发送通知。</summary>
    Always = 3,
}
