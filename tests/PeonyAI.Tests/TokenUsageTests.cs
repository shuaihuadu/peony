// Copyright (c) ShuaiHua Du. All rights reserved.

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using PeonyAI.Agents.ClaudeCode;
using PeonyAI.Agents.Codex;
using PeonyAI.Persistence.EntityFrameworkCore.Sqlite;

namespace PeonyAI.Tests;

[TestClass]
public sealed class TokenUsageTests
{
    [TestMethod]
    public void RunUsageAccumulator_AddCall_AccumulatesMultipleCalls()
    {
        RunUsageAccumulator acc = new();
        acc.AddCall("gpt-5.4", inputTokens: 100, outputTokens: 40, cachedInputTokens: 20);
        acc.AddCall("gpt-5.4", inputTokens: 250, outputTokens: 60, cachedInputTokens: 50);

        RunCompletedEvent evt = acc.BuildCompletedEvent("Completed");
        Assert.AreEqual("gpt-5.4", evt.ModelId);
        Assert.AreEqual(350L, evt.InputTokenCount);
        Assert.AreEqual(100L, evt.OutputTokenCount);
        Assert.AreEqual(70L, evt.CachedInputTokenCount);
        Assert.AreEqual(450L, evt.TotalTokenCount);
    }

    [TestMethod]
    public void RunUsageAccumulator_SetTurnTotal_ReplacesInsteadOfDoubleCounting()
    {
        RunUsageAccumulator acc = new();
        acc.SetTurnTotal("claude-sonnet-4-5", inputTokens: 500, outputTokens: 100, cachedInputTokens: 200);
        acc.SetTurnTotal("claude-sonnet-4-5", inputTokens: 800, outputTokens: 220, cachedInputTokens: 300);

        RunCompletedEvent evt = acc.BuildCompletedEvent("Completed");
        Assert.AreEqual("claude-sonnet-4-5", evt.ModelId);
        Assert.AreEqual(800L, evt.InputTokenCount);
        Assert.AreEqual(220L, evt.OutputTokenCount);
        Assert.AreEqual(300L, evt.CachedInputTokenCount);
        Assert.AreEqual(1020L, evt.TotalTokenCount);
    }

    [TestMethod]
    public void RunUsageAccumulator_WithoutUsage_KeepsCountsNull()
    {
        RunUsageAccumulator acc = new();
        RunCompletedEvent evt = acc.BuildCompletedEvent("Completed", fallbackModelId: "pi-default");

        Assert.AreEqual("pi-default", evt.ModelId);
        Assert.IsNull(evt.InputTokenCount);
        Assert.IsNull(evt.OutputTokenCount);
        Assert.IsNull(evt.TotalTokenCount);
    }

    [TestMethod]
    public void ClaudeCodeAgentAdapter_ParseStreamLine_ExtractsResultUsageAndModel()
    {
        string line = """
            {"type":"result","is_error":false,"result":"Done","usage":{"input_tokens":120,"cache_read_input_tokens":300,"cache_creation_input_tokens":80,"output_tokens":95},"modelUsage":{"claude-sonnet-4-5":{"inputTokens":500,"outputTokens":95}}}
            """;

        IReadOnlyList<AgentRunEvent> events = ClaudeCodeAgentAdapter.ParseStreamJsonLine(line);
        Assert.HasCount(1, events);
        RunCompletedEvent completed = (RunCompletedEvent)events[0];
        Assert.AreEqual("claude-sonnet-4-5", completed.ModelId);
        Assert.AreEqual(500L, completed.InputTokenCount);
        Assert.AreEqual(95L, completed.OutputTokenCount);
        Assert.AreEqual(300L, completed.CachedInputTokenCount);
        Assert.AreEqual(595L, completed.TotalTokenCount);
    }

