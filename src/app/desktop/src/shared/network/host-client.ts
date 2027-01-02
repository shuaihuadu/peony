import { useAppStore } from "../../stores/app-store";

export class HostRequestError extends Error {
    readonly status: number;
    readonly code?: string;

    constructor(message: string, status: number, code?: string) {
        super(message);
        this.name = "HostRequestError";
        this.status = status;
        this.code = code;
    }
}

export type ExecutionMode = "PlanOnly" | "AskBeforeEdit" | "AutoHandle";
export type ReasoningEffort = "None" | "Low" | "Medium" | "High" | "ExtraHigh";

export interface AgentModelTarget {
    providerId: string;
    modelId?: string | null;
}

export type AgentModelRole = "auxiliary" | "subagent";

export type AgentRoleModels = Partial<Record<AgentModelRole, AgentModelTarget>>;
export type AgentModelSelectionPolicy = "PeonyOnly" | "RuntimeOrPeony" | "RuntimeOnly";

export interface AgentRuntimeModelInfo {
    id: string;
    displayName: string;
    description?: string | null;
    supportedReasoningEfforts?: ReasoningEffort[] | null;
    defaultReasoningEffort?: ReasoningEffort | null;
}

export interface AgentModelCatalog {
    agentId: string;
    policy: AgentModelSelectionPolicy | number;
    runtimeModels: AgentRuntimeModelInfo[];
    defaultReasoningEfforts?: ReasoningEffort[] | null;
    supportedModelRoles?: AgentModelRole[] | null;
}

export type ModelApiFormat =
    | "OpenAIChatCompletions"
    | "OpenAIResponses"
    | "AnthropicMessages"
    | "GeminiGenerateContent";
export type ModelEndpointType =
    | "Custom"
    | "OpenAI"
    | "Anthropic"
    | "Google"
    | "Azure"
    | "Aws"
    | "DeepSeek";
export type ModelAuthenticationMethod =
    | "ApiKey"
    | "AzureCli"
    | "ClientSecret"
    | "None"
    | "DefaultAzureCredential";
export type AgentOrigin = "Builtin" | "External";
export type ReplyFeedback = "like" | "dislike" | "none";
export type McpTransportType = "Stdio" | "Http";
export type ApprovalAction = "AllowOnce" | "AllowSession" | "Deny";

export interface AgentCapabilities {
    supportsStreaming: boolean;
    supportsApproval: boolean;
    supportsSessionResume: boolean;
    supportsCustomInstructions: boolean;
    supportsFolderlessChat?: boolean;
    supportsReplyRegeneration?: boolean;
}

export interface AgentDescriptor {
    id: string;
    displayName: string;
    description: string;
    origin: AgentOrigin | number;
    accentColor: string;
    capabilities?: AgentCapabilities;
}

export interface AgentAvailability {
    isAvailable: boolean;
    version: string | null;
    message: string | null;
}

export interface RegisteredAgentStatus {
    descriptor: AgentDescriptor;
    availability: AgentAvailability;
    customExecutablePath?: string | null;
    resolvedExecutablePath?: string | null;
}

export interface UserDefinedAgent {
    id: string;
    name: string;
    description: string;
    accentColor: string;
    modelProviderId: string | null;
    modelId: string | null;
    instructions: string;
    skillIds: string[];
    updatedAt: string;
}

export interface AgentsResponse {
    adapters: RegisteredAgentStatus[];
    userDefinedAgents: UserDefinedAgent[];
}

export interface AgentInstallResult {
    success: boolean;
    agentId: string;
    message: string;
    command: string | null;
    output: string | null;
}

export interface AgentUpdateInfo {
    agentId: string;
    currentVersion: string | null;
    latestVersion: string | null;
    hasUpdate: boolean;
}

export interface WorkspaceSettings {
    defaultFolderId: string | null;
    defaultFolderPath: string | null;
    defaultFolderName: string | null;
}

