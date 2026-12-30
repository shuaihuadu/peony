import { type CSSProperties, useEffect, useMemo, useRef, useState } from "react";
import { keepPreviousData, skipToken, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowUp, BotPlus, ChevronLeft, ChevronRight, Plus, Square } from "lucide-react";
import { AgentIcon } from "../components/agent-icon";
import { ResponseMarkdown } from "../components/response-markdown";
import { AnimatedLogo } from "../components/ui/animated-logo";
import { Loading } from "../components/ui/loading";
import { resources } from "../shared/i18n/resources";
import { viewCopy } from "../shared/i18n/view-copy";
import {
    hostClient,
    HostRequestError,
    type AgentModelSelectionPolicy,
    type AgentRoleModels,
    type ApprovalAction,
    type ExecutionMode,
    type ReasoningEffort,
    type ReplyFeedback,
    type StreamedTaskEvent,
} from "../shared/network/host-client";
import { useAppStore } from "../stores/app-store";
import { ReplyActions } from "./reply-actions";
import { readTaskConversation } from "./task-conversation";
import { ConversationStep } from "./conversation-step";
import { ConversationTodos } from "./conversation-todos";
import { ConversationRunSummary } from "./conversation-run-summary";
import { LogoAnimation } from "./logo-animation";
import { TaskListRow } from "./task-list-row";

const taskPageSize = 20;
const claudeRoleModelsStorageKey = "peony.claudeRoleModels.v1";

interface ClaudeRoleModelSelections {
    auxiliaryProviderId: string | null;
    subagentProviderId: string | null;
}

const readStoredClaudeRoleModels = (): ClaudeRoleModelSelections => {
    if (typeof window === "undefined") {
        return { auxiliaryProviderId: null, subagentProviderId: null };
    }
    try {
        const raw = window.localStorage.getItem(claudeRoleModelsStorageKey);
        if (!raw) return { auxiliaryProviderId: null, subagentProviderId: null };
        const parsed = JSON.parse(raw) as Partial<ClaudeRoleModelSelections>;
        return {
            auxiliaryProviderId:
                typeof parsed.auxiliaryProviderId === "string" &&
                parsed.auxiliaryProviderId.trim()
                    ? parsed.auxiliaryProviderId
                    : null,
            subagentProviderId:
                typeof parsed.subagentProviderId === "string" &&
                parsed.subagentProviderId.trim()
                    ? parsed.subagentProviderId
                    : null,
        };
    } catch {
        return { auxiliaryProviderId: null, subagentProviderId: null };
    }
};

const writeStoredClaudeRoleModels = (next: ClaudeRoleModelSelections) => {
    if (typeof window === "undefined") return;
    try {
        window.localStorage.setItem(
            claudeRoleModelsStorageKey,
            JSON.stringify(next),
        );
    } catch {
        // Ignore storage quota or private-mode errors.
    }
};

const normalizeMode = (raw: ExecutionMode | number): ExecutionMode => {
    if (raw === 0 || raw === "PlanOnly") return "PlanOnly";
    if (raw === 2 || raw === "AutoHandle") return "AutoHandle";
    return "AskBeforeEdit";
};

const normalizeModelPolicy = (
    raw: AgentModelSelectionPolicy | number | undefined,
    agentId: string,
): AgentModelSelectionPolicy => {
    if (raw === 2 || raw === "RuntimeOnly") return "RuntimeOnly";
    if (raw === 1 || raw === "RuntimeOrPeony") return "RuntimeOrPeony";
    if (raw === 0 || raw === "PeonyOnly") return "PeonyOnly";
    if (agentId === "antigravity") return "RuntimeOnly";
    if (
        agentId === "codex" ||
        agentId === "claude-code" ||
        agentId === "github-copilot"
    ) {
        return "RuntimeOrPeony";
    }
    return "PeonyOnly";
};

type DraftModelSelection =
    | { kind: "runtime"; modelId: string | null }
    | { kind: "peony"; providerId: string }
    | null;

const REASONING_GRADIENT_STOPS: ReadonlyArray<readonly [number, readonly [number, number, number]]> = [
    [0, [56, 189, 248]],
    [0.38, [99, 102, 241]],
    [0.72, [192, 38, 211]],
    [1, [249, 115, 22]],
];

const reasoningColorAt = (progress: number): string => {
    const clamped = Math.max(0, Math.min(1, progress));
    for (let i = 0; i < REASONING_GRADIENT_STOPS.length - 1; i++) {
        const [p0, c0] = REASONING_GRADIENT_STOPS[i];
        const [p1, c1] = REASONING_GRADIENT_STOPS[i + 1];
        if (clamped <= p1) {
            const ratio = p1 === p0 ? 0 : (clamped - p0) / (p1 - p0);
            const r = Math.round(c0[0] + (c1[0] - c0[0]) * ratio);
            const g = Math.round(c0[1] + (c1[1] - c0[1]) * ratio);
            const b = Math.round(c0[2] + (c1[2] - c0[2]) * ratio);
            return `rgb(${r}, ${g}, ${b})`;
        }
    }
    return "rgb(249, 115, 22)";
};

