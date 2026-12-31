// Copyright (c) ShuaiHua Du. All rights reserved.

using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using PeonyAI.Persistence.EntityFrameworkCore.Sqlite;
using PeonyAI.Channels.Slack;

namespace PeonyAI.Tests;

[TestClass]
public sealed class MessagingChannelTests
{
    [TestMethod]
    public void SlackSocketModeHost_ParseEnvelope_HandlesMentionsDirectMessagesBotsAndApprovals()
    {
        string mentionFrame = """
            {"envelope_id":"env-1","type":"events_api","payload":{"event":{"type":"app_mention","channel":"C123","user":"U001","text":"<@U999BOT> summarize readme","ts":"1700.001"}}}
            """;
        SlackSocketEnvelope mention = SlackSocketModeHost.ParseEnvelope("ch-1", mentionFrame);
        Assert.AreEqual("env-1", mention.EnvelopeId);
        Assert.IsNotNull(mention.Message);
        Assert.AreEqual("C123", mention.Message.ExternalChatId);
        Assert.AreEqual("U001", mention.Message.SenderId);
        Assert.AreEqual("summarize readme", mention.Message.Text);
        Assert.AreEqual("1700.001", mention.Message.ExternalThreadId);

        // Bot messages must be ignored to prevent self-reply loops.
        string botFrame = """
            {"envelope_id":"env-2","type":"events_api","payload":{"event":{"type":"message","channel_type":"im","channel":"D1","user":"U999","bot_id":"B1","text":"echo"}}}
            """;
        SlackSocketEnvelope bot = SlackSocketModeHost.ParseEnvelope("ch-1", botFrame);
        Assert.AreEqual("env-2", bot.EnvelopeId);
        Assert.IsNull(bot.Message);

        // Block Kit approval button click.
        Guid approvalId = Guid.CreateVersion7();
        string approvalFrame = $$$"""
            {"envelope_id":"env-3","type":"interactive","payload":{"type":"block_actions","user":{"id":"U001"},"channel":{"id":"C123"},"message":{"ts":"1700.002","thread_ts":"1700.001"},"actions":[{"action_id":"peony_approve_once","value":"{{{approvalId:N}}}:allow_once"}]}}
            """;
        SlackSocketEnvelope interactive = SlackSocketModeHost.ParseEnvelope("ch-1", approvalFrame);
        Assert.AreEqual("env-3", interactive.EnvelopeId);
        Assert.IsNotNull(interactive.ApprovalAction);
        Assert.AreEqual(approvalId, interactive.ApprovalAction.ApprovalId);
        Assert.AreEqual(ApprovalAction.AllowOnce, interactive.ApprovalAction.Action);
        Assert.AreEqual("U001", interactive.ApprovalAction.SenderId);

        // Disconnect signal.
        SlackSocketEnvelope disconnect = SlackSocketModeHost.ParseEnvelope("ch-1", """{"type":"disconnect","reason":"refresh_requested"}""");
        Assert.IsTrue(disconnect.ShouldReconnect);
    }

    [TestMethod]
    public void SlackOutboundSender_BuildApprovalBlocks_RespectsSingleUse()
    {
        var normal = new ApprovalRequiredEvent(Guid.CreateVersion7(), "Write file", "Modify report.md", "diff...");
        string normalJson = JsonSerializer.Serialize(SlackOutboundSender.BuildApprovalBlocks(normal), JsonDefaults.Web);
        StringAssert.Contains(normalJson, "peony_approve_once");
        StringAssert.Contains(normalJson, "peony_approve_session");
        StringAssert.Contains(normalJson, "peony_approve_deny");

        var singleUse = normal with { SingleUse = true };
        string singleUseJson = JsonSerializer.Serialize(SlackOutboundSender.BuildApprovalBlocks(singleUse), JsonDefaults.Web);
        StringAssert.Contains(singleUseJson, "peony_approve_once");
        Assert.IsFalse(singleUseJson.Contains("peony_approve_session", StringComparison.Ordinal));
    }