export interface RuntimeEnvironmentStatus {
    id: string;
    name: string;
    description: string;
    isAvailable: boolean;
    version: string | null;
    resolvedPath: string | null;
    customPath: string | null;
    canInstall: boolean;
    installHint: string | null;
    downloadUrl: string;
}

export interface RuntimeInstallResult {
    success: boolean;
    id: string;
    message: string;
    command: string | null;
    output: string | null;
}

export interface UserProfile {
    id: string;
    name: string;
    role: string;
    tone: string;
    bio: string;
    isActive: boolean;
    updatedAt: string;
}

export interface ModelProviderConfig {
    id: string;
    name: string;
    apiFormat: ModelApiFormat | number;
    endpointType: ModelEndpointType | number;
    authenticationMethod: ModelAuthenticationMethod | number;
    options?: Record<string, string> | null;
    tenantId?: string | null;
    subscriptionId?: string | null;
    clientId?: string | null;
    baseUrl: string | null;
    defaultModel: string;
    enabled: boolean;
    updatedAt: string;
    supportedReasoningEfforts?: ReasoningEffort[];
}

export interface ModelProviderPreset {
    id: string;
    name: string;
    endpointType: ModelEndpointType | number;
    apiFormat: ModelApiFormat | number;
    authenticationMethod: ModelAuthenticationMethod | number;
    baseUrl: string | null;
    defaultModel: string;
}

export interface ModelProviderFieldDescriptor {
    key: string;
    isSecret: boolean;
    required: boolean;
    authenticationMethods: Array<ModelAuthenticationMethod | number>;
}

export interface ModelProviderEndpointDescriptor {
    endpointType: ModelEndpointType | number;
    supportedFormats: Array<ModelApiFormat | number>;
    supportedAuthenticationMethods: Array<ModelAuthenticationMethod | number>;
    defaultAuthenticationMethod: ModelAuthenticationMethod | number;
    requiresEndpointUrl: boolean;
    endpointPlaceholder: string;
    fields: ModelProviderFieldDescriptor[];
}

export interface ModelProviderCatalog {
    presets: ModelProviderPreset[];
    endpoints: ModelProviderEndpointDescriptor[];
}

export interface FolderInfo {
    id: string;
    name: string;
    path: string;
    createdAt: string;
    updatedAt: string;
}

export interface TaskRecord {
    id: string;
    folderId: string | null;
    workspaceFolderId?: string | null;
    hasWorkspaceHistory?: boolean;
    pinOrder?: number | null;
    title: string;
    agentId: string;
    executionMode: ExecutionMode | number;
    status: string;
    externalSessionId: string | null;
    createdAt: string;
    updatedAt: string;
}

export interface TaskPage {
    items: TaskRecord[];
    pageNumber: number;
    totalPages: number;
}

export interface TaskArtifact {
    id: string;
    label: string;
    relativePath: string;
}

export interface TaskArtifactContent {
    path: string;
    text: string | null;
    rows: string[][] | null;
}

export interface FileChangeRecord {
    id: string;
    taskId: string;
    relativePath: string;
    changeType: "Added" | "Modified" | "Deleted" | number;
    backupBlobPath: string | null;
    diffPreview: string | null;
    restored: boolean;
    createdAt: string;
}

export interface BuiltInToolDescriptor {
    id: string;
    name: string;
    description: string;
    enabled: boolean;
}

export interface SkillPathRecord {
    id: string;
    path: string;
    enabled: boolean;
    builtIn: boolean;
    createdAt: string;
}

export interface SkillDescriptor {
    id: string;
    name: string;
    description: string;
    sourcePath: string;
    enabled: boolean;
}

interface ConnectionTestResult {
    success: boolean;
    message: string;
    errorCode?: string;
}

export interface McpTestResult extends ConnectionTestResult {
    toolNames: string[];
}

