// Copyright (c) ShuaiHua Du. All rights reserved.

using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using PeonyAI.Agents.Codex;
using PeonyAI.Persistence.EntityFrameworkCore.Sqlite;

namespace PeonyAI.Tests;

[TestClass]
public sealed class BuiltInToolsAndSearchTests
{
    [TestMethod]
    public void WebFetchBuiltInToolProvider_BlocksLoopbackAndPrivateHosts()
    {
        Assert.IsTrue(WebFetchBuiltInToolProvider.IsBlockedHost("localhost"));
        Assert.IsTrue(WebFetchBuiltInToolProvider.IsBlockedHost("127.0.0.1"));
        Assert.IsTrue(WebFetchBuiltInToolProvider.IsBlockedHost("10.0.0.5"));
        Assert.IsTrue(WebFetchBuiltInToolProvider.IsBlockedHost("192.168.1.10"));
        Assert.IsTrue(WebFetchBuiltInToolProvider.IsBlockedHost("169.254.169.254"));
        Assert.IsFalse(WebFetchBuiltInToolProvider.IsBlockedHost("example.com"));
        Assert.IsFalse(WebFetchBuiltInToolProvider.IsBlockedHost("docs.microsoft.com"));
    }

    [TestMethod]
    public void WebFetchBuiltInToolProvider_ExtractPlainText_StripsScriptsAndHtmlTags()
    {
        string html = "<html><head><style>body{color:red}</style><script>alert(1)</script></head><body><h1>Hello</h1><p>Peony &amp; AI</p></body></html>";
        string plain = WebFetchBuiltInToolProvider.ExtractPlainText(html);

        StringAssert.Contains(plain, "Hello");
        StringAssert.Contains(plain, "Peony & AI");
        Assert.IsFalse(plain.Contains("alert(1)", StringComparison.Ordinal));
        Assert.IsFalse(plain.Contains("color:red", StringComparison.Ordinal));
    }

    [TestMethod]
    public void BuiltInToolRegistry_CreateEnabledTools_SkipsDisabledProviders()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"peony-reg-test-{Guid.CreateVersion7():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var webFetchProvider = new WebFetchBuiltInToolProvider(new StubHttpClientFactory());
            var registry = new BuiltInToolRegistry([webFetchProvider]);

            var context = new BuiltInToolExecutionContext(
                new AgentRunRequest(
                    Guid.CreateVersion7(),
                    tempDir,
                    "test",
                    AgentExecutionMode.AskBeforeEdit),
                new StubWorkspaceFileGuard(),
                new InMemoryApprovalBroker(),
                static _ => { });

            IReadOnlyList<AITool> enabledTools = registry.CreateEnabledTools(context);
            Assert.HasCount(1, enabledTools);
            Assert.AreEqual("web_fetch", ((AIFunction)enabledTools[0]).Name);

            registry.SetEnabled(webFetchProvider.Descriptor.Id, false);
            IReadOnlyList<AITool> disabledTools = registry.CreateEnabledTools(context);
            Assert.HasCount(0, disabledTools);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [TestMethod]
    public async Task BuiltInToolRegistry_PersistsDisabledToolsAcrossRestartsAsync()
    {
        var store = new InMemoryAppSettingsStore();
        var provider = new WebFetchBuiltInToolProvider(new StubHttpClientFactory());

        var firstRegistry = new BuiltInToolRegistry([provider], store);
        BuiltInToolDescriptor? updated = await firstRegistry.SetEnabledAsync(provider.Descriptor.Id, false).ConfigureAwait(false);
        Assert.IsNotNull(updated);
        Assert.IsFalse(updated.Enabled);

        // Simulate process restart with a fresh registry backed by the same IAppSettingsStore.
        var restartedRegistry = new BuiltInToolRegistry([provider], store);
        IReadOnlyList<BuiltInToolDescriptor> loaded = await restartedRegistry.ListToolsAsync().ConfigureAwait(false);
        Assert.HasCount(1, loaded);
        Assert.IsFalse(loaded[0].Enabled);
    }

    [TestMethod]
    public void ModelProviderCatalogProvider_MatchesRegisteredEndpointRules()
    {
        ModelProviderCatalog catalog = ModelProviderCatalogProvider.GetCatalog();
        Assert.HasCount(ModelEndpointRuleRegistry.DefaultRules.Count, catalog.Endpoints);
        foreach (IModelEndpointRule rule in ModelEndpointRuleRegistry.DefaultRules)
        {
            ModelProviderEndpointDescriptor? matched = catalog.Endpoints.FirstOrDefault(e => e.EndpointType == rule.EndpointType);
            Assert.IsNotNull(matched);
            Assert.AreEqual(rule.Descriptor.DefaultAuthenticationMethod, matched.DefaultAuthenticationMethod);
            Assert.AreEqual(rule.Descriptor.RequiresEndpointUrl, matched.RequiresEndpointUrl);
        }
    }