    [TestMethod]
    public void CodexAgentAdapter_ExtractsUsageFromAppServerAndJsonl()
    {
        string appServerUpdate = """
            {"jsonrpc":"2.0","method":"thread/tokenUsage/updated","params":{"threadId":"thr_1","tokenUsage":{"last":{"inputTokens":400,"cachedInputTokens":150,"outputTokens":80,"totalTokens":480}}}}
            """;
        CodexAppServerFrame frame = CodexAgentAdapter.ParseAppServerMessage(appServerUpdate);
        Assert.IsNotNull(frame.TokenUsage);
        Assert.AreEqual(400L, frame.TokenUsage.InputTokens);
        Assert.AreEqual(80L, frame.TokenUsage.OutputTokens);
        Assert.AreEqual(150L, frame.TokenUsage.CachedInputTokens);
        Assert.AreEqual(480L, frame.TokenUsage.TotalTokens);

        string jsonlCompleted = """
            {"type":"turn.completed","usage":{"input_tokens":600,"cached_input_tokens":200,"output_tokens":150}}
            """;
        IReadOnlyList<AgentRunEvent> jsonlEvents = CodexAgentAdapter.ParseJsonlLine(jsonlCompleted);
        Assert.HasCount(1, jsonlEvents);
        RunCompletedEvent completed = (RunCompletedEvent)jsonlEvents[0];
        Assert.AreEqual(600L, completed.InputTokenCount);
        Assert.AreEqual(150L, completed.OutputTokenCount);
        Assert.AreEqual(200L, completed.CachedInputTokenCount);
        Assert.AreEqual(750L, completed.TotalTokenCount);

        string threadStartResult = """
            {"jsonrpc":"2.0","id":2,"result":{"thread":{"id":"thr_42"},"model":"gpt-6.1-sol"}}
            """;
        CodexAppServerFrame threadFrame = CodexAgentAdapter.ParseAppServerMessage(threadStartResult);
        Assert.AreEqual("thr_42", threadFrame.ThreadId);
        Assert.AreEqual("gpt-6.1-sol", threadFrame.ModelId);
    }

    [TestMethod]
    public async Task UsageRepository_AggregatesByWindowAgentAndModel_AndSurvivesTaskDeletionAsync()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"peony-usage-test-{Guid.CreateVersion7():N}");
        Directory.CreateDirectory(tempDir);
        string dbPath = Path.Combine(tempDir, "usage.db");
        try
        {
            ServiceCollection services = new();
            services.AddPeonyAISqliteStorage(dbPath);
            await using ServiceProvider provider = services.BuildServiceProvider();
            await provider.GetRequiredService<IDatabaseMigrator>().MigrateAsync().ConfigureAwait(false);

            IUsageRepository usageRepo = provider.GetRequiredService<IUsageRepository>();
            IFolderRepository folders = provider.GetRequiredService<IFolderRepository>();
            ITaskRepository tasks = provider.GetRequiredService<ITaskRepository>();

            FolderInfo folder = await folders.UpsertFolderAsync(tempDir, "UsageTest").ConfigureAwait(false);
            TaskRecord task = await tasks.CreateTaskAsync(folder.Id, "Temp Task", "peony", AgentExecutionMode.PlanOnly, "completed").ConfigureAwait(false);

            DateTimeOffset now = DateTimeOffset.UtcNow;
            await usageRepo.RecordAsync(new UsageRecord(Guid.CreateVersion7(), task.Id, "peony", "gpt-5.4", 1000, 300, 200, 1300, 1200, now)).ConfigureAwait(false);
            await usageRepo.RecordAsync(new UsageRecord(Guid.CreateVersion7(), Guid.CreateVersion7(), "copilot-cli", "claude-sonnet-4-5", 2000, 500, 400, 2500, 2400, now.AddDays(-2))).ConfigureAwait(false);
            await usageRepo.RecordAsync(new UsageRecord(Guid.CreateVersion7(), Guid.CreateVersion7(), "pi-agent", null, null, null, null, null, 800, now.AddDays(-20))).ConfigureAwait(false);

            // 删除关联任务，验证用量历史不会随对话删除而丢失
            await tasks.DeleteTaskAsync(task.Id).ConfigureAwait(false);

            UsageSummary all = await usageRepo.GetSummaryAsync().ConfigureAwait(false);
            Assert.AreEqual(3, all.RunCount);
            Assert.AreEqual(2, all.ReportedRunCount);
            Assert.AreEqual(3000L, all.InputTokens);
            Assert.AreEqual(800L, all.OutputTokens);
            Assert.AreEqual(600L, all.CachedInputTokens);
            Assert.AreEqual(3800L, all.TotalTokens);
            Assert.AreEqual("copilot-cli", all.ByAgent[0].Key);
            Assert.AreEqual("claude-sonnet-4-5", all.ByModel[0].Key);

            UsageSummary last7Days = await usageRepo.GetSummaryAsync(days: 7).ConfigureAwait(false);
            Assert.AreEqual(2, last7Days.RunCount);
            Assert.AreEqual(3800L, last7Days.TotalTokens);

            UsageSummary today = await usageRepo.GetSummaryAsync(days: 1).ConfigureAwait(false);
            Assert.AreEqual(1, today.RunCount);
            Assert.AreEqual(1300L, today.TotalTokens);

            UsageSummary customRange = await usageRepo.GetSummaryAsync(
                days: null,
                from: now.AddDays(-5),
                toExclusive: now.AddDays(-1)).ConfigureAwait(false);
            Assert.AreEqual(1, customRange.RunCount);
            Assert.AreEqual(2500L, customRange.TotalTokens);
            Assert.AreEqual("copilot-cli", customRange.ByAgent[0].Key);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