export function HomeView() {
    const queryClient = useQueryClient();
    const {
        locale,
        taskSidebarCollapsed,
        setTaskSidebarCollapsed,
        drawerOpen,
        setDrawerOpen,
        drawerTab,
        setDrawerTab,
        selectedTaskId,
        setSelectedTaskId,
        setActiveView,
        setSettingsSection,
        showToast,
    } = useAppStore();

    const t = resources[locale];
    const copy = viewCopy[locale];
    const [taskPageNumber, setTaskPageNumber] = useState(1);
    const [draftFolderId, setDraftFolderId] = useState<string | null | undefined>(undefined);
    const [savingWorkspace, setSavingWorkspace] = useState(false);
    const [sending, setSending] = useState(false);
    const [draftAgentId, setDraftAgentId] = useState<string>("peony-agent");
    const [draftModelSelection, setDraftModelSelection] = useState<DraftModelSelection>(null);
    const [draftReasoningEffort, setDraftReasoningEffort] = useState<ReasoningEffort | null>(null);
    const [draggingReasoningValue, setDraggingReasoningValue] = useState<number | null>(null);
    const [draftMode, setDraftMode] = useState<ExecutionMode>("AskBeforeEdit");
    const [prompt, setPrompt] = useState("");
    const [attachedFiles, setAttachedFiles] = useState<string[]>([]);
    const [previewSelection, setPreviewSelection] = useState<{ taskId: string; artifactId: string } | null>(null);
    const [openPopover, setOpenPopover] = useState<
        "folder" | "agent" | "model" | "reasoning" | "mode" | null
    >(null);
    const [modelPopoverTab, setModelPopoverTab] = useState<"runtime" | "peony">(
        "runtime",
    );
    const [claudeRoleModels, setClaudeRoleModels] =
        useState<ClaudeRoleModelSelections>(readStoredClaudeRoleModels);
    const [claudeRoleEditorOpen, setClaudeRoleEditorOpen] = useState(false);
    const [eventsByTask, setEventsByTask] = useState<
        Record<string, StreamedTaskEvent[]>
    >({});
    const [launchingReply, setLaunchingReply] = useState<string>();
    const [clearedTodos, setClearedTodos] = useState<Record<string, number>>({});
    const [pendingFeedback, setPendingFeedback] = useState<ReadonlySet<number>>(new Set());
    const scrollRef = useRef<HTMLDivElement | null>(null);
    const taskListRef = useRef<HTMLDivElement | null>(null);

    const foldersQuery = useQuery({
        queryKey: ["folders"],
        queryFn: hostClient.listFolders,
    });
    const workspaceSettingsQuery = useQuery({
        queryKey: ["workspace-settings"],
        queryFn: hostClient.getWorkspaceSettings,
    });
    const tasksQuery = useQuery({
        queryKey: ["tasks", "page", taskPageNumber],
        queryFn: () => hostClient.listTaskPage(taskPageNumber, taskPageSize),
        placeholderData: keepPreviousData,
        refetchInterval: 5000,
    });
    const activeTaskQuery = useQuery({
        queryKey: ["tasks", "detail", selectedTaskId],
        queryFn: selectedTaskId ? () => hostClient.getTask(selectedTaskId) : skipToken,
        initialData: () => tasksQuery.data?.items.find((task) => task.id === selectedTaskId),
        initialDataUpdatedAt: tasksQuery.dataUpdatedAt,
        refetchInterval: 5000,
    });
    const agentsQuery = useQuery({
        queryKey: ["agents"],
        queryFn: hostClient.listAgents,
    });
    const modelProvidersQuery = useQuery({
        queryKey: ["model-providers"],
        queryFn: hostClient.listModelProviders,
    });
    const profilesQuery = useQuery({
        queryKey: ["profiles"],
        queryFn: hostClient.listProfiles,
    });
    const stopTask = useMutation({
        mutationFn: hostClient.cancelTask,
        onError: () => showToast(t.home.stopTaskFailed),
        onSettled: () => queryClient.invalidateQueries({ queryKey: ["tasks"] }),
    });

    const folders = foldersQuery.data ?? [];
    const taskPage = tasksQuery.data;
    const tasks = taskPage?.items ?? [];
    const activeTask = activeTaskQuery.data ?? null;

    const defaultWorkspaceFolderId = workspaceSettingsQuery.data?.defaultFolderId ?? null;
    const effectiveDraftFolderId = draftFolderId === undefined ? defaultWorkspaceFolderId : draftFolderId;
    const activeFolderId = selectedTaskId
        ? activeTask?.workspaceFolderId === undefined ? activeTask?.folderId ?? null : activeTask.workspaceFolderId
        : effectiveDraftFolderId;
    const activeFolder =
        folders.find((f) => f.id === activeFolderId) ??
        (activeFolderId &&
        workspaceSettingsQuery.data?.defaultFolderId === activeFolderId &&
        workspaceSettingsQuery.data.defaultFolderName
            ? {
                  id: activeFolderId,
                  name: workspaceSettingsQuery.data.defaultFolderName,
                  path: workspaceSettingsQuery.data.defaultFolderPath ?? "",
                  addedAt: "",
              }
            : null);
    const hasTaskWorkspace = Boolean(activeFolderId && activeTask) || Boolean(activeTask?.hasWorkspaceHistory ?? activeTask?.folderId);
    const drawerVisible = hasTaskWorkspace && drawerOpen;

    const changesQuery = useQuery({
        queryKey: ["task-changes", activeTask?.id],
        queryFn: () => hostClient.listFileChanges(activeTask!.id),
        enabled: hasTaskWorkspace,
        refetchInterval: activeTask?.status === "running" ? 3000 : false,
    });

    const artifactQuery = useQuery({
        queryKey: ["task-artifacts", activeTask?.id],
        queryFn: () => hostClient.listTaskArtifacts(activeTask!.id),
        enabled: drawerVisible && drawerTab === "artifacts",
    });
    const selectedArtifactId = previewSelection?.taskId === activeTask?.id ? previewSelection?.artifactId : undefined;
    const previewQuery = useQuery({
        queryKey: ["task-artifact-preview", activeTask?.id, selectedArtifactId],
        queryFn: () => hostClient.getTaskArtifactContent(activeTask!.id, selectedArtifactId!, true),
        enabled: Boolean(selectedArtifactId && drawerVisible && drawerTab === "artifacts"),
        retry: false,
    });

    const activeProfile = useMemo(() => {
        const list = profilesQuery.data ?? [];
        return list.find((p) => p.isActive) ?? list[0] ?? null;
    }, [profilesQuery.data]);

    const allAgents = useMemo(() => {
        const builtinCapabilities = (agentsQuery.data?.adapters ?? []).find(
            (item) => item.descriptor.origin === "Builtin" || item.descriptor.origin === 0 || item.descriptor.id === "peony",
        )?.descriptor.capabilities;
        const userDefinedList = agentsQuery.data?.userDefinedAgents ?? [];
        const adapters = (agentsQuery.data?.adapters ?? []).map((item) => {
            const isBuiltin = item.descriptor.origin === "Builtin" || item.descriptor.origin === 0 || item.descriptor.id === "peony";
            const normalizedId =
                item.descriptor.id === "peony"
                    ? "peony-agent"
                    : item.descriptor.id;
            const definition = userDefinedList.find(
                (entry) => entry.id === normalizedId,
            );
            return {
                id: normalizedId,
                name: item.descriptor.displayName,
                desc: item.availability.isAvailable
                    ? item.descriptor.description
                    : (item.availability.message ?? t.common.unavailable),
                available: item.availability.isAvailable,
                color: item.descriptor.accentColor,
                defaultModelProviderId: definition?.modelProviderId ?? null,
                supportsFolderlessChat: item.descriptor.capabilities?.supportsFolderlessChat ?? isBuiltin,
                supportsReplyRegeneration: item.descriptor.capabilities?.supportsReplyRegeneration ?? isBuiltin,
            };
        });
        const userDefined = userDefinedList
            .filter(
                (item) => !adapters.some((adapter) => adapter.id === item.id),
            )
            .map((item) => ({
                id: item.id,
                name: item.name,
                desc: item.description,
                available: true,
                color: item.accentColor,
                defaultModelProviderId: item.modelProviderId ?? null,
                supportsFolderlessChat: builtinCapabilities?.supportsFolderlessChat ?? true,
                supportsReplyRegeneration: builtinCapabilities?.supportsReplyRegeneration ?? true,
            }));
        return [...adapters, ...userDefined];
    }, [agentsQuery.data, t.common.unavailable]);

    const activeAgentId = activeTask?.agentId ?? draftAgentId;
    const normalizedActiveAgentId =
        activeAgentId === "peony" ? "peony-agent" : activeAgentId;
    const activeAgent =
        allAgents.find((a) => a.id === normalizedActiveAgentId) ?? allAgents[0];
    const agentModelsQuery = useQuery({
        queryKey: ["agent-models", normalizedActiveAgentId],
        queryFn: () => hostClient.getAgentModels(normalizedActiveAgentId),
        staleTime: 2 * 60 * 1000,
        retry: false,
    });
    const modelSelectionPolicy = normalizeModelPolicy(
        agentModelsQuery.data?.policy,
        normalizedActiveAgentId,
    );
    const runtimeModels = useMemo(
        () => agentModelsQuery.data?.runtimeModels ?? [],
        [agentModelsQuery.data?.runtimeModels],
    );
    const enabledModelProviders = useMemo(
        () => (modelProvidersQuery.data ?? []).filter((provider) => provider.enabled),
        [modelProvidersQuery.data],
    );
    const allowsPeonyModels = modelSelectionPolicy !== "RuntimeOnly";
    const allowsRuntimeModels = modelSelectionPolicy !== "PeonyOnly";
    const agentDefaultModelProvider =
        (activeAgent?.defaultModelProviderId
            ? enabledModelProviders.find(
                  (provider) =>
                      provider.id === activeAgent.defaultModelProviderId,
              )
            : null) ??
        enabledModelProviders[0] ??
        null;
    const effectiveModelChoice = useMemo<
        | { kind: "runtime"; modelId: string | null; label: string; efforts?: ReasoningEffort[] | null }
        | { kind: "peony"; provider: (typeof enabledModelProviders)[number] }
        | null
    >(() => {
        if (draftModelSelection?.kind === "peony" && allowsPeonyModels) {
            const matched = enabledModelProviders.find(
                (provider) => provider.id === draftModelSelection.providerId,
            );
            if (matched) return { kind: "peony", provider: matched };
        }
        if (draftModelSelection?.kind === "runtime" && allowsRuntimeModels) {
            if (draftModelSelection.modelId === null) {
                return {
                    kind: "runtime",
                    modelId: null,
                    label: t.home.runtimeDefaultModel,
                };
            }
            const matched = runtimeModels.find(
                (model) => model.id === draftModelSelection.modelId,
            );
            if (matched) {
                return {
                    kind: "runtime",
                    modelId: matched.id,
                    label: matched.displayName || matched.id,
                    efforts: matched.supportedReasoningEfforts,
                };
            }
        }
        if (modelSelectionPolicy === "PeonyOnly") {
            return agentDefaultModelProvider
                ? { kind: "peony", provider: agentDefaultModelProvider }
                : null;
        }
        if (runtimeModels.length > 0) {
            const first = runtimeModels[0];
            return {
                kind: "runtime",
                modelId: first.id,
                label: first.displayName || first.id,
                efforts: first.supportedReasoningEfforts,
            };
        }
        return {
            kind: "runtime",
            modelId: null,
            label: t.home.runtimeDefaultModel,
        };
    }, [
        agentDefaultModelProvider,
        allowsPeonyModels,
        allowsRuntimeModels,
        draftModelSelection,
        enabledModelProviders,
        modelSelectionPolicy,
        runtimeModels,
        t.home.runtimeDefaultModel,
    ]);
    const showModelSelector =
        (allowsRuntimeModels && (runtimeModels.length > 0 || modelSelectionPolicy === "RuntimeOrPeony")) ||
        (allowsPeonyModels && enabledModelProviders.length > 0);
    const activeModelButtonLabel =
        effectiveModelChoice?.kind === "peony"
            ? effectiveModelChoice.provider.defaultModel
            : effectiveModelChoice?.label ?? t.home.defaultModel;
    const reasoningOptions = useMemo<
        ReadonlyArray<{ value: ReasoningEffort; label: string }>
    >(() => {
        const labelForEffort = (
            effort: ReasoningEffort,
            useMaxLabel: boolean,
        ): string => {
            switch (effort) {
                case "None":
                    return t.home.reasoningNone;
                case "Low":
                    return t.home.reasoningLow;
                case "Medium":
                    return t.home.reasoningMedium;
                case "High":
                    return t.home.reasoningHigh;
                case "ExtraHigh":
                    return useMaxLabel
                        ? t.home.reasoningMax
                        : t.home.reasoningExtraHigh;
            }
        };

        const activeProvider =
            effectiveModelChoice?.kind === "peony"
                ? effectiveModelChoice.provider
                : null;
        const modelName = (
            effectiveModelChoice?.kind === "peony"
                ? effectiveModelChoice.provider.defaultModel
                : effectiveModelChoice?.modelId ?? ""
        ).toLowerCase();
        const isClaudeModel =
            normalizedActiveAgentId === "claude-code" ||
            activeProvider?.apiFormat === "AnthropicMessages" ||
            activeProvider?.endpointType === "Anthropic" ||
            modelName.includes("claude");

        let resolvedEfforts: ReadonlyArray<ReasoningEffort> | null | undefined;
        if (
            effectiveModelChoice?.kind === "runtime" &&
            effectiveModelChoice.efforts !== undefined &&
            effectiveModelChoice.efforts !== null
        ) {
            // 运行时明确声明了支持列表（含 [] 表示不支持推理，直接隐藏滑块）
            resolvedEfforts = effectiveModelChoice.efforts;
        } else if (
            effectiveModelChoice?.kind === "peony" &&
            effectiveModelChoice.provider.supportedReasoningEfforts !== undefined
        ) {
            // Peony AI 模型由后端按协议与模型能力推导（含 [] 表示不支持推理）
            resolvedEfforts =
                effectiveModelChoice.provider.supportedReasoningEfforts;
        } else {
            // 兜底：使用后端随策略下发的运行时默认档位
            resolvedEfforts = agentModelsQuery.data?.defaultReasoningEfforts;
        }

        if (!resolvedEfforts || resolvedEfforts.length === 0) {
            return [];
        }

        return resolvedEfforts.map((effort) => ({
            value: effort,
            label: labelForEffort(effort, isClaudeModel),
        }));
    }, [
        agentModelsQuery.data?.defaultReasoningEfforts,
        effectiveModelChoice,
        normalizedActiveAgentId,
        t.home.reasoningExtraHigh,
        t.home.reasoningHigh,
        t.home.reasoningLow,
        t.home.reasoningMax,
        t.home.reasoningMedium,
        t.home.reasoningNone,
    ]);
    const effectiveReasoningEffort = reasoningOptions.some(
        (option) => option.value === draftReasoningEffort,
    )
        ? draftReasoningEffort
        : null;
    const reasoningStops = useMemo<
        ReadonlyArray<{ value: ReasoningEffort | null; label: string }>
    >(
        () =>
            reasoningOptions.length > 0
                ? [
                      { value: null, label: t.home.reasoningDefault },
                      ...reasoningOptions,
                  ]
                : [],
        [reasoningOptions, t.home.reasoningDefault],
    );
    const activeReasoningIndex = Math.max(
        0,
        reasoningStops.findIndex(
            (stop) => stop.value === effectiveReasoningEffort,
        ),
    );
    const activeReasoningLabel =
        reasoningStops[activeReasoningIndex]?.label ?? t.home.reasoningDefault;
    const activeMode: ExecutionMode = activeTask
        ? normalizeMode(activeTask.executionMode)
        : draftMode;

    useEffect(() => {
        if (!activeTask?.id) return;
        const controller = new AbortController();
        const taskId = activeTask.id;
        let lastSeq = 0;
        let retryTimer: ReturnType<typeof setTimeout> | undefined;

        const connect = () => void hostClient
            .streamTaskEvents(
                taskId,
                lastSeq,
                (evt) => {
                    if (controller.signal.aborted || evt.seq <= lastSeq) return;
                    lastSeq = evt.seq;
                    setEventsByTask((prev) => {
                        const current = prev[taskId] ?? [];
                        if (current.some((item) => item.seq === evt.seq))
                            return prev;
                        return { ...prev, [taskId]: [...current, evt] };
                    });
                    if (evt.eventType === "ReplyRegenerationStartedEvent") {
                        setLaunchingReply((current) => current === taskId ? undefined : current);
                    }
                    if (evt.eventType === "ReplyFeedbackChangedEvent" && typeof evt.payload.replySeq === "number") {
                        const replySeq = evt.payload.replySeq;
                        setPendingFeedback((current) => {
                            if (!current.has(replySeq)) return current;
                            const next = new Set(current);
                            next.delete(replySeq);
                            return next;
                        });
                    }
                    if (evt.eventType === "ArtifactProducedEvent") {
                        void queryClient.invalidateQueries({ queryKey: ["task-artifacts", taskId] });
                        void queryClient.invalidateQueries({ queryKey: ["task-artifact-preview", taskId] });
                    }
                    if (
                        evt.eventType === "RunCompletedEvent" ||
                        evt.eventType === "RunFailedEvent"
                    ) {
                        void queryClient.invalidateQueries({
                            queryKey: ["tasks"],
                        });
                        void queryClient.invalidateQueries({
                            queryKey: ["task-changes", taskId],
                        });
                    }
                },
                controller.signal,
            )
            .then(reconnect, reconnect);

        function reconnect() {
            if (!controller.signal.aborted) retryTimer = setTimeout(connect, 1000);
        }

        connect();
        return () => {
            controller.abort();
            clearTimeout(retryTimer);
        };
    }, [activeTask?.id, queryClient]);

    useEffect(() => {
        const onKeyDown = (event: KeyboardEvent) => {
            if (
                (event.metaKey || event.ctrlKey) &&
                event.key.toLowerCase() === "n"
            ) {
                event.preventDefault();
                setSelectedTaskId(null);
                setDraftFolderId(undefined);
                setDrawerOpen(false);
                setAttachedFiles([]);
                setOpenPopover(null);
            }
        };
        const onWindowClick = () => setOpenPopover(null);
        window.addEventListener("keydown", onKeyDown);
        window.addEventListener("click", onWindowClick);
        return () => {
            window.removeEventListener("keydown", onKeyDown);
            window.removeEventListener("click", onWindowClick);
        };
    }, [setDrawerOpen, setSelectedTaskId]);

    const activeEvents = activeTask ? eventsByTask[activeTask.id] : undefined;
    const { turns, feedback, regenerating } = useMemo(() => readTaskConversation(activeEvents ?? []), [activeEvents]);
    const replyBusy = regenerating || (activeTask !== null && launchingReply === activeTask.id);
    const taskStatus = activeTask?.status;
    const latestTurn = turns.at(-1);
    const todos = (latestTurn?.alternatives.at(-1) ?? latestTurn)?.todos;
    const taskRunning = taskStatus === "running" || (latestTurn?.questionSeq !== undefined && !latestTurn.completed);
    const isExecuting = replyBusy || taskRunning || taskStatus === "approval" || taskStatus === "queued";
    const stopping = stopTask.isPending && stopTask.variables === activeTask?.id;
    const executionStatus = stopping ? t.home.stoppingTask
        : taskStatus === "approval" ? t.home.taskAwaitingApproval
        : replyBusy ? t.home.regeneratingReply
        : taskRunning ? t.home.taskExecuting
        : taskStatus === "queued" || sending ? t.home.taskStarting
        : "";
    const isDefaultBuiltinAgent = normalizedActiveAgentId === "peony-agent";
    const supportsRegeneration =
        activeAgent?.supportsReplyRegeneration ?? isDefaultBuiltinAgent;
    const supportsFolderlessChat =
        activeAgent?.supportsFolderlessChat ?? isDefaultBuiltinAgent;
    const canChooseFolder = !selectedTaskId || Boolean(activeTask);

    useEffect(() => {
        if (scrollRef.current) {
            scrollRef.current.scrollTop = scrollRef.current.scrollHeight;
        }
    }, [turns, executionStatus]);

    const handleChooseFolder = async (folderId: string) => {
        if (!canChooseFolder || savingWorkspace || useAppStore.getState().selectedTaskId !== selectedTaskId) return;
        setOpenPopover(null);
        if (folderId === activeFolderId) return;
        if (!activeTask) {
            setDraftFolderId(folderId);
            return;
        }

        setSavingWorkspace(true);
        const queryKey = ["tasks", "detail", activeTask.id];
        try {
            const updated = await hostClient.setTaskWorkspace(activeTask.id, folderId);
            await queryClient.cancelQueries({ queryKey });
            if (useAppStore.getState().selectedTaskId === activeTask.id) {
                showToast(t.home.workspaceAppliesNext);
            }
            queryClient.setQueryData(queryKey, updated);
        } catch (err) {
            showToast(err instanceof Error ? err.message : String(err));
        } finally {
            setSavingWorkspace(false);
        }
    };

    const handleChangeConversationFolder = async () => {
        setOpenPopover(null);
        try {
            const selected = window.peonyai?.selectDirectory
                ? await window.peonyai.selectDirectory(activeFolder?.path)
                : window.prompt(copy.common.folderPath, activeFolder?.path ?? "");
            if (!selected) return;
            const saved = await hostClient.addFolder(selected);
            await queryClient.invalidateQueries({ queryKey: ["folders"] });
            await handleChooseFolder(saved.id);
            if (!selectedTaskId) showToast(`${t.home.selectFolder}：${saved.name}`);
        } catch (err) {
            showToast(err instanceof Error ? err.message : String(err));
        }
    };

    const handleAttachFiles = async () => {
        setOpenPopover(null);
        try {
            let picked: string[] = [];
            if (window.peonyai?.selectFiles) {
                picked = await window.peonyai.selectFiles({
                    defaultPath: activeFolder?.path,
                    title: t.home.attachFile,
                });
            } else if (window.peonyai?.selectPath) {
                const single = await window.peonyai.selectPath({
                    mode: "file",
                    defaultPath: activeFolder?.path,
                    title: t.home.attachFile,
                });
                if (single) picked = [single];
            } else {
                const raw = window.prompt(t.home.attachFile)?.trim();
                if (raw) picked = [raw];
            }
            if (picked.length === 0) return;
            setAttachedFiles((current) => {
                const merged = [...current];
                for (const filePath of picked) {
                    if (filePath && !merged.includes(filePath)) {
                        merged.push(filePath);
                    }
                }
                return merged;
            });
        } catch (err) {
            showToast(err instanceof Error ? err.message : String(err));
        }
    };

    const handleSend = async () => {
        const trimmed = prompt.trim();
        if (!trimmed || isExecuting || sending || savingWorkspace || (selectedTaskId && !activeTask)) return;
        if (!activeFolderId && !supportsFolderlessChat) {
            showToast(t.home.agentNeedsFolder);
            return;
        }

        setSending(true);
        const chosenProviderId =
            effectiveModelChoice?.kind === "peony"
                ? effectiveModelChoice.provider.id
                : undefined;
        const chosenModelId =
            effectiveModelChoice?.kind === "peony"
                ? effectiveModelChoice.provider.defaultModel
                : effectiveModelChoice?.kind === "runtime"
                  ? effectiveModelChoice.modelId ?? undefined
                  : undefined;
        const chosenReasoningEffort = effectiveReasoningEffort ?? undefined;
        const chosenRoleModels: AgentRoleModels | undefined = (() => {
            if (
                normalizedActiveAgentId !== "claude-code" ||
                effectiveModelChoice?.kind !== "peony"
            ) {
                return undefined;
            }
            const resolved: AgentRoleModels = {};
            const auxProvider = claudeRoleModels.auxiliaryProviderId
                ? enabledModelProviders.find(
                      (p) => p.id === claudeRoleModels.auxiliaryProviderId,
                  )
                : undefined;
            if (auxProvider) {
                resolved.auxiliary = {
                    providerId: auxProvider.id,
                    modelId: auxProvider.defaultModel,
                };
            }
            const subProvider = claudeRoleModels.subagentProviderId
                ? enabledModelProviders.find(
                      (p) => p.id === claudeRoleModels.subagentProviderId,
                  )
                : undefined;
            if (subProvider) {
                resolved.subagent = {
                    providerId: subProvider.id,
                    modelId: subProvider.defaultModel,
                };
            }
            return Object.keys(resolved).length > 0 ? resolved : undefined;
        })();
        const filesToSend = attachedFiles.length > 0 ? attachedFiles : undefined;
        try {
            if (!activeTask) {
                const created = await hostClient.createTask({
                    folderId: activeFolderId,
                    prompt: trimmed,
                    agentId: draftAgentId,
                    executionMode: activeFolderId ? draftMode : "PlanOnly",
                    ...(chosenProviderId ? { modelProviderId: chosenProviderId } : {}),
                    ...(chosenModelId ? { modelId: chosenModelId } : {}),
                    ...(chosenReasoningEffort ? { reasoningEffort: chosenReasoningEffort } : {}),
                    ...(chosenRoleModels ? { roleModels: chosenRoleModels } : {}),
                    contextFiles: filesToSend,
                });
                setPrompt((current) => current === prompt ? "" : current);
                setAttachedFiles((current) => current === attachedFiles ? [] : current);
                queryClient.setQueryData(["tasks", "detail", created.id], created);
                setTaskPageNumber(1);
                taskListRef.current?.scrollTo(0, 0);
                setSelectedTaskId(created.id);
                await queryClient.invalidateQueries({ queryKey: ["tasks"] });
            } else {
                await hostClient.sendTaskMessage(
                    activeTask.id,
                    trimmed,
                    activeFolderId,
                    filesToSend,
                    chosenProviderId,
                    chosenModelId,
                    chosenReasoningEffort,
                    chosenRoleModels,
                );
                if (useAppStore.getState().selectedTaskId === activeTask.id) {
                    setPrompt((current) => current === prompt ? "" : current);
                    setAttachedFiles((current) => current === attachedFiles ? [] : current);
                }
                await queryClient.invalidateQueries({ queryKey: ["tasks"] });
            }
        } catch (err) {
            showToast(err instanceof Error ? err.message : String(err));
            if (activeTask && err instanceof HostRequestError && err.code === "task.workspace_changed") {
                setAttachedFiles((current) => current === attachedFiles ? [] : current);
                await queryClient.invalidateQueries({ queryKey: ["tasks", "detail", activeTask.id] });
            }
        } finally {
            setSending(false);
        }
    };

    const handleCopyResponse = async (entries: ReadonlyArray<{ type: string; body: string }>) => {
        try {
            const content = entries
                .filter((entry) => entry.type === "text")
                .map((entry) => entry.body)
                .join("\n\n");
            await navigator.clipboard.writeText(content);
            showToast(t.home.responseCopied);
        } catch {
            showToast(t.markdown.copyFailed);
        }
    };

    const handleRegenerate = async (replySeq: number) => {
        if (!activeTask || isExecuting || sending) return;
        setLaunchingReply(activeTask.id);
        try {
            await hostClient.regenerateTaskReply(activeTask.id, replySeq);
        } catch (error) {
            setLaunchingReply((current) => current === activeTask.id ? undefined : current);
            showToast(error instanceof Error ? error.message : String(error));
        }
    };

    const handleReplyFeedback = async (replySeq: number, value: ReplyFeedback) => {
        if (!activeTask || pendingFeedback.has(replySeq)) return;
        setPendingFeedback((current) => new Set(current).add(replySeq));
        try {
            await hostClient.setTaskReplyFeedback(activeTask.id, replySeq, value);
        } catch (error) {
            setPendingFeedback((current) => {
                const next = new Set(current);
                next.delete(replySeq);
                return next;
            });
            showToast(error instanceof Error ? error.message : String(error));
        }
    };

    const renderReplyActions = (reply: (typeof turns)[number]["alternatives"][number], canRegenerate = false) => {
        const replySeq = reply.replySeq;
        return <ReplyActions
            labels={t.home}
            feedback={replySeq !== undefined ? feedback.get(replySeq) ?? "none" : "none"}
            canGiveFeedback={replySeq !== undefined}
            canRegenerate={canRegenerate && replySeq !== undefined}
            pendingFeedback={replySeq !== undefined && pendingFeedback.has(replySeq)}
            onCopy={() => void handleCopyResponse(reply.entries)}
            onRegenerate={() => { if (replySeq !== undefined) void handleRegenerate(replySeq); }}
            onFeedback={(value) => { if (replySeq !== undefined) void handleReplyFeedback(replySeq, value); }}
        />;
    };

    const handleApproval = async (
        approvalId: string,
        action: ApprovalAction,
    ) => {
        try {
            await hostClient.submitApproval(approvalId, action);
            showToast(action === "Deny" ? copy.home.denied : copy.home.approved);
        } catch (err) {
            showToast(err instanceof Error ? err.message : String(err));
        }
    };

    const handleRestore = async (changeId?: string) => {
        if (!activeTask) return;
        try {
            const res = await hostClient.restoreTaskChanges(
                activeTask.id,
                changeId,
            );
            await queryClient.invalidateQueries({
                queryKey: ["task-changes", activeTask.id],
            });
            showToast(copy.home.restoredCount(res.restored));
        } catch (err) {
            showToast(err instanceof Error ? err.message : String(err));
        }
    };

    const changes = changesQuery.data ?? [];
    const artifacts = artifactQuery.data ?? [];
    const preview = previewQuery.data;
    const activeChangesCount = changes.filter((c) => !c.restored).length;

    const homeClasses = [
        "home-view",
        taskSidebarCollapsed ? "task-sidebar-collapsed" : "",
        drawerVisible ? "" : "drawer-closed",
    ]
        .filter(Boolean)
        .join(" ");

    return (
        <div className={homeClasses}>
            <aside className="task-sidebar">
                <div className="sidebar-header">
                    <span className="sidebar-title">{t.home.title}</span>
                    <button
                        className="icon-btn"
                        type="button"
                        title={t.home.title}
                        onClick={() => setTaskSidebarCollapsed(true)}
                    >
                        <svg
                            width="16"
                            height="16"
                            viewBox="0 0 24 24"
                            fill="none"
                            stroke="currentColor"
                            strokeWidth="1.8"
                        >
                            <rect x="3" y="4" width="18" height="16" rx="3" />
                            <line x1="9" y1="4" x2="9" y2="20" />
                        </svg>
                    </button>
                </div>

                <div className="sidebar-primary-action">
                    <button
                        className="new-task-btn"
                        type="button"
                        onClick={() => {
                            setSelectedTaskId(null);
                            setDraftFolderId(undefined);
                            setDrawerOpen(false);
                            setAttachedFiles([]);
                        }}
                    >
                        <span className="new-task-left">
                            <span>{t.home.newTask}</span>
                        </span>
                        <Plus size={15} aria-hidden="true" />
                    </button>
                </div>

                <div className="task-nav" ref={taskListRef} aria-busy={tasksQuery.isPending || tasksQuery.isFetching && tasksQuery.isPlaceholderData}>
                    {tasks.length === 0 ? (
                        tasksQuery.isPending ? <Loading label={t.home.tasksLoading} size="sm" layout="inline" /> : (
                            <div className="empty-drawer" role="status">
                                {tasksQuery.isError ? t.home.tasksUnavailable : t.home.emptyTasks}
                            </div>
                        )
                    ) : (
                        <div className="task-group">
                            <div className="task-group-label">
                                {t.home.today}
                            </div>
                            {tasks.map((task) => {
                                const folder = folders.find(
                                    (f) => f.id === task.folderId,
                                );
                                const normalizedTaskAgentId =
                                    task.agentId === "peony"
                                        ? "peony-agent"
                                        : task.agentId;
                                const agent = allAgents.find(
                                    (a) => a.id === normalizedTaskAgentId,
                                );
                                return (
                                    <TaskListRow
                                        key={task.id}
                                        task={task}
                                        active={activeTask?.id === task.id}
                                        agentId={normalizedTaskAgentId}
                                        agentName={agent?.name ?? task.agentId}
                                        agentColor={agent?.color ?? "var(--accent)"}
                                        folderName={folder?.name ?? ""}
                                        running={["running", "approval", "queued"].includes(task.status)}
                                        text={t}
                                        onSelect={() => {
                                            if (task.id !== selectedTaskId) setAttachedFiles([]);
                                            setSelectedTaskId(task.id);
                                        }}
                                        onUpdated={async (action) => {
                                            if (action === "delete") {
                                                if (useAppStore.getState().selectedTaskId === task.id) {
                                                    setSelectedTaskId(null);
                                                    setDraftFolderId(undefined);
                                                    setPrompt("");
                                                    setAttachedFiles([]);
                                                    setDrawerOpen(false);
                                                }
                                                queryClient.removeQueries({ queryKey: ["tasks", "detail", task.id] });
                                                setEventsByTask((current) => Object.fromEntries(Object.entries(current).filter(([id]) => id !== task.id)));
                                            }
                                            if (action === "pin") {
                                                setTaskPageNumber(1);
                                                taskListRef.current?.scrollTo(0, 0);
                                            }
                                            await queryClient.invalidateQueries({ queryKey: ["tasks"] });
                                            if (action === "delete") {
                                                setTaskPageNumber((current) => {
                                                    const page = queryClient.getQueryData<typeof taskPage>(["tasks", "page", current]);
                                                    return page ? Math.min(current, Math.max(1, page.totalPages)) : current;
                                                });
                                            }
                                        }}
                                    />
                                );
                            })}
                        </div>
                    )}
                </div>
                {(taskPageNumber > 1 || (taskPage?.totalPages ?? 0) > 1) && (
                    <nav className="task-pagination" aria-label={t.home.taskPagination}>
                        <button
                            className="icon-btn"
                            type="button"
                            aria-label={t.home.previousTaskPage}
                            title={t.home.previousTaskPage}
                            disabled={taskPageNumber === 1 || tasksQuery.isPlaceholderData}
                            onClick={() => {
                                setTaskPageNumber(taskPageNumber - 1);
                                taskListRef.current?.scrollTo(0, 0);
                            }}
                        >
                            <ChevronLeft size={16} aria-hidden="true" />
                        </button>
                        <span aria-live="polite">
                            {taskPage && t.home.taskPageLabel(taskPage.pageNumber, taskPage.totalPages)}
                        </span>
                        <button
                            className="icon-btn"
                            type="button"
                            aria-label={t.home.nextTaskPage}
                            title={t.home.nextTaskPage}
                            disabled={taskPageNumber >= (taskPage?.totalPages ?? 0) || tasksQuery.isPlaceholderData}
                            onClick={() => {
                                setTaskPageNumber(taskPageNumber + 1);
                                taskListRef.current?.scrollTo(0, 0);
                            }}
                        >
                            <ChevronRight size={16} aria-hidden="true" />
                        </button>
                    </nav>
                )}
            </aside>

            <main className="stage">
                <header className="stage-header">
                    <div className="stage-header-left">
                        {taskSidebarCollapsed && (
                            <button
                                className="icon-btn"
                                type="button"
                                onClick={() => setTaskSidebarCollapsed(false)}
                            >
                                <svg
                                    width="16"
                                    height="16"
                                    viewBox="0 0 24 24"
                                    fill="none"
                                    stroke="currentColor"
                                    strokeWidth="1.8"
                                >
                                    <rect
                                        x="3"
                                        y="4"
                                        width="18"
                                        height="16"
                                        rx="3"
                                    />
                                    <line x1="9" y1="4" x2="9" y2="20" />
                                </svg>
                            </button>
                        )}
                        <div className="stage-title-group">
                            <h1 className="stage-title">
                                {activeTask ? activeTask.title : t.home.newTask}
                            </h1>
                            {activeFolder && (
                                <span className="stage-folder-pill">
                                    {activeFolder.name}
                                </span>
                            )}
                        </div>
                    </div>

                    <div className="row-actions">
                        {hasTaskWorkspace && (
                            <button
                                className={`drawer-toggle-btn ${drawerVisible ? "active" : ""}`}
                                type="button"
                                onClick={() => setDrawerOpen(!drawerVisible)}
                            >
                                <span>{t.home.drawerLabel}</span>
                                {activeChangesCount > 0 && (
                                    <span className="drawer-badge">
                                        {activeChangesCount}
                                    </span>
                                )}
                            </button>
                        )}
                    </div>
                </header>

                <div className="stage-scroll" ref={scrollRef}>
                    <div className="stage-inner">
                        {!activeTask ? (
                            <div className="welcome-view">
                                <LogoAnimation />
                                <h2 className="welcome-title">
                                    {t.home.welcomePrefix}
                                    {activeProfile?.name ?? "Peony"}，
                                    {t.home.welcomeSuffix}
                                </h2>
                            </div>
                        ) : (
                            <>
                                {turns.length === 0 && (
                                    <div className="msg-user">
                                        {activeTask.title}
                                    </div>
                                )}
                                {turns.map((turn, turnIndex) => {
                                    const timeline = turn.entries;
                                    const finalText = timeline.filter((entry) => entry.type === "text").at(-1);
                                    return (
                                        <div
                                            key={turn.key}
                                            className="conversation-turn"
                                        >
                                            {(turn.userMessage !== undefined ||
                                                turnIndex === 0) && (
                                                <div className="msg-user">
                                                    {turn.userMessage === undefined ? (
                                                        activeTask.title
                                                    ) : (
                                                        <ResponseMarkdown content={turn.userMessage} />
                                                    )}
                                                </div>
                                            )}
                                            {turn.workspaceSessionRestarted && (
                                                <div className="msg-response-footer" role="status">{t.home.workspaceSessionRestarted}</div>
                                            )}
                                            {timeline.map((entry) => {
                                                if (entry.type === "step") {
                                                    return <ConversationStep key={entry.key} entry={entry}
                                                        statusLabel={entry.toolStatus && t.home.toolStatus[entry.toolStatus]} />;
                                                }
                                                if (
                                                    entry.type === "approval" &&
                                                    entry.approvalId
                                                ) {
                                                    return (
                                                        <div
                                                            key={entry.key}
                                                            className="confirm-card"
                                                        >
                                                            <div className="confirm-title">
                                                                {entry.title}
                                                            </div>
                                                            <p className="confirm-desc">
                                                                {entry.body}
                                                            </p>
                                                            {entry.preview && (
                                                                <div className="confirm-preview">
                                                                    {
                                                                        entry.preview
                                                                    }
                                                                </div>
                                                            )}
                                                            <div className="confirm-actions">
                                                                <button
                                                                    className="btn-primary"
                                                                    type="button"
                                                                    onClick={() =>
                                                                        void handleApproval(
                                                                            entry.approvalId!,
                                                                            "AllowOnce",
                                                                        )
                                                                    }
                                                                >
                                                                    {copy.home.allowOnce}
                                                                </button>
                                                                {!entry.singleUseApproval && (
                                                                    <button
                                                                        className="btn-secondary"
                                                                        type="button"
                                                                        onClick={() =>
                                                                            void handleApproval(
                                                                                entry.approvalId!,
                                                                                "AllowSession",
                                                                            )
                                                                        }
                                                                    >
                                                                        {copy.home.allowSession}
                                                                    </button>
                                                                )}
                                                                <button
                                                                    className="btn-ghost-danger"
                                                                    type="button"
                                                                    onClick={() =>
                                                                        void handleApproval(
                                                                            entry.approvalId!,
                                                                            "Deny",
                                                                        )
                                                                    }
                                                                >
                                                                    {copy.home.deny}
                                                                </button>
                                                            </div>
                                                        </div>
                                                    );
                                                }
                                                if (entry.type === "error") {
                                                    return (
                                                        <div
                                                            key={entry.key}
                                                            className="confirm-card error-card"
                                                        >
                                                            <div className="confirm-title">
                                                                {entry.title}
                                                            </div>
                                                            <p className="confirm-desc">
                                                                {entry.body}
                                                            </p>
                                                        </div>
                                                    );
                                                }
                                                return (
                                                    <div
                                                        key={entry.key}
                                                        className="msg-assistant"
                                                    >
                                                        <div className="msg-assistant-body">
                                                            <ResponseMarkdown
                                                                content={
                                                                    entry.body
                                                                }
                                                                isStreaming={
                                                                    taskRunning &&
                                                                    !turn.completed &&
                                                                    turnIndex ===
                                                                        turns.length -
                                                                            1 &&
                                                                    entry === finalText
                                                                }
                                                            />
                                                        </div>
                                                    </div>
                                                );
                                            })}
                                            {turn.completed && finalText && (
                                                <div className="msg-response-toolbar">
                                                    {renderReplyActions(turn,
                                                        supportsRegeneration && turn.questionSeq !== undefined && turnIndex === turns.length - 1 &&
                                                        !isExecuting && !sending)}
                                                </div>
                                            )}
                                            {turn.completion && <ConversationRunSummary completion={turn.completion} locale={locale} />}
                                            {turn.alternatives.map((alternative) => (
                                                <section key={alternative.key} className="alternate-reply" aria-label={t.home.alternateReply}>
                                                    <div className="msg-response-footer">{t.home.alternateReply}</div>
                                                    {alternative.entries.map((entry) => entry.type === "error" ? (
                                                        <div key={entry.key} className="confirm-card error-card" role="status">
                                                            {entry.title === "cancelled" ? t.home.replyRegenerationCancelled
                                                                : entry.title === "dependency_interrupted" ? t.home.replyRegenerationInterrupted
                                                                : t.home.replyRegenerationFailed}
                                                        </div>
                                                    ) : (
                                                        <div key={entry.key} className="msg-assistant">
                                                            <div className="msg-assistant-body">
                                                                <ResponseMarkdown content={entry.body} isStreaming={!alternative.completed} />
                                                            </div>
                                                        </div>
                                                    ))}
                                                    {alternative.completed && alternative.entries.some((entry) => entry.type === "text") && (
                                                        <div className="msg-response-toolbar">{renderReplyActions(alternative)}</div>
                                                    )}
                                                    {alternative.completion && <ConversationRunSummary completion={alternative.completion} locale={locale} />}
                                                </section>
                                            ))}
                                        </div>
                                    );
                                })}
                            </>
                        )}
                        {executionStatus && (
                            <div className="msg-response-loading" role="status">
                                <AnimatedLogo animationId="37" playbackRate={2.5} size={24} className="loading-logo" />
                                <span className="loading-label">
                                    {executionStatus.replace(/…$/, "")}<span className="msg-response-dots" aria-hidden="true">......</span>
                                </span>
                            </div>
                        )}
                    </div>
                </div>

                <div className="composer-area">
                    <div className="composer-box">
                        {activeTask && todos && todos.items.length > 0 && clearedTodos[activeTask.id] !== todos.seq && (
                            <ConversationTodos key={activeTask.id} items={todos.items} title={t.home.runTodos}
                                clearLabel={t.home.clearRunTodos} statusLabels={t.home.toolStatus}
                                onClear={() => setClearedTodos((current) => ({ ...current, [activeTask.id]: todos.seq }))} />
                        )}
                        {attachedFiles.length > 0 && (
                            <div className="attached-files">
                                {attachedFiles.map((file) => {
                                    const label =
                                        file.split(/[\\/]/).pop() || file;
                                    return (
                                        <span
                                            key={file}
                                            className="attached-chip"
                                            title={file}
                                        >
                                            <span>{label}</span>
                                            <button
                                                type="button"
                                                onClick={() =>
                                                    setAttachedFiles((current) =>
                                                        current.filter(
                                                            (item) =>
                                                                item !== file,
                                                        ),
                                                    )
                                                }
                                            >
                                                ×
                                            </button>
                                        </span>
                                    );
                                })}
                            </div>
                        )}

                        <textarea
                            rows={2}
                            value={prompt}
                            placeholder={t.home.placeholder}
                            onChange={(e) => setPrompt(e.target.value)}
                            onKeyDown={(e) => {
                                if (
                                    e.key === "Enter" &&
                                    !e.shiftKey &&
                                    !e.nativeEvent.isComposing &&
                                    e.nativeEvent.keyCode !== 229
                                ) {
                                    e.preventDefault();
                                    void handleSend();
                                }
                            }}
                        />

                        <div className="composer-controls">
                            <div className="composer-left">
                                <button
                                    className="pill-btn pill-icon-btn"
                                    type="button"
                                    aria-label={t.home.attachFile}
                                    title={t.home.attachFile}
                                    onClick={() => void handleAttachFiles()}
                                >
                                    <Plus size={15} aria-hidden="true" />
                                </button>

                                <div
                                    className="popover-anchor"
                                    onClick={(e) => e.stopPropagation()}
                                >
                                    <button
                                        className="pill-btn"
                                        type="button"
                                        disabled={!canChooseFolder || savingWorkspace}
                                        aria-expanded={canChooseFolder && openPopover === "folder"}
                                        onClick={() =>
                                            setOpenPopover(
                                                openPopover === "folder"
                                                    ? null
                                                    : "folder",
                                            )
                                        }
                                    >
                                        <span>
                                            {activeFolder?.name ?? t.home.selectFolder}
                                        </span>
                                    </button>
                                    {canChooseFolder && openPopover === "folder" && (
                                        <div className="popover">
                                            {folders.map((folder) => (
                                                <button
                                                    key={folder.id}
                                                    className={`popover-item ${folder.id === activeFolderId ? "selected" : ""}`}
                                                    type="button"
                                                    onClick={() => void handleChooseFolder(folder.id)}
                                                >
                                                    <span className="popover-item-title">
                                                        {folder.name}
                                                    </span>
                                                    <span className="popover-item-desc">
                                                        {folder.path}
                                                    </span>
                                                </button>
                                            ))}
                                            {folders.length > 0 && (
                                                <div className="popover-divider" />
                                            )}
                                            <button
                                                className="popover-item"
                                                type="button"
                                                onClick={() =>
                                                    void handleChangeConversationFolder()
                                                }
                                            >
                                                <span className="popover-item-title">
                                                    {t.home.addFolder}
                                                </span>
                                            </button>
                                        </div>
                                    )}
                                </div>

                                <div
                                    className="popover-anchor"
                                    onClick={(e) => e.stopPropagation()}
                                >
                                    <button
                                        className="pill-btn"
                                        type="button"
                                        onClick={() =>
                                            setOpenPopover(
                                                openPopover === "agent"
                                                    ? null
                                                    : "agent",
                                            )
                                        }
                                    >
                                        <AgentIcon
                                            agentId={normalizedActiveAgentId}
                                            displayName={
                                                activeAgent?.name ?? "Peony"
                                            }
                                            accentColor={
                                                activeAgent?.color ??
                                                "var(--accent)"
                                            }
                                            size={18}
                                            decorative
                                        />
                                        <span>
                                            {activeAgent?.name ?? "Peony"}
                                        </span>
                                    </button>
                                    {openPopover === "agent" && (
                                        <div className="popover">
                                            {allAgents.map((agent) => (
                                                <button
                                                    key={agent.id}
                                                    className={`popover-item popover-item-inline ${agent.id === normalizedActiveAgentId ? "selected" : ""}`}
                                                    type="button"
                                                    disabled={!agent.available}
                                                    onClick={() => {
                                                        if (
                                                            activeTask &&
                                                            agent.id !==
                                                                normalizedActiveAgentId
                                                        ) {
                                                            setSelectedTaskId(
                                                                null,
                                                            );
                                                            setDraftFolderId(
                                                                activeFolderId,
                                                            );
                                                            setDrawerOpen(false);
                                                        }
                                                        if (
                                                            agent.id !==
                                                            normalizedActiveAgentId
                                                        ) {
                                                            setDraftModelSelection(
                                                                null,
                                                            );
                                                        }
                                                        setDraftAgentId(
                                                            agent.id,
                                                        );
                                                        setOpenPopover(null);
                                                    }}
                                                >
                                                    <AgentIcon
                                                        agentId={agent.id}
                                                        displayName={agent.name}
                                                        accentColor={agent.color}
                                                        size={20}
                                                        decorative
                                                    />
                                                    <span className="popover-item-title">
                                                        {agent.name}
                                                    </span>
                                                </button>
                                            ))}
                                            <div className="popover-divider" />
                                            <button
                                                className="popover-item popover-item-inline"
                                                type="button"
                                                onClick={() => {
                                                    setOpenPopover(null);
                                                    setActiveView("settings");
                                                    setSettingsSection(
                                                        "agents",
                                                    );
                                                }}
                                            >
                                                <BotPlus
                                                    size={16}
                                                    className="popover-item-icon"
                                                    aria-hidden="true"
                                                />
                                                <span className="popover-item-title">
                                                    {copy.common.newAgent}
                                                </span>
                                            </button>
                                        </div>
                                    )}
                                </div>

                                {showModelSelector && (() => {
                                    const hasBothModelTabs =
                                        allowsRuntimeModels && allowsPeonyModels;
                                    const activeModelTab: "runtime" | "peony" =
                                        hasBothModelTabs
                                            ? modelPopoverTab
                                            : allowsRuntimeModels
                                              ? "runtime"
                                              : "peony";
                                    const isClaudeCode =
                                        normalizedActiveAgentId === "claude-code";
                                    const activeAuxProvider =
                                        claudeRoleModels.auxiliaryProviderId
                                            ? enabledModelProviders.find(
                                                  (p) =>
                                                      p.id ===
                                                      claudeRoleModels.auxiliaryProviderId,
                                              ) ?? null
                                            : null;
                                    const activeSubProvider =
                                        claudeRoleModels.subagentProviderId
                                            ? enabledModelProviders.find(
                                                  (p) =>
                                                      p.id ===
                                                      claudeRoleModels.subagentProviderId,
                                              ) ?? null
                                            : null;
                                    const activeClaudeRoleCount =
                                        isClaudeCode &&
                                        effectiveModelChoice?.kind === "peony"
                                            ? (activeAuxProvider ? 1 : 0) +
                                              (activeSubProvider ? 1 : 0)
                                            : 0;
                                    const claudeRoleSummaryParts: string[] = [];
                                    if (activeAuxProvider) {
                                        claudeRoleSummaryParts.push(
                                            `${t.home.claudeRoleAuxiliary}: ${activeAuxProvider.defaultModel}`,
                                        );
                                    }
                                    if (activeSubProvider) {
                                        claudeRoleSummaryParts.push(
                                            `${t.home.claudeRoleSubagent}: ${activeSubProvider.defaultModel}`,
                                        );
                                    }
                                    const updateClaudeRoleModel = (
                                        slot:
                                            | "auxiliaryProviderId"
                                            | "subagentProviderId",
                                        value: string,
                                    ) => {
                                        const next: ClaudeRoleModelSelections = {
                                            ...claudeRoleModels,
                                            [slot]: value || null,
                                        };
                                        setClaudeRoleModels(next);
                                        writeStoredClaudeRoleModels(next);
                                    };
                                    return (
                                        <div
                                            className="popover-anchor"
                                            onClick={(e) => e.stopPropagation()}
                                        >
                                            <button
                                                className="pill-btn"
                                                type="button"
                                                onClick={() => {
                                                    if (openPopover === "model") {
                                                        setOpenPopover(null);
                                                        return;
                                                    }
                                                    setModelPopoverTab(
                                                        effectiveModelChoice?.kind ===
                                                            "peony"
                                                            ? "peony"
                                                            : "runtime",
                                                    );
                                                    setOpenPopover("model");
                                                }}
                                            >
                                                <span>
                                                    {activeModelButtonLabel}
                                                </span>
                                                {activeClaudeRoleCount > 0 && (
                                                    <span className="pill-role-badge">
                                                        +{activeClaudeRoleCount}
                                                    </span>
                                                )}
                                            </button>
                                            {openPopover === "model" && (
                                                <div className="popover model-popover">
                                                    {hasBothModelTabs && (
                                                        <div
                                                            className="model-popover-tabs"
                                                            role="tablist"
                                                        >
                                                            <button
                                                                type="button"
                                                                role="tab"
                                                                aria-selected={
                                                                    activeModelTab ===
                                                                    "runtime"
                                                                }
                                                                className={`model-popover-tab ${activeModelTab === "runtime" ? "active" : ""}`}
                                                                onClick={() =>
                                                                    setModelPopoverTab(
                                                                        "runtime",
                                                                    )
                                                                }
                                                            >
                                                                {activeAgent?.name ??
                                                                    t.home
                                                                        .runtimeModelsGroup}
                                                            </button>
                                                            <button
                                                                type="button"
                                                                role="tab"
                                                                aria-selected={
                                                                    activeModelTab ===
                                                                    "peony"
                                                                }
                                                                className={`model-popover-tab ${activeModelTab === "peony" ? "active" : ""}`}
                                                                onClick={() =>
                                                                    setModelPopoverTab(
                                                                        "peony",
                                                                    )
                                                                }
                                                            >
                                                                {
                                                                    t.home
                                                                        .peonyModelsGroup
                                                                }
                                                            </button>
                                                        </div>
                                                    )}

                                                    <div className="model-popover-list">
                                                        {activeModelTab ===
                                                        "runtime" ? (
                                                            runtimeModels.length >
                                                            0 ? (
                                                                runtimeModels.map(
                                                                    (model) => (
                                                                        <button
                                                                            key={`runtime:${model.id}`}
                                                                            className={`popover-item ${effectiveModelChoice?.kind === "runtime" && effectiveModelChoice.modelId === model.id ? "selected" : ""}`}
                                                                            type="button"
                                                                            onClick={() => {
                                                                                setDraftModelSelection(
                                                                                    {
                                                                                        kind: "runtime",
                                                                                        modelId:
                                                                                            model.id,
                                                                                    },
                                                                                );
                                                                                setOpenPopover(
                                                                                    null,
                                                                                );
                                                                            }}
                                                                        >
                                                                            <span className="popover-item-title">
                                                                                {model.displayName ||
                                                                                    model.id}
                                                                            </span>
                                                                            {model.description && (
                                                                                <span className="popover-item-desc">
                                                                                    {
                                                                                        model.description
                                                                                    }
                                                                                </span>
                                                                            )}
                                                                        </button>
                                                                    ),
                                                                )
                                                            ) : (
                                                                <button
                                                                    className={`popover-item ${effectiveModelChoice?.kind === "runtime" && effectiveModelChoice.modelId === null ? "selected" : ""}`}
                                                                    type="button"
                                                                    onClick={() => {
                                                                        setDraftModelSelection(
                                                                            {
                                                                                kind: "runtime",
                                                                                modelId:
                                                                                    null,
                                                                            },
                                                                        );
                                                                        setOpenPopover(
                                                                            null,
                                                                        );
                                                                    }}
                                                                >
                                                                    <span className="popover-item-title">
                                                                        {
                                                                            t
                                                                                .home
                                                                                .runtimeDefaultModel
                                                                        }
                                                                    </span>
                                                                </button>
                                                            )
                                                        ) : enabledModelProviders.length >
                                                          0 ? (
                                                            enabledModelProviders.map(
                                                                (provider) => (
                                                                    <button
                                                                        key={
                                                                            provider.id
                                                                        }
                                                                        className={`popover-item ${effectiveModelChoice?.kind === "peony" && effectiveModelChoice.provider.id === provider.id ? "selected" : ""}`}
                                                                        type="button"
                                                                        onClick={() => {
                                                                            setDraftModelSelection(
                                                                                {
                                                                                    kind: "peony",
                                                                                    providerId:
                                                                                        provider.id,
                                                                                },
                                                                            );
                                                                            setOpenPopover(
                                                                                null,
                                                                            );
                                                                        }}
                                                                    >
                                                                        <span className="popover-item-title">
                                                                            {
                                                                                provider.defaultModel
                                                                            }
                                                                        </span>
                                                                        <span className="popover-item-desc">
                                                                            {
                                                                                provider.name
                                                                            }
                                                                        </span>
                                                                    </button>
                                                                ),
                                                            )
                                                        ) : (
                                                            <div className="model-popover-empty">
                                                                {
                                                                    t.home
                                                                        .noCustomModels
                                                                }
                                                            </div>
                                                        )}
                                                    </div>

                                                    {allowsPeonyModels &&
                                                        activeModelTab ===
                                                            "peony" && (
                                                            <>
                                                                {isClaudeCode &&
                                                                    enabledModelProviders.length >
                                                                        0 && (
                                                                        <>
                                                                            <div className="popover-divider" />
                                                                            <div className="model-popover-roles">
                                                                                <div className="model-popover-roles-head">
                                                                                    <span className="model-popover-roles-hint">
                                                                                        {claudeRoleSummaryParts.length >
                                                                                        0
                                                                                            ? claudeRoleSummaryParts.join(
                                                                                                  " · ",
                                                                                              )
                                                                                            : t
                                                                                                  .home
                                                                                                  .claudeRoleHint}
                                                                                    </span>
                                                                                    <button
                                                                                        type="button"
                                                                                        className="model-popover-roles-toggle"
                                                                                        onClick={() =>
                                                                                            setClaudeRoleEditorOpen(
                                                                                                (
                                                                                                    prev,
                                                                                                ) =>
                                                                                                    !prev,
                                                                                            )
                                                                                        }
                                                                                    >
                                                                                        {claudeRoleEditorOpen
                                                                                            ? t
                                                                                                  .home
                                                                                                  .claudeRoleCollapse
                                                                                            : t
                                                                                                  .home
                                                                                                  .claudeRoleCustomize}
                                                                                    </button>
                                                                                </div>
                                                                                {claudeRoleEditorOpen && (
                                                                                    <div className="model-popover-roles-grid">
                                                                                        <label className="model-popover-role-row">
                                                                                            <span className="model-popover-role-label">
                                                                                                {
                                                                                                    t
                                                                                                        .home
                                                                                                        .claudeRoleAuxiliary
                                                                                                }
                                                                                            </span>
                                                                                            <select
                                                                                                className="model-popover-role-select"
                                                                                                value={
                                                                                                    activeAuxProvider?.id ??
                                                                                                    ""
                                                                                                }
                                                                                                onChange={(
                                                                                                    e,
                                                                                                ) =>
                                                                                                    updateClaudeRoleModel(
                                                                                                        "auxiliaryProviderId",
                                                                                                        e
                                                                                                            .target
                                                                                                            .value,
                                                                                                    )
                                                                                                }
                                                                                            >
                                                                                                <option value="">
                                                                                                    {
                                                                                                        t
                                                                                                            .home
                                                                                                            .claudeRoleFollowMain
                                                                                                    }
                                                                                                </option>
                                                                                                {enabledModelProviders.map(
                                                                                                    (
                                                                                                        provider,
                                                                                                    ) => (
                                                                                                        <option
                                                                                                            key={
                                                                                                                provider.id
                                                                                                            }
                                                                                                            value={
                                                                                                                provider.id
                                                                                                            }
                                                                                                        >
                                                                                                            {
                                                                                                                provider.defaultModel
                                                                                                            }{" "}
                                                                                                            (
                                                                                                            {
                                                                                                                provider.name
                                                                                                            }
                                                                                                            )
                                                                                                        </option>
                                                                                                    ),
                                                                                                )}
                                                                                            </select>
                                                                                        </label>
                                                                                        <label className="model-popover-role-row">
                                                                                            <span className="model-popover-role-label">
                                                                                                {
                                                                                                    t
                                                                                                        .home
                                                                                                        .claudeRoleSubagent
                                                                                                }
                                                                                            </span>
                                                                                            <select
                                                                                                className="model-popover-role-select"
                                                                                                value={
                                                                                                    activeSubProvider?.id ??
                                                                                                    ""
                                                                                                }
                                                                                                onChange={(
                                                                                                    e,
                                                                                                ) =>
                                                                                                    updateClaudeRoleModel(
                                                                                                        "subagentProviderId",
                                                                                                        e
                                                                                                            .target
                                                                                                            .value,
                                                                                                    )
                                                                                                }
                                                                                            >
                                                                                                <option value="">
                                                                                                    {
                                                                                                        t
                                                                                                            .home
                                                                                                            .claudeRoleFollowMain
                                                                                                    }
                                                                                                </option>
                                                                                                {enabledModelProviders.map(
                                                                                                    (
                                                                                                        provider,
                                                                                                    ) => (
                                                                                                        <option
                                                                                                            key={
                                                                                                                provider.id
                                                                                                            }
                                                                                                            value={
                                                                                                                provider.id
                                                                                                            }
                                                                                                        >
                                                                                                            {
                                                                                                                provider.defaultModel
                                                                                                            }{" "}
                                                                                                            (
                                                                                                            {
                                                                                                                provider.name
                                                                                                            }
                                                                                                            )
                                                                                                        </option>
                                                                                                    ),
                                                                                                )}
                                                                                            </select>
                                                                                        </label>
                                                                                    </div>
                                                                                )}
                                                                            </div>
                                                                        </>
                                                                    )}
                                                                <div className="popover-divider" />
                                                                <button
                                                                    className="popover-item"
                                                                    type="button"
                                                                    onClick={() => {
                                                                        setOpenPopover(
                                                                            null,
                                                                        );
                                                                        setActiveView(
                                                                            "settings",
                                                                        );
                                                                        setSettingsSection(
                                                                            "models",
                                                                        );
                                                                    }}
                                                                >
                                                                    <span className="popover-item-title">
                                                                        {
                                                                            t
                                                                                .home
                                                                                .manageModels
                                                                        }
                                                                    </span>
                                                                </button>
                                                            </>
                                                        )}
                                                </div>
                                            )}
                                        </div>
                                    );
                                })()}

                                <div
                                    className="popover-anchor"
                                    onClick={(e) => e.stopPropagation()}
                                    hidden={!activeFolderId}
                                >
                                    <button
                                        className="pill-btn"
                                        type="button"
                                        onClick={() =>
                                            setOpenPopover(
                                                openPopover === "mode"
                                                    ? null
                                                    : "mode",
                                            )
                                        }
                                    >
                                        <span>
                                            {t.home.modes[activeMode].label}
                                        </span>
                                    </button>
                                    {openPopover === "mode" && (
                                        <div className="popover">
                                            {(
                                                [
                                                    "PlanOnly",
                                                    "AskBeforeEdit",
                                                    "AutoHandle",
                                                ] as ExecutionMode[]
                                            ).map((mode) => (
                                                <button
                                                    key={mode}
                                                    className={`popover-item ${mode === activeMode ? "selected" : ""}`}
                                                    type="button"
                                                    onClick={() => {
                                                        setDraftMode(mode);
                                                        setOpenPopover(null);
                                                    }}
                                                >
                                                    <span className="popover-item-title">
                                                        {
                                                            t.home.modes[mode]
                                                                .label
                                                        }
                                                    </span>
                                                    <span className="popover-item-desc">
                                                        {
                                                            t.home.modes[mode]
                                                                .desc
                                                        }
                                                    </span>
                                                </button>
                                            ))}
                                        </div>
                                    )}
                                </div>
                            </div>

                            <div className="composer-submit">
                                {reasoningStops.length > 0 && (() => {
                                    const maxIndex = Math.max(
                                        1,
                                        reasoningStops.length - 1,
                                    );
                                    const isDragging =
                                        draggingReasoningValue !== null;
                                    const sliderValue =
                                        draggingReasoningValue ??
                                        activeReasoningIndex;
                                    const progress = Math.max(
                                        0,
                                        Math.min(1, sliderValue / maxIndex),
                                    );
                                    const activeColor =
                                        reasoningColorAt(progress);
                                    const isColored =
                                        effectiveReasoningEffort !== null ||
                                        (isDragging && progress > 0.02);
                                    const activeHint =
                                        t.home.reasoningHints[
                                            effectiveReasoningEffort ?? "default"
                                        ];
                                    return (
                                        <div
                                            className="popover-anchor"
                                            onClick={(e) => e.stopPropagation()}
                                        >
                                            <button
                                                className={`pill-btn reasoning-trigger-btn ${effectiveReasoningEffort ? "is-active" : ""}`}
                                                type="button"
                                                aria-expanded={
                                                    openPopover === "reasoning"
                                                }
                                                title={`${t.home.reasoningTitle}: ${activeReasoningLabel}`}
                                                style={
                                                    effectiveReasoningEffort
                                                        ? ({
                                                              "--reasoning-color":
                                                                  activeColor,
                                                          } as CSSProperties)
                                                        : undefined
                                                }
                                                onClick={() => {
                                                    setDraggingReasoningValue(
                                                        null,
                                                    );
                                                    setOpenPopover(
                                                        openPopover ===
                                                            "reasoning"
                                                            ? null
                                                            : "reasoning",
                                                    );
                                                }}
                                            >
                                                <span>
                                                    {`${t.home.reasoningLabel} · ${activeReasoningLabel}`}
                                                </span>
                                            </button>
                                            {openPopover === "reasoning" && (
                                                <div
                                                    className={`popover popover-right reasoning-popover ${isColored ? "is-active" : ""} ${isDragging ? "is-dragging" : ""}`}
                                                    style={
                                                        {
                                                            "--reasoning-level":
                                                                String(progress),
                                                            "--reasoning-color":
                                                                activeColor,
                                                        } as CSSProperties
                                                    }
                                                >
                                                    <div className="reasoning-popover-head">
                                                        <span className="reasoning-popover-title">
                                                            {
                                                                t.home
                                                                    .reasoningTitle
                                                            }
                                                        </span>
                                                        <div className="reasoning-popover-meta">
                                                            <span
                                                                className="reasoning-wave"
                                                                aria-hidden="true"
                                                            >
                                                                <i />
                                                                <i />
                                                                <i />
                                                                <i />
                                                                <i />
                                                            </span>
                                                            <span
                                                                key={
                                                                    activeReasoningLabel
                                                                }
                                                                className="reasoning-level-badge"
                                                            >
                                                                {
                                                                    activeReasoningLabel
                                                                }
                                                            </span>
                                                        </div>
                                                    </div>

                                                    <div className="reasoning-slider-wrap">
                                                        <div
                                                            className="reasoning-slider-glow"
                                                            aria-hidden="true"
                                                        />
                                                        <div
                                                            className="reasoning-track-bg"
                                                            aria-hidden="true"
                                                        >
                                                            <div className="reasoning-track-fill" />
                                                            <div className="reasoning-track-thumb" />
                                                        </div>
                                                        <input
                                                            className="reasoning-slider-input"
                                                            type="range"
                                                            min={0}
                                                            max={
                                                                reasoningStops.length -
                                                                1
                                                            }
                                                            step="any"
                                                            value={sliderValue}
                                                            aria-label={
                                                                t.home
                                                                    .reasoningTitle
                                                            }
                                                            aria-valuetext={
                                                                activeReasoningLabel
                                                            }
                                                            onChange={(e) => {
                                                                const raw =
                                                                    Number(
                                                                        e.target
                                                                            .value,
                                                                    );
                                                                setDraggingReasoningValue(
                                                                    raw,
                                                                );
                                                                const snapped =
                                                                    Math.round(
                                                                        raw,
                                                                    );
                                                                setDraftReasoningEffort(
                                                                    reasoningStops[
                                                                        snapped
                                                                    ]?.value ??
                                                                        null,
                                                                );
                                                            }}
                                                            onPointerUp={() =>
                                                                setDraggingReasoningValue(
                                                                    null,
                                                                )
                                                            }
                                                            onPointerCancel={() =>
                                                                setDraggingReasoningValue(
                                                                    null,
                                                                )
                                                            }
                                                            onBlur={() =>
                                                                setDraggingReasoningValue(
                                                                    null,
                                                                )
                                                            }
                                                            onKeyDown={(e) => {
                                                                let nextIndex:
                                                                    | number
                                                                    | null =
                                                                    null;
                                                                if (
                                                                    e.key ===
                                                                        "ArrowRight" ||
                                                                    e.key ===
                                                                        "ArrowUp"
                                                                ) {
                                                                    nextIndex =
                                                                        Math.min(
                                                                            reasoningStops.length -
                                                                                1,
                                                                            activeReasoningIndex +
                                                                                1,
                                                                        );
                                                                } else if (
                                                                    e.key ===
                                                                        "ArrowLeft" ||
                                                                    e.key ===
                                                                        "ArrowDown"
                                                                ) {
                                                                    nextIndex =
                                                                        Math.max(
                                                                            0,
                                                                            activeReasoningIndex -
                                                                                1,
                                                                        );
                                                                } else if (
                                                                    e.key ===
                                                                    "Home"
                                                                ) {
                                                                    nextIndex = 0;
                                                                } else if (
                                                                    e.key ===
                                                                    "End"
                                                                ) {
                                                                    nextIndex =
                                                                        reasoningStops.length -
                                                                        1;
                                                                }
                                                                if (
                                                                    nextIndex !==
                                                                    null
                                                                ) {
                                                                    e.preventDefault();
                                                                    setDraggingReasoningValue(
                                                                        null,
                                                                    );
                                                                    setDraftReasoningEffort(
                                                                        reasoningStops[
                                                                            nextIndex
                                                                        ]
                                                                            ?.value ??
                                                                            null,
                                                                    );
                                                                }
                                                            }}
                                                        />
                                                    </div>

                                                    <div className="reasoning-stops">
                                                        {reasoningStops.map(
                                                            (stop, idx) => (
                                                                <button
                                                                    key={
                                                                        stop.value ??
                                                                        "default"
                                                                    }
                                                                    type="button"
                                                                    className={`reasoning-stop-btn ${idx === activeReasoningIndex ? "selected" : ""} ${idx <= activeReasoningIndex && isColored ? "reached" : ""}`}
                                                                    onClick={() => {
                                                                        setDraggingReasoningValue(
                                                                            null,
                                                                        );
                                                                        setDraftReasoningEffort(
                                                                            stop.value,
                                                                        );
                                                                    }}
                                                                >
                                                                    <span
                                                                        className="reasoning-stop-dot"
                                                                        aria-hidden="true"
                                                                    />
                                                                    <span>
                                                                        {
                                                                            stop.label
                                                                        }
                                                                    </span>
                                                                </button>
                                                            ),
                                                        )}
                                                    </div>

                                                    <p
                                                        key={activeHint}
                                                        className="reasoning-hint"
                                                    >
                                                        {activeHint}
                                                    </p>
                                                </div>
                                            )}
                                        </div>
                                    );
                                })()}
                                {activeTask && isExecuting ? (
                                    <button className="send-btn" type="button" title={t.common.stop}
                                        aria-label={t.common.stop} disabled={stopping}
                                        onClick={() => stopTask.mutate(activeTask.id)}>
                                        <Square size={13} fill="currentColor" aria-hidden="true" />
                                    </button>
                                ) : (
                                    <button className="send-btn" type="button" aria-label={t.common.send}
                                        disabled={prompt.trim().length === 0 || sending || savingWorkspace || Boolean(selectedTaskId && !activeTask)}
                                        onClick={() => void handleSend()}>
                                        <ArrowUp size={15} aria-hidden="true" />
                                    </button>
                                )}
                            </div>
                        </div>
                    </div>
                </div>
            </main>

            <aside className="drawer" hidden={!drawerVisible}>
                <div className="drawer-header">
                    <div className="drawer-tabs">
                        <button
                            className={`drawer-tab ${drawerTab === "artifacts" ? "active" : ""}`}
                            type="button"
                            onClick={() => setDrawerTab("artifacts")}
                        >
                            {t.home.tabArtifacts}
                        </button>
                        <button
                            className={`drawer-tab ${drawerTab === "changes" ? "active" : ""}`}
                            type="button"
                            onClick={() => setDrawerTab("changes")}
                        >
                            {t.home.tabChanges}
                        </button>
                    </div>
                    <button
                        className="icon-btn"
                        type="button"
                        onClick={() => setDrawerOpen(false)}
                    >
                        ×
                    </button>
                </div>

                <div className="drawer-body">
                    {drawerTab === "artifacts" ? (
                        artifactQuery.isLoading ? <Loading label={t.home.artifactLoading} /> : artifactQuery.isError || artifacts.length === 0 ? (
                            <div className="empty-drawer" role="status">
                                {artifactQuery.isError ? t.home.artifactUnavailable : t.home.emptyArtifacts}
                            </div>
                        ) : artifacts.map((artifact) => (
                            <section className="change-card" key={artifact.id}>
                                <div className="change-head">
                                    <span className="change-name" title={artifact.relativePath}>{artifact.label}</span>
                                    <div className="row-actions">
                                        <button className="btn-secondary" type="button" aria-pressed={selectedArtifactId === artifact.id}
                                            aria-label={`${t.home.previewArtifact}: ${artifact.label}`} title={t.home.previewArtifact}
                                            onClick={() => setPreviewSelection(selectedArtifactId === artifact.id ? null : { taskId: activeTask!.id, artifactId: artifact.id })}>
                                            {t.home.previewArtifact}
                                        </button>
                                        <button className="btn-secondary" type="button" aria-label={`${t.home.openArtifact}: ${artifact.label}`} title={t.home.openArtifact}
                                            onClick={async () => {
                                                try {
                                                    if (!await window.peonyai?.openTaskArtifact(activeTask!.id, artifact.id)) showToast(t.home.artifactUnavailable);
                                                } catch {
                                                    showToast(t.home.artifactUnavailable);
                                                }
                                            }}>
                                            {t.home.openArtifact}
                                        </button>
                                    </div>
                                </div>
                                {selectedArtifactId === artifact.id && (
                                    preview?.rows ? (
                                        <div className="response-markdown" style={{ overflow: "auto" }}>
                                            <table><tbody>{preview.rows.map((row, rowIndex) => (
                                                <tr key={rowIndex}>{row.map((cell, cellIndex) => rowIndex === 0
                                                    ? <th scope="col" key={cellIndex}>{cell}</th>
                                                    : <td key={cellIndex}>{cell}</td>)}</tr>
                                            ))}</tbody></table>
                                        </div>
                                    ) : preview?.text != null ? (
                                        /\.(md|markdown)$/i.test(artifact.relativePath)
                                            ? <ResponseMarkdown content={preview.text} localPreview />
                                            : <pre style={{ whiteSpace: "pre-wrap", overflowWrap: "anywhere" }}>{preview.text}</pre>
                                    ) : (
                                        previewQuery.isLoading ? <Loading label={t.home.artifactLoading} size="sm" layout="inline" /> : (
                                            <div role="status">{previewQuery.isError ? t.home.artifactUnavailable : t.home.artifactNoPreview}</div>
                                        )
                                    )
                                )}
                            </section>
                        ))
                    ) : changes.length === 0 ? (
                        <div className="empty-drawer">
                            {t.home.emptyChanges}
                        </div>
                    ) : (
                        <>
                            <div className="restore-banner">
                                <div>
                                    <strong>{t.home.restoreBannerTitle}</strong>
                                    <span>{t.home.restoreBannerDesc}</span>
                                </div>
                                <button
                                    className="btn-ghost-danger"
                                    type="button"
                                    disabled={activeChangesCount === 0}
                                    onClick={() => void handleRestore()}
                                >
                                    {t.common.restoreAll}
                                </button>
                            </div>
                            {changes.map((c) => {
                                const changeType = typeof c.changeType === "number"
                                    ? (["Added", "Modified", "Deleted"] as const)[c.changeType]
                                    : c.changeType;
                                return (
                                <div key={c.id} className="change-card">
                                    <div className="change-head">
                                        <span className="change-name">
                                            {c.relativePath}
                                        </span>
                                        <div className="row-actions">
                                            <span
                                                className={`badge ${c.restored ? "badge-restored" : "badge-modified"}`}
                                            >
                                                {c.restored
                                                    ? copy.home.restored
                                                    : copy.home.changes[changeType] ?? String(c.changeType)}
                                            </span>
                                            {!c.restored && (
                                                <button
                                                    className="btn-secondary"
                                                    type="button"
                                                    onClick={() =>
                                                        void handleRestore(c.id)
                                                    }
                                                >
                                                    {t.common.restore}
                                                </button>
                                            )}
                                        </div>
                                        {c.diffPreview && <p className="change-name">{c.diffPreview}</p>}
                                    </div>
                                </div>
                                );
                            })}
                        </>
                    )}
                </div>
            </aside>
        </div>
    );
}