    [TestMethod]
    public async Task WorkspaceSearchService_SearchesTasksArtifactsAndSchedulesAsync()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"peony-search-test-{Guid.CreateVersion7():N}");
        Directory.CreateDirectory(tempDir);
        string dbPath = Path.Combine(tempDir, "search.db");
        try
        {
            ServiceCollection services = new();
            services.AddPeonyAISqliteStorage(dbPath);
            services.AddPeonyAICoreServices(new HostRuntimeEndpoint("http://127.0.0.1:0", null), Path.Combine(tempDir, "checkpoints"));
            await using ServiceProvider provider = services.BuildServiceProvider();
            await provider.GetRequiredService<IDatabaseMigrator>().MigrateAsync().ConfigureAwait(false);

            IFolderRepository folders = provider.GetRequiredService<IFolderRepository>();
            ITaskRepository tasks = provider.GetRequiredService<ITaskRepository>();
            ITaskEventStore events = provider.GetRequiredService<ITaskEventStore>();
            IScheduleRepository schedules = provider.GetRequiredService<IScheduleRepository>();
            WorkspaceSearchService search = provider.GetRequiredService<WorkspaceSearchService>();

            FolderInfo folder = await folders.UpsertFolderAsync(tempDir, "Demo").ConfigureAwait(false);
            TaskRecord task = await tasks.CreateTaskAsync(folder.Id, "Quarterly Revenue Review", "peony", AgentExecutionMode.PlanOnly, "completed").ConfigureAwait(false);
            ArtifactProducedEvent artifactEvt = new(new ArtifactInfo("art-1", "revenue-summary.md", "reports/revenue-summary.md", ArtifactType.Markdown));
            await events.AppendTaskEventAsync(task.Id, nameof(ArtifactProducedEvent), JsonSerializer.Serialize(artifactEvt, JsonDefaults.Web)).ConfigureAwait(false);
            await schedules.UpsertScheduleAsync(new ScheduleDefinition(
                "sched-revenue",
                "Weekly Revenue Digest",
                new ScheduleTrigger(ScheduleTriggerKind.Weekly, Time: new TimeOnly(9, 0), Weekdays: [DayOfWeek.Monday]),
                "peony",
                folder.Id,
                "Generate revenue digest report",
                Enabled: true,
                LastRunSummary: null,
                UpdatedAt: DateTimeOffset.UtcNow)).ConfigureAwait(false);

            WorkspaceSearchResponse all = await search.SearchAsync("revenue", "all", 10).ConfigureAwait(false);
            Assert.HasCount(1, all.Tasks);
            Assert.HasCount(1, all.Artifacts);
            Assert.HasCount(1, all.Schedules);
            Assert.AreEqual("revenue-summary.md", all.Artifacts[0].Title);
            Assert.AreEqual(task.Id, all.Artifacts[0].TaskId);

            WorkspaceSearchResponse artifactsOnly = await search.SearchAsync("revenue", "artifacts", 10).ConfigureAwait(false);
            Assert.HasCount(0, artifactsOnly.Tasks);
            Assert.HasCount(1, artifactsOnly.Artifacts);
            Assert.HasCount(0, artifactsOnly.Schedules);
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
    public void CodexAgentAdapter_MergeConfiguredModel_InjectsAndPrioritizesCustomModel()
    {
        IReadOnlyList<AgentRuntimeModelInfo> rpcModels =
        [
            new("gpt-5.4", "gpt-5.4"),
            new("gpt-5.3-codex", "gpt-5.3-codex"),
        ];

        string customToml = """
            model_provider = "azure"
            model = "my-custom-azure-codex"
            """;

        IReadOnlyList<AgentRuntimeModelInfo> merged = CodexAgentAdapter.MergeConfiguredModel(rpcModels, customToml);
        Assert.HasCount(3, merged);
        Assert.AreEqual("my-custom-azure-codex", merged[0].Id);
        Assert.AreEqual("gpt-5.4", merged[1].Id);

        string existingToml = """model = "gpt-5.3-codex" """;
        IReadOnlyList<AgentRuntimeModelInfo> reordered = CodexAgentAdapter.MergeConfiguredModel(rpcModels, existingToml);
        Assert.HasCount(2, reordered);
        Assert.AreEqual("gpt-5.3-codex", reordered[0].Id);
    }

    [TestMethod]
    public void CodexAgentAdapter_ParseModelListResult_PlacesIsDefaultFirst()
    {
        using JsonDocument doc = JsonDocument.Parse("""
            {
              "data": [
                { "id": "gpt-5.4-mini", "displayName": "GPT-5.4 Mini", "isDefault": false },
                { "id": "gpt-5.4-codex", "displayName": "GPT-5.4 Codex", "isDefault": true }
              ]
            }
            """);

        IReadOnlyList<AgentRuntimeModelInfo> models = CodexAgentAdapter.ParseModelListResult(doc.RootElement);
        Assert.HasCount(2, models);
        Assert.AreEqual("gpt-5.4-codex", models[0].Id);
        Assert.AreEqual("gpt-5.4-mini", models[1].Id);
    }

    private sealed class StubWorkspaceFileGuard : IWorkspaceFileGuard
    {
        public string ResolveSafePath(string rootFolder, string relativePath) => Path.Combine(rootFolder, relativePath);

        public Task<FileChangeRecord> WriteTextFileAsync(Guid taskId, string rootFolder, string relativePath, string content, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<FileChangeRecord> MoveAsync(Guid taskId, string rootFolder, string sourceRelativePath, string destinationRelativePath, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<FileChangeRecord> DeleteFileAsync(Guid taskId, string rootFolder, string relativePath, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<int> RestoreAsync(Guid changeId, string rootFolder, Guid? taskId = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    private sealed class InMemoryAppSettingsStore : IAppSettingsStore
    {
        private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

        public Task<string?> GetSettingAsync(string key, CancellationToken cancellationToken = default) =>
            Task.FromResult(this._values.TryGetValue(key, out string? value) ? value : null);

        public Task SetSettingAsync(string key, string valueJson, CancellationToken cancellationToken = default)
        {
            this._values[key] = valueJson;
            return Task.CompletedTask;
        }
    }
}
