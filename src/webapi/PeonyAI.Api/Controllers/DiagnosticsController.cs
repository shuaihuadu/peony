// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI.Controllers;

/// <summary>本地宿主诊断信息接口。</summary>
/// <param name="logBuffer">进程内脱敏日志环形缓冲区。</param>
[ApiController]
[Route("api/diagnostics")]
public sealed class DiagnosticsController(HostLogBuffer logBuffer) : ControllerBase
{
    /// <summary>获取本地宿主最近的脱敏运行日志。</summary>
    /// <returns>按时间顺序排列的日志行列表。</returns>
    [HttpGet("logs")]
    public IActionResult GetLogs() => this.Ok(new { lines = logBuffer.GetEntries() });
}