export interface McpServerDefinition {
    id: string;
    name: string;
    transportType: McpTransportType | number;
    endpoint: string;
    enabled: boolean;
    createdAt: string;
}

export type ScheduleWeekday = "Monday" | "Tuesday" | "Wednesday" | "Thursday" | "Friday" | "Saturday" | "Sunday";

export type ScheduleTrigger =
    | { kind: "Once"; date: string; time: string }
    | { kind: "Daily"; time: string }
    | { kind: "Weekly"; weekdays: ScheduleWeekday[]; time: string }
    | { kind: "Monthly"; dayOfMonth: number; time: string }
    | { kind: "Interval"; startAt: string; intervalMinutes: number };

export type ScheduleNotifyCondition = "Never" | "OnFailure" | "OnSuccess" | "Always";

export interface ScheduleDefinition {
    id: string;
    name: string;
    trigger: ScheduleTrigger;
    agentId: string;
    folderId: string;
    prompt: string;
    enabled: boolean;
    lastRunSummary: string | null;
    updatedAt: string;
    timeZoneId?: string | null;
    notificationChannelIds?: string[] | null;
    notifyOn?: ScheduleNotifyCondition;
}

export interface ChannelCapabilities {
    supportsOutboundNotification: boolean;
    supportsInboundCommands: boolean;
    supportsInteractiveApproval: boolean;
    supportsThreads: boolean;
}

export interface ChannelFieldDescriptor {
    key: string;
    labelZh: string;
    labelEn: string;
    placeholder: string;
    isSecret: boolean;
    requiredForOutbound: boolean;
    requiredForBidirectional: boolean;
    descriptionZh?: string | null;
    descriptionEn?: string | null;
}

export interface ChannelProviderDescriptor {
    providerType: string;
    displayName: string;
    descriptionZh: string;
    descriptionEn: string;
    capabilities: ChannelCapabilities;
    fields: ChannelFieldDescriptor[];
}

export interface ChannelConfig {
    id: string;
    providerType: string;
    name: string;
    enabled: boolean;
    enableBidirectional: boolean;
    defaultAgentId?: string | null;
    defaultFolderId?: string | null;
    executionMode: ExecutionMode;
    allowedUserIds: string[];
    options?: Record<string, string> | null;
    updatedAt: string;
}

export interface ChannelConnectionStatus {
    channelId: string;
    providerType: string;
    state: "disconnected" | "connecting" | "connected" | "error" | "disabled" | "outbound_only" | string;
    message?: string | null;
    updatedAt: string;
}

export interface ChannelView {
    config: ChannelConfig;
    status: ChannelConnectionStatus;
    configuredSecretKeys: string[];
}

export interface ChannelSendResult {
    succeeded: boolean;
    message: string;
    externalMessageId?: string | null;
}

export interface SaveChannelRequest {
    id?: string | null;
    providerType: string;
    name: string;
    enabled: boolean;
    enableBidirectional: boolean;
    defaultAgentId?: string | null;
    defaultFolderId?: string | null;
    executionMode: ExecutionMode;
    allowedUserIds: string[];
    options?: Record<string, string> | null;
}

export interface ScheduleRunRecord {
    id: string;
    scheduleId: string;
    taskId?: string | null;
    status: string;
    summary: string;
    executedAt: string;
}

export interface UsageBreakdownItem {
    key: string;
    runCount: number;
    reportedRunCount: number;
    inputTokens: number;
    outputTokens: number;
    cachedInputTokens: number;
    totalTokens: number;
}

export interface UsageDailyPoint {
    date: string;
    runCount: number;
    totalTokens: number;
}

export interface UsageSummary {
    days: number | null;
    runCount: number;
    reportedRunCount: number;
    inputTokens: number;
    outputTokens: number;
    cachedInputTokens: number;
    totalTokens: number;
    byAgent: UsageBreakdownItem[];
    byModel: UsageBreakdownItem[];
    daily: UsageDailyPoint[];
}