    [TestMethod]
    public void OutboundNotificationDispatcher_ShouldNotify_EvaluatesAllConditions()
    {
        Assert.IsFalse(OutboundNotificationDispatcher.ShouldNotify(ScheduleNotifyCondition.Never, "success"));
        Assert.IsFalse(OutboundNotificationDispatcher.ShouldNotify(ScheduleNotifyCondition.Never, "failed"));
        Assert.IsTrue(OutboundNotificationDispatcher.ShouldNotify(ScheduleNotifyCondition.OnFailure, "failed"));
        Assert.IsFalse(OutboundNotificationDispatcher.ShouldNotify(ScheduleNotifyCondition.OnFailure, "success"));
        Assert.IsTrue(OutboundNotificationDispatcher.ShouldNotify(ScheduleNotifyCondition.OnSuccess, "success"));
        Assert.IsFalse(OutboundNotificationDispatcher.ShouldNotify(ScheduleNotifyCondition.OnSuccess, "failed"));
        Assert.IsTrue(OutboundNotificationDispatcher.ShouldNotify(ScheduleNotifyCondition.Always, "success"));
        Assert.IsTrue(OutboundNotificationDispatcher.ShouldNotify(ScheduleNotifyCondition.Always, "failed"));
    }

    [TestMethod]
    public async Task ChannelSessionRouter_EnforcesWhitelist_RoutesCommands_RunsAgent_AndResolvesApprovalsAsync()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"peony-channel-test-{Guid.CreateVersion7():N}");
        Directory.CreateDirectory(tempDir);
        string dbPath = Path.Combine(tempDir, "channels.db");
        try
        {
            var fakeSender = new RecordingChannelSender();
            var fakeProvider = new RecordingChannelProvider(fakeSender);
            var fakeAgent = new EchoAgentAdapter();

            ServiceCollection services = new();
            services.AddPeonyAISqliteStorage(dbPath);
            services.AddPeonyAICoreServices(new HostRuntimeEndpoint("http://127.0.0.1:0", null), Path.Combine(tempDir, "checkpoints"), Path.Combine(tempDir, "workspaces"));
            services.AddSingleton<IChannelProvider>(fakeProvider);
            services.AddSingleton<IAgentAdapter>(fakeAgent);
            await using ServiceProvider sp = services.BuildServiceProvider();
            await sp.GetRequiredService<IDatabaseMigrator>().MigrateAsync().ConfigureAwait(false);

            ChannelService channelService = sp.GetRequiredService<ChannelService>();
            ChannelSessionRouter router = sp.GetRequiredService<ChannelSessionRouter>();
            IApprovalBroker approvalBroker = sp.GetRequiredService<IApprovalBroker>();
            OutboundNotificationDispatcher dispatcher = sp.GetRequiredService<OutboundNotificationDispatcher>();

            OperationResult<ChannelView> saved = await channelService.SaveAsync(new ChannelConfig(
                Id: "ch-slack-test",
                ProviderType: "fake-im",
                Name: "Team Slack",
                Enabled: true,
                EnableBidirectional: true,
                DefaultAgentId: fakeAgent.Descriptor.Id,
                DefaultFolderId: null,
                ExecutionMode: AgentExecutionMode.AskBeforeEdit,
                AllowedUserIds: ["U_ALLOWED"],
                Options: null,
                UpdatedAt: DateTimeOffset.UtcNow)).ConfigureAwait(false);
            Assert.IsNull(saved.Error);

            // 1. Unauthorized sender must be silently rejected.
            await router.HandleInboundMessageAsync(new InboundChannelMessage("ch-slack-test", "C1", "t1", "U_INTRUDER", "Intruder", "hello")).ConfigureAwait(false);
            Assert.HasCount(0, fakeSender.SentMessages);

            // 2. Authorized sender runs a real turn via TaskExecutionCoordinator and receives reply.
            await router.HandleInboundMessageAsync(new InboundChannelMessage("ch-slack-test", "C1", "t1", "U_ALLOWED", "Owner", "ping remote")).ConfigureAwait(false);
            Assert.HasCount(1, fakeSender.SentMessages);
            StringAssert.Contains(fakeSender.SentMessages[0].Body, "ECHO: ping remote");

            // 3. /status command reports bound task.
            await router.HandleInboundMessageAsync(new InboundChannelMessage("ch-slack-test", "C1", "t1", "U_ALLOWED", "Owner", "/status")).ConfigureAwait(false);
            Assert.HasCount(2, fakeSender.SentMessages);
            StringAssert.Contains(fakeSender.SentMessages[1].Body, fakeAgent.Descriptor.Id);

            // 4. Approval button callback resolves pending InMemoryApprovalBroker request.
            Guid approvalId = Guid.CreateVersion7();
            Task<ApprovalDecision> pending = approvalBroker.RequestApprovalAsync(new ApprovalRequest(approvalId, Guid.CreateVersion7(), "Run tool", "desc", "preview"));
            await router.HandleApprovalActionAsync(new InboundApprovalAction("ch-slack-test", "C1", "t1", "U_ALLOWED", approvalId, ApprovalAction.AllowOnce)).ConfigureAwait(false);
            ApprovalDecision decision = await pending.ConfigureAwait(false);
            Assert.AreEqual(ApprovalAction.AllowOnce, decision.Action);

            // 5. Outbound schedule result dispatch sends formatted summary.
            ScheduleDefinition schedule = new(
                "sched-1", "Daily Brief", new ScheduleTrigger(ScheduleTriggerKind.Daily, Time: new TimeOnly(9, 0)),
                fakeAgent.Descriptor.Id, Guid.CreateVersion7(), "summarize", true, null, DateTimeOffset.UtcNow,
                NotificationChannelIds: ["ch-slack-test"], NotifyOn: ScheduleNotifyCondition.Always);
            ScheduleRunRecord run = new("run-1", "sched-1", "success", "All green", DateTimeOffset.UtcNow);
            await dispatcher.DispatchScheduleResultAsync(schedule, run).ConfigureAwait(false);
            Assert.IsTrue(fakeSender.SentMessages.Any(m => m.Title.Contains("Daily Brief", StringComparison.Ordinal) && m.Body.Contains("All green", StringComparison.Ordinal)));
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

    [TestMethod]
    public async Task SlackOutboundSender_SendsViaWebhookAndWebApiAsync()
    {
        List<HttpRequestMessage> captured = [];
        using var handler = new StubHttpMessageHandler(req =>
        {
            captured.Add(req);
            string json = req.RequestUri!.Host == "slack.com" ? """{"ok":true,"ts":"1700.99"}""" : "ok";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        });
        var sender = new SlackOutboundSender(new SingleHandlerHttpClientFactory(handler));

        var cfg = new ChannelConfig("c1", "slack", "Slack", true, false, null, null, AgentExecutionMode.AskBeforeEdit, [], new Dictionary<string, string> { ["defaultChannelId"] = "C999" }, DateTimeOffset.UtcNow);

        ChannelSendResult webApiResult = await sender.SendAsync(cfg, new Dictionary<string, string> { ["botToken"] = "xoxb-test" }, new OutboundNotificationMessage("Hello", "Body")).ConfigureAwait(false);
        Assert.IsTrue(webApiResult.Succeeded);
        Assert.AreEqual("1700.99", webApiResult.ExternalMessageId);

        ChannelSendResult webhookResult = await sender.SendAsync(cfg, new Dictionary<string, string> { ["webhookUrl"] = "https://hooks.slack.com/services/T/B/X" }, new OutboundNotificationMessage("Hello", "Body")).ConfigureAwait(false);
        Assert.IsTrue(webhookResult.Succeeded);
        Assert.HasCount(2, captured);
    }

    private sealed class RecordingChannelSender : IOutboundChannelSender
    {
        public List<OutboundNotificationMessage> SentMessages { get; } = [];

        public Task<ChannelSendResult> SendAsync(ChannelConfig channel, IReadOnlyDictionary<string, string> secrets, OutboundNotificationMessage message, CancellationToken cancellationToken = default)
        {
            this.SentMessages.Add(message);
            return Task.FromResult(new ChannelSendResult(true, "ok", Guid.CreateVersion7().ToString("N")));
        }
    }

    private sealed class RecordingChannelProvider(RecordingChannelSender sender) : IChannelProvider
    {
        public ChannelProviderDescriptor Descriptor { get; } = new(
            "fake-im", "Fake IM", "测试通道", "Test channel",
            new ChannelCapabilities(true, true, true, true), []);

        public IOutboundChannelSender OutboundSender => sender;
    }

    private sealed class EchoAgentAdapter : IAgentAdapter
    {
        public AgentDescriptor Descriptor { get; } = new(
            "echo-test", "Echo Test", "Echo", AgentOrigin.External, "Echo test agent",
            new AgentCapabilities(true, false, false, false));

        public Task<AgentAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AgentAvailability(true, "1.0", null));

        public async IAsyncEnumerable<AgentRunEvent> RunAsync(AgentRunRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            yield return new TextDeltaEvent($"ECHO: {request.Prompt}");
            yield return new RunCompletedEvent("Completed") { ModelId = "echo-1", InputTokenCount = 10, OutputTokenCount = 5, TotalTokenCount = 15 };
        }
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    private sealed class SingleHandlerHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