export type WorkspaceSearchScope = "all" | "tasks" | "artifacts" | "schedules";

export interface WorkspaceSearchHit {
    category: "task" | "artifact" | "schedule";
    id: string;
    title: string;
    subtitle?: string | null;
    taskId?: string | null;
    agentId?: string | null;
    status?: string | null;
    updatedAt: string;
}

export interface WorkspaceSearchResponse {
    query: string;
    scope: string;
    tasks: WorkspaceSearchHit[];
    artifacts: WorkspaceSearchHit[];
    schedules: WorkspaceSearchHit[];
}

export interface StreamedTaskEvent {
    seq: number;
    eventType: string;
    payload: Record<string, unknown>;
}

async function getConnection(): Promise<{
    baseUrl: string;
    token: string | null;
}> {
    const connection = await window.peonyai?.getHostConnection?.();
    if (!connection) throw new Error("Local service is not connected.");
    return connection;
}

async function requestJson<T>(path: string, init?: RequestInit): Promise<T> {
    const { baseUrl, token } = await getConnection();
    const headers = new Headers(init?.headers);
    if (token) headers.set("X-PeonyAI-Token", token);
    headers.set("Accept-Language", useAppStore.getState().locale);
    if (init?.body && !headers.has("Content-Type")) {
        headers.set("Content-Type", "application/json");
    }

    const response = await fetch(`${baseUrl}${path}`, { ...init, headers });
    if (!response.ok) {
        throw await readRequestError(response);
    }
    if (response.status === 204) {
        return undefined as T;
    }
    return (await response.json()) as T;
}

async function readRequestError(response: Response): Promise<HostRequestError> {
    const fallback = `HTTP ${response.status}`;
    const mediaType = response.headers
        .get("Content-Type")
        ?.split(";", 1)[0]
        ?.trim()
        .toLowerCase();
    if (mediaType !== "application/problem+json") {
        return new HostRequestError(
            (await response.text()) || fallback,
            response.status,
        );
    }

    const problem: {
        detail?: unknown;
        title?: unknown;
        code?: unknown;
    } | null = await response.json().catch(() => null);
    const message = [problem?.detail, problem?.title].find(
        (value): value is string =>
            typeof value === "string" && value.trim().length > 0,
    );
    const code = typeof problem?.code === "string" ? problem.code : undefined;
    return new HostRequestError(message ?? fallback, response.status, code);
}

export const hostClient = {
    health: (signal?: AbortSignal) =>
        requestJson<{ status: string; database: string }>("/health", { signal }),
    getDiagnosticsLogs: () =>
        requestJson<{ lines: string[] }>("/api/diagnostics/logs"),

    listAgents: () => requestJson<AgentsResponse>("/api/agents"),
    getAgentModels: (id: string, refresh = false) =>
        requestJson<AgentModelCatalog>(
            `/api/agents/${encodeURIComponent(id)}/models${refresh ? "?refresh=true" : ""}`,
        ),
    checkAgentUpdates: () =>
        requestJson<Record<string, AgentUpdateInfo>>("/api/agents/updates"),
    installAgent: (id: string) =>
        requestJson<AgentInstallResult>(
            `/api/agents/${encodeURIComponent(id)}/install`,
            { method: "POST" },
        ),
    setAgentExecutablePath: (id: string, path: string | null) =>
        requestJson<RegisteredAgentStatus>(
            `/api/agents/${encodeURIComponent(id)}/executable`,
            {
                method: "PUT",
                body: JSON.stringify({ path }),
            },
        ),
    getWorkspaceSettings: () =>
        requestJson<WorkspaceSettings>("/api/settings/workspace"),
    setDefaultWorkspace: (path: string | null) =>
        requestJson<WorkspaceSettings>("/api/settings/workspace", {
            method: "PUT",
            body: JSON.stringify({ path }),
        }),
    listEnvironments: () =>
        requestJson<RuntimeEnvironmentStatus[]>("/api/settings/environments"),
    setEnvironmentPath: (id: string, path: string | null) =>
        requestJson<RuntimeEnvironmentStatus>(
            `/api/settings/environments/${encodeURIComponent(id)}`,
            {
                method: "PUT",
                body: JSON.stringify({ path }),
            },
        ),
    installEnvironment: (id: string) =>
        requestJson<RuntimeInstallResult>(
            `/api/settings/environments/${encodeURIComponent(id)}/install`,
            {
                method: "POST",
            },
        ),
    saveUserDefinedAgent: (agent: Omit<UserDefinedAgent, "updatedAt">) =>
        requestJson<UserDefinedAgent>(
            agent.id
                ? `/api/agents/custom/${encodeURIComponent(agent.id)}`
                : "/api/agents/custom",
            {
                method: agent.id ? "PUT" : "POST",
                body: JSON.stringify({
                    ...agent,
                    updatedAt: new Date().toISOString(),
                }),
            },
        ),
    deleteUserDefinedAgent: (id: string) =>
        requestJson<void>(`/api/agents/custom/${encodeURIComponent(id)}`, {
            method: "DELETE",
        }),

    listProfiles: () => requestJson<UserProfile[]>("/api/profiles"),
    saveProfile: (profile: UserProfile) =>
        requestJson<UserProfile>(
            `/api/profiles/${encodeURIComponent(profile.id)}`,
            {
                method: "PUT",
                body: JSON.stringify(profile),
            },
        ),

    getModelProviderCatalog: () =>
        requestJson<ModelProviderCatalog>("/api/models/providers/catalog"),
    listModelProviders: () =>
        requestJson<ModelProviderConfig[]>("/api/models/providers"),
    saveModelProvider: (config: Omit<ModelProviderConfig, "updatedAt">) =>
        requestJson<ModelProviderConfig>(
            config.id
                ? `/api/models/providers/${encodeURIComponent(config.id)}`
                : "/api/models/providers",
            {
                method: config.id ? "PUT" : "POST",
                body: JSON.stringify({
                    ...config,
                    updatedAt: new Date().toISOString(),
                }),
            },
        ),
    deleteModelProvider: (id: string) =>
        requestJson<void>(`/api/models/providers/${encodeURIComponent(id)}`, {
            method: "DELETE",
        }),
    setModelSecret: (id: string, secret: string | null) =>
        requestJson<{ providerId: string; hasSecret: boolean }>(
            `/api/models/providers/${encodeURIComponent(id)}/secret`,
            {
                method: "PUT",
                body: JSON.stringify({ secret }),
            },
        ),
    setModelSecrets: (id: string, secrets: Record<string, string> | null) =>
        requestJson<{ providerId: string; hasSecret: boolean }>(
            `/api/models/providers/${encodeURIComponent(id)}/secret`,
            {
                method: "PUT",
                body: JSON.stringify({ secrets }),
            },
        ),
    testModelProvider: (id: string) =>
        requestJson<ConnectionTestResult>(
            `/api/models/providers/${encodeURIComponent(id)}/test`,
            { method: "POST" },
        ),

    listFolders: () => requestJson<FolderInfo[]>("/api/folders"),
    addFolder: (path: string, name?: string) =>
        requestJson<FolderInfo>("/api/folders", {
            method: "POST",
            body: JSON.stringify({ path, name }),
        }),
    listFolderFiles: (folderId: string) =>
        requestJson<string[]>(
            `/api/folders/${encodeURIComponent(folderId)}/files`,
        ),

    listTaskPage: (
        pageNumber: number,
        pageSize: number,
        filters?: { query?: string; agentId?: string; folderId?: string },
    ) => {
        const query = new URLSearchParams({
            pageNumber: String(pageNumber),
            pageSize: String(pageSize),
        });
        if (filters?.query?.trim()) {
            query.set("query", filters.query.trim());
        }
        if (filters?.agentId?.trim()) {
            query.set("agentId", filters.agentId.trim());
        }
        if (filters?.folderId?.trim()) {
            query.set("folderId", filters.folderId.trim());
        }
        return requestJson<TaskPage>(`/api/tasks/page?${query}`);
    },
    getTask: (taskId: string) =>
        requestJson<TaskRecord>(`/api/tasks/${encodeURIComponent(taskId)}`),
    renameTask: (taskId: string, title: string) =>
        requestJson<void>(`/api/tasks/${encodeURIComponent(taskId)}/title`, {
            method: "PUT",
            body: JSON.stringify({ title }),
        }),
    setTaskPinned: (taskId: string, pinned: boolean) =>
        requestJson<void>(`/api/tasks/${encodeURIComponent(taskId)}/pin`, {
            method: "PUT",
            body: JSON.stringify({ pinned }),
        }),
    deleteTask: (taskId: string) =>
        requestJson<void>(`/api/tasks/${encodeURIComponent(taskId)}`, { method: "DELETE" }),
    setTaskWorkspace: (taskId: string, folderId: string | null) =>
        requestJson<TaskRecord>(`/api/tasks/${encodeURIComponent(taskId)}/workspace`, {
            method: "PUT",
            body: JSON.stringify({ folderId }),
        }),
    createTask: (payload: {
        folderId: string | null;
        prompt: string;
        agentId: string;
        executionMode: ExecutionMode;
        modelProviderId?: string | null;
        modelId?: string | null;
        reasoningEffort?: ReasoningEffort | null;
        roleModels?: AgentRoleModels;
        contextFiles?: string[];
    }) =>
        requestJson<TaskRecord>("/api/tasks", {
            method: "POST",
            body: JSON.stringify(payload),
        }),
    sendTaskMessage: (
        taskId: string,
        prompt: string,
        folderId: string | null,
        contextFiles?: string[],
        modelProviderId?: string | null,
        modelId?: string | null,
        reasoningEffort?: ReasoningEffort | null,
        roleModels?: AgentRoleModels,
    ) =>
        requestJson<TaskRecord>(
            `/api/tasks/${encodeURIComponent(taskId)}/messages`,
            {
                method: "POST",
                body: JSON.stringify({
                    prompt,
                    expectedWorkspace: { folderId },
                    contextFiles,
                    ...(modelProviderId ? { modelProviderId } : {}),
                    ...(modelId ? { modelId } : {}),
                    ...(reasoningEffort ? { reasoningEffort } : {}),
                    ...(roleModels && Object.keys(roleModels).length > 0
                        ? { roleModels }
                        : {}),
                }),
            },
        ),
    regenerateTaskReply: (taskId: string, replySeq: number) =>
        requestJson<TaskRecord>(`/api/tasks/${encodeURIComponent(taskId)}/replies/${replySeq}/regenerate`, { method: "POST" }),
    setTaskReplyFeedback: (taskId: string, replySeq: number, feedback: ReplyFeedback) =>
        requestJson<void>(`/api/tasks/${encodeURIComponent(taskId)}/replies/${replySeq}/feedback`, {
            method: "PUT",
            body: JSON.stringify({ feedback }),
        }),
    cancelTask: (taskId: string) =>
        requestJson<{ cancelled: boolean }>(
            `/api/tasks/${encodeURIComponent(taskId)}/cancel`,
            {
                method: "POST",
            },
        ),
    submitApproval: (
        approvalId: string,
        action: ApprovalAction,
        comment?: string,
    ) =>
        requestJson<{ resolved: boolean }>(
            `/api/approvals/${encodeURIComponent(approvalId)}`,
            {
                method: "POST",
                body: JSON.stringify({ action, comment }),
            },
        ),
    listTaskArtifacts: (taskId: string) =>
        requestJson<TaskArtifact[]>(`/api/tasks/${encodeURIComponent(taskId)}/artifacts`),

    getTaskArtifactContent: (taskId: string, artifactId: string, preview: boolean) =>
        requestJson<TaskArtifactContent>(
            `/api/tasks/${encodeURIComponent(taskId)}/artifacts/${encodeURIComponent(artifactId)}?preview=${preview}`,
        ),

    listFileChanges: (taskId: string) =>
        requestJson<FileChangeRecord[]>(
            `/api/tasks/${encodeURIComponent(taskId)}/changes`,
        ),
    restoreTaskChanges: (taskId: string, changeId?: string) =>
        requestJson<{ restored: number }>(
            `/api/tasks/${encodeURIComponent(taskId)}/restore`,
            {
                method: "POST",
                body: JSON.stringify({ changeId: changeId ?? null }),
            },
        ),

    listTools: () => requestJson<BuiltInToolDescriptor[]>("/api/tools"),
    toggleTool: (id: string, enabled: boolean) =>
        requestJson<BuiltInToolDescriptor>(
            `/api/tools/${encodeURIComponent(id)}`,
            {
                method: "PATCH",
                body: JSON.stringify({ enabled }),
            },
        ),

    listSkills: () => requestJson<SkillDescriptor[]>("/api/skills"),
    rescanSkills: () =>
        requestJson<SkillDescriptor[]>("/api/skills/rescan", {
            method: "POST",
        }),
    toggleSkill: (id: string, enabled: boolean) =>
        requestJson<void>(`/api/skills/${encodeURIComponent(id)}`, {
            method: "PATCH",
            body: JSON.stringify({ enabled }),
        }),

    listSkillPaths: () => requestJson<SkillPathRecord[]>("/api/skills/paths"),
    addSkillPath: (path: string) =>
        requestJson<SkillPathRecord>("/api/skills/paths", {
            method: "POST",
            body: JSON.stringify({ path }),
        }),
    toggleSkillPath: (id: string, enabled: boolean) =>
        requestJson<void>(`/api/skills/paths/${encodeURIComponent(id)}`, {
            method: "PATCH",
            body: JSON.stringify({ enabled }),
        }),
    deleteSkillPath: (id: string) =>
        requestJson<void>(`/api/skills/paths/${encodeURIComponent(id)}`, {
            method: "DELETE",
        }),

    listMcpServers: () => requestJson<McpServerDefinition[]>("/api/mcp"),
    saveMcpServer: (server: Omit<McpServerDefinition, "createdAt">) =>
        requestJson<McpServerDefinition>("/api/mcp", {
            method: "POST",
            body: JSON.stringify({
                ...server,
                createdAt: new Date().toISOString(),
            }),
        }),
    deleteMcpServer: (id: string) =>
        requestJson<void>(`/api/mcp/${encodeURIComponent(id)}`, {
            method: "DELETE",
        }),
    testMcpServer: (id: string) =>
        requestJson<McpTestResult>(`/api/mcp/${encodeURIComponent(id)}/test`, {
            method: "POST",
        }),

    listSchedules: () => requestJson<ScheduleDefinition[]>("/api/schedules"),
    saveSchedule: (schedule: Omit<ScheduleDefinition, "updatedAt">) =>
        requestJson<ScheduleDefinition>("/api/schedules", {
            method: "POST",
            body: JSON.stringify({
                ...schedule,
                updatedAt: new Date().toISOString(),
            }),
        }),
    deleteSchedule: (id: string) =>
        requestJson<void>(`/api/schedules/${encodeURIComponent(id)}`, {
            method: "DELETE",
        }),
    runScheduleNow: (id: string) =>
        requestJson<ScheduleRunRecord>(
            `/api/schedules/${encodeURIComponent(id)}/run`,
            { method: "POST" },
        ),
    getUsageSummary: (
        days?: number | null,
        range?: { from?: string | null; to?: string | null },
    ) => {
        const params = new URLSearchParams();
        if (range?.from) {
            params.set("from", range.from);
        }
        if (range?.to) {
            params.set("to", range.to);
        }
        if (!range?.from && !range?.to && days && days > 0) {
            params.set("days", String(days));
        }
        const qs = params.toString();
        return requestJson<UsageSummary>(
            qs ? `/api/usage/summary?${qs}` : "/api/usage/summary",
        );
    },
    searchWorkspace: (
        q: string,
        scope: WorkspaceSearchScope = "all",
        limit = 8,
    ) => {
        const params = new URLSearchParams({ scope, limit: String(limit) });
        if (q.trim()) {
            params.set("q", q.trim());
        }
        return requestJson<WorkspaceSearchResponse>(`/api/search?${params}`);
    },
    listScheduleRuns: () =>
        requestJson<ScheduleRunRecord[]>("/api/schedules/runs"),
    listActiveScheduleRuns: () =>
        requestJson<ScheduleRunRecord[]>("/api/schedules/runs/active"),

    listChannelCatalog: () =>
        requestJson<ChannelProviderDescriptor[]>("/api/channels/catalog"),
    listChannels: () => requestJson<ChannelView[]>("/api/channels"),
    saveChannel: (request: SaveChannelRequest) =>
        requestJson<ChannelView>("/api/channels", {
            method: "POST",
            body: JSON.stringify(request),
        }),
    setChannelSecrets: (id: string, secrets: Record<string, string | null>) =>
        requestJson<{ channelId: string; configuredSecretKeys: string[] }>(
            `/api/channels/${encodeURIComponent(id)}/secrets`,
            {
                method: "PUT",
                body: JSON.stringify({ secrets }),
            },
        ),
    testChannel: (id: string) =>
        requestJson<ChannelSendResult>(
            `/api/channels/${encodeURIComponent(id)}/test`,
            { method: "POST" },
        ),
    deleteChannel: (id: string) =>
        requestJson<void>(`/api/channels/${encodeURIComponent(id)}`, {
            method: "DELETE",
        }),

    async streamTaskEvents(
        taskId: string,
        afterSeq: number,
        onEvent: (evt: StreamedTaskEvent) => void,
        signal: AbortSignal,
    ): Promise<void> {
        const { baseUrl, token } = await getConnection();
        const headers = new Headers();
        if (token) headers.set("X-PeonyAI-Token", token);

        const response = await fetch(
            `${baseUrl}/api/tasks/${encodeURIComponent(taskId)}/events?afterSeq=${afterSeq}`,
            { headers, signal },
        );
        if (!response.ok || !response.body) return;

        const reader = response.body.getReader();
        const decoder = new TextDecoder();
        let buffer = "";

        while (!signal.aborted) {
            const { value, done } = await reader.read();
            if (done) break;
            buffer += decoder.decode(value, { stream: true });

            let boundary = buffer.indexOf("\n\n");
            while (boundary !== -1) {
                const block = buffer.slice(0, boundary);
                buffer = buffer.slice(boundary + 2);
                boundary = buffer.indexOf("\n\n");

                let seq = 0;
                let eventType = "";
                let dataLine = "";
                for (const line of block.split("\n")) {
                    if (line.startsWith("id:"))
                        seq = Number(line.slice(3).trim());
                    else if (line.startsWith("event:"))
                        eventType = line.slice(6).trim();
                    else if (line.startsWith("data:"))
                        dataLine += line.slice(5).trim();
                }

                if (eventType && dataLine) {
                    try {
                        onEvent({
                            seq,
                            eventType,
                            payload: JSON.parse(dataLine) as Record<
                                string,
                                unknown
                            >,
                        });
                    } catch {
                        // Ignore malformed SSE frames.
                    }
                }
            }
        }
    },
};
