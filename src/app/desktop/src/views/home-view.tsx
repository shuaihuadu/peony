import { useEffect, useMemo, useRef, useState } from "react";
import { keepPreviousData, skipToken, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowUp, BotPlus, ChevronLeft, ChevronRight, Copy, Download, Plus, Search, Square, X } from "lucide-react";
import { AgentIcon } from "../components/agent-icon";
import { ResponseMarkdown } from "../components/response-markdown";
import { AnimatedLogo } from "../components/ui/animated-logo";
import { Loading } from "../components/ui/loading";
import { resources } from "../shared/i18n/resources";
import { viewCopy } from "../shared/i18n/view-copy";
import {
    formatConversationMarkdown,
    sanitizeFileName,
    saveTextWithFallback,
} from "./export-helpers";
import {
    hostClient,
    HostRequestError,
    type AgentModelRole,
    type AgentModelSelectionPolicy,
    type ApprovalAction,
    type ExecutionMode,
    type ReasoningEffort,
    type ReplyFeedback,
    type SkillDescriptor,
    type StreamedTaskEvent,
} from "../shared/network/host-client";
import { useAppStore } from "../stores/app-store";
import { ReplyActions } from "./reply-actions";
import { readTaskConversation } from "./task-conversation";
import { ConversationStep } from "./conversation-step";
import { ConversationTodos } from "./conversation-todos";
import { ConversationRunSummary } from "./conversation-run-summary";
import { LogoAnimation } from "./logo-animation";
import {
    readStoredAgentRoleModels,
    resolveAgentRoleModelsPayload,
    writeStoredAgentRoleModels,
    type AgentRoleSelectionsByAgent,
    type DraftModelSelection,
} from "./agent-role-models";
import { ModelSelectorPopover } from "./model-selector-popover";
import { ReasoningEffortPopover } from "./reasoning-effort-popover";
import {
    buildSlashCommands,
    composePromptWithSkills,
    filterSlashCommands,
    parseDirectSlashCommand,
    parseEffortArgument,
    parseModeArgument,
    parseSlashTrigger,
    removeSlashTrigger,
    type SlashCommandItem,
    type SlashTriggerMatch,
} from "./slash-commands";
import {
    buildMentionItems,
    filterMentionItems,
    parseMentionTrigger,
    removeMentionTrigger,
    type MentionItem,
    type MentionTriggerMatch,
} from "./mention-items";
import { MentionPopover } from "./mention-popover";
import { SlashCommandPopover } from "./slash-command-popover";
import { TaskListRow } from "./task-list-row";

const taskPageSize = 20;

const normalizeMode = (raw: ExecutionMode | number): ExecutionMode => {
    if (raw === 0 || raw === "PlanOnly") return "PlanOnly";
    if (raw === 2 || raw === "AutoHandle") return "AutoHandle";
    return "AskBeforeEdit";
};

const FALLBACK_MODEL_POLICY_BY_AGENT: Readonly<
    Record<string, AgentModelSelectionPolicy>
> = {
    antigravity: "RuntimeOnly",
    codex: "RuntimeOrPeony",
    "claude-code": "RuntimeOrPeony",
    "github-copilot": "RuntimeOrPeony",
};

const normalizeModelPolicy = (
    raw: AgentModelSelectionPolicy | number | undefined,
    agentId: string,
): AgentModelSelectionPolicy => {
    if (raw === 2 || raw === "RuntimeOnly") return "RuntimeOnly";
    if (raw === 1 || raw === "RuntimeOrPeony") return "RuntimeOrPeony";
    if (raw === 0 || raw === "PeonyOnly") return "PeonyOnly";
    return FALLBACK_MODEL_POLICY_BY_AGENT[agentId] ?? "PeonyOnly";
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
    const [taskSearchQuery, setTaskSearchQuery] = useState("");
    const [taskAgentFilter, setTaskAgentFilter] = useState("");
    const [draftFolderId, setDraftFolderId] = useState<string | null | undefined>(undefined);
    const [savingWorkspace, setSavingWorkspace] = useState(false);
    const [sending, setSending] = useState(false);
    const [draftAgentId, setDraftAgentId] = useState<string>("peony-agent");
    const [draftModelSelection, setDraftModelSelection] = useState<DraftModelSelection>(null);
    const [draftReasoningEffort, setDraftReasoningEffort] = useState<ReasoningEffort | null>(null);
    const [draftMode, setDraftMode] = useState<ExecutionMode>("AskBeforeEdit");
    const [prompt, setPrompt] = useState("");
    const [attachedFiles, setAttachedFiles] = useState<string[]>([]);
    const [imagePreviews, setImagePreviews] = useState<Record<string, string>>({});
    const [composerDragOver, setComposerDragOver] = useState(false);
    const [selectedSkills, setSelectedSkills] = useState<SkillDescriptor[]>([]);
    const [slashTrigger, setSlashTrigger] = useState<SlashTriggerMatch | null>(null);
    const [slashSelectedIndex, setSlashSelectedIndex] = useState(0);
    const [mentionTrigger, setMentionTrigger] = useState<MentionTriggerMatch | null>(null);
    const [mentionSelectedIndex, setMentionSelectedIndex] = useState(0);
    const [previewSelection, setPreviewSelection] = useState<{ taskId: string; artifactId: string } | null>(null);
    const [openPopover, setOpenPopover] = useState<
        "folder" | "agent" | "model" | "reasoning" | "mode" | null
    >(null);
    const [roleModelsByAgent, setRoleModelsByAgent] =
        useState<AgentRoleSelectionsByAgent>(readStoredAgentRoleModels);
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
        queryKey: ["tasks", "page", taskPageNumber, taskSearchQuery.trim(), taskAgentFilter],
        queryFn: () =>
            hostClient.listTaskPage(taskPageNumber, taskPageSize, {
                query: taskSearchQuery.trim() || undefined,
                agentId: taskAgentFilter || undefined,
            }),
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
    const skillsQuery = useQuery({
        queryKey: ["skills"],
        queryFn: hostClient.listSkills,
        staleTime: 60_000,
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
    const folderFilesQuery = useQuery({
        queryKey: ["folder-files", activeFolderId],
        queryFn: activeFolderId
            ? () => hostClient.listFolderFiles(activeFolderId)
            : skipToken,
        enabled: Boolean(activeFolderId && mentionTrigger),
        staleTime: 15_000,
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
    const activeMode: ExecutionMode = activeTask
        ? normalizeMode(activeTask.executionMode)
        : draftMode;
    const activeTaskTitleRef = useRef(activeTask?.title ?? "");
    useEffect(() => {
        activeTaskTitleRef.current = activeTask?.title ?? "";
    }, [activeTask?.title]);

    useEffect(() => {
        if (!activeTask?.id) return;
        const controller = new AbortController();
        const taskId = activeTask.id;
        const connectedAt = Date.now();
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
                        if (Date.now() - connectedAt > 1500) {
                            void window.peonyai?.notify?.({
                                title:
                                    evt.eventType === "RunCompletedEvent"
                                        ? "Peony"
                                        : "Peony · Error",
                                body:
                                    activeTaskTitleRef.current ||
                                    "Task finished",
                                onlyWhenBackground: true,
                            });
                        }
                    }
                    if (
                        evt.eventType === "ApprovalRequiredEvent" &&
                        Date.now() - connectedAt > 1500
                    ) {
                        void window.peonyai?.notify?.({
                            title: "Peony",
                            body:
                                (typeof evt.payload.summary === "string" &&
                                    evt.payload.summary) ||
                                activeTaskTitleRef.current ||
                                "Approval required",
                            onlyWhenBackground: true,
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

    const readFileAsDataUrl = (file: File): Promise<string> =>
        new Promise((resolve, reject) => {
            const reader = new FileReader();
            reader.onload = () => resolve(typeof reader.result === "string" ? reader.result : "");
            reader.onerror = () => reject(reader.error ?? new Error("Failed to read file"));
            reader.readAsDataURL(file);
        });

    const attachDroppedOrPastedFiles = async (files: ReadonlyArray<File>) => {
        if (files.length === 0) return;
        const addedPaths: string[] = [];
        const addedPreviews: Record<string, string> = {};

        for (const file of files) {
            const isImage = file.type.startsWith("image/");
            const diskPath = window.peonyai?.getPathForFile?.(file) || "";
            if (diskPath) {
                addedPaths.push(diskPath);
                if (isImage) {
                    try {
                        const dataUrl = await readFileAsDataUrl(file);
                        if (dataUrl) addedPreviews[diskPath] = dataUrl;
                    } catch {
                        // Ignore preview failure.
                    }
                }
                continue;
            }

            if (isImage && window.peonyai?.savePastedImage) {
                try {
                    const dataUrl = await readFileAsDataUrl(file);
                    const commaIdx = dataUrl.indexOf(",");
                    if (commaIdx > 0) {
                        const savedPath = await window.peonyai.savePastedImage({
                            base64: dataUrl.slice(commaIdx + 1),
                            mimeType: file.type || "image/png",
                            fileName: file.name || undefined,
                        });
                        if (savedPath) {
                            addedPaths.push(savedPath);
                            addedPreviews[savedPath] = dataUrl;
                        }
                    }
                } catch (err) {
                    showToast(err instanceof Error ? err.message : String(err));
                }
            }
        }

        if (addedPaths.length > 0) {
            setAttachedFiles((current) => {
                const merged = [...current];
                for (const p of addedPaths) {
                    if (!merged.includes(p)) merged.push(p);
                }
                return merged;
            });
        }
        if (Object.keys(addedPreviews).length > 0) {
            setImagePreviews((current) => ({ ...current, ...addedPreviews }));
        }
    };

    const slashCommands = useMemo(
        () =>
            buildSlashCommands({
                skills: skillsQuery.data ?? [],
                isExecuting,
                canChooseFolder,
                hasReasoningStops: reasoningStops.length > 0,
                labels: {
                    newDesc: t.home.slash.newDesc,
                    clearDesc: t.home.slash.clearDesc,
                    folderDesc: t.home.slash.folderDesc,
                    modelDesc: t.home.slash.modelDesc,
                    modeDesc: t.home.slash.modeDesc,
                    effortDesc: t.home.slash.effortDesc,
                    stopDesc: t.home.slash.stopDesc,
                },
            }),
        [
            skillsQuery.data,
            isExecuting,
            canChooseFolder,
            reasoningStops.length,
            t.home.slash,
        ],
    );

    const filteredSlashCommands = useMemo(
        () =>
            slashTrigger
                ? filterSlashCommands(slashCommands, slashTrigger.query)
                : [],
        [slashCommands, slashTrigger],
    );

    const activeSlashIndex =
        filteredSlashCommands.length > 0
            ? Math.min(slashSelectedIndex, filteredSlashCommands.length - 1)
            : 0;

    const mentionItems = useMemo(
        () =>
            buildMentionItems({
                files: folderFilesQuery.data ?? [],
                attachedFiles,
                agents: allAgents,
                canSwitchAgent: !activeTask,
                activeAgentId: normalizedActiveAgentId,
            }),
        [
            folderFilesQuery.data,
            attachedFiles,
            allAgents,
            activeTask,
            normalizedActiveAgentId,
        ],
    );

    const filteredMentionItems = useMemo(
        () =>
            mentionTrigger
                ? filterMentionItems(mentionItems, mentionTrigger.query)
                : [],
        [mentionItems, mentionTrigger],
    );

    const activeMentionIndex =
        filteredMentionItems.length > 0
            ? Math.min(mentionSelectedIndex, filteredMentionItems.length - 1)
            : 0;

    const executeMentionItem = (
        item: MentionItem,
        activeTrigger: MentionTriggerMatch,
    ) => {
        setMentionTrigger(null);
        setMentionSelectedIndex(0);
        setPrompt((current) => removeMentionTrigger(current, activeTrigger));

        if (item.filePath) {
            const pickedFile = item.filePath;
            setAttachedFiles((current) =>
                current.includes(pickedFile) ? current : [...current, pickedFile],
            );
            return;
        }

        if (item.agent && !activeTask) {
            setDraftAgentId(item.agent.id);
            setDraftModelSelection(null);
            showToast(t.home.mention.switchedAgent(item.agent.name));
        }
    };

    const executeSlashCommand = (
        command: SlashCommandItem,
        rawArgs = "",
        activeTrigger: SlashTriggerMatch | null = null,
    ) => {
        setSlashTrigger(null);
        setSlashSelectedIndex(0);

        if (command.skill) {
            const pickedSkill = command.skill;
            setSelectedSkills((current) =>
                current.some((item) => item.id === pickedSkill.id)
                    ? current
                    : [...current, pickedSkill],
            );
            setPrompt((current) =>
                activeTrigger ? removeSlashTrigger(current, activeTrigger) : "",
            );
            return;
        }

        const clearInput = () =>
            setPrompt((current) =>
                activeTrigger ? removeSlashTrigger(current, activeTrigger) : "",
            );

        switch (command.builtinId) {
            case "new":
                setSelectedTaskId(null);
                setPrompt("");
                setAttachedFiles([]);
                setSelectedSkills([]);
                setOpenPopover(null);
                break;
            case "clear":
                setPrompt("");
                setAttachedFiles([]);
                setSelectedSkills([]);
                break;
            case "folder":
                clearInput();
                if (canChooseFolder) {
                    setOpenPopover("folder");
                }
                break;
            case "model":
                clearInput();
                setOpenPopover("model");
                break;
            case "mode": {
                clearInput();
                const parsedMode = rawArgs ? parseModeArgument(rawArgs) : null;
                if (parsedMode) {
                    setDraftMode(parsedMode);
                    showToast(t.home.modes[parsedMode].label);
                } else {
                    setOpenPopover("mode");
                }
                break;
            }
            case "effort": {
                clearInput();
                if (rawArgs) {
                    const parsedEffort = parseEffortArgument(rawArgs);
                    if (
                        parsedEffort.matched &&
                        (parsedEffort.value === null ||
                            reasoningStops.some(
                                (stop) => stop.value === parsedEffort.value,
                            ))
                    ) {
                        setDraftReasoningEffort(parsedEffort.value);
                        const label =
                            reasoningStops.find(
                                (stop) => stop.value === parsedEffort.value,
                            )?.label ?? t.home.reasoningDefault;
                        showToast(`${t.home.reasoningTitle} · ${label}`);
                    } else {
                        showToast(t.home.slash.effortUnsupported);
                    }
                } else if (reasoningStops.length > 0) {
                    setOpenPopover("reasoning");
                }
                break;
            }
            case "stop":
                clearInput();
                if (activeTask && isExecuting) {
                    stopTask.mutate(activeTask.id);
                }
                break;
            default:
                break;
        }
    };

    const handleSend = async () => {
        const trimmed = prompt.trim();
        const directSlash = parseDirectSlashCommand(trimmed);
        if (directSlash) {
            const matchedBuiltin = slashCommands.find(
                (item) =>
                    item.group === "builtin" &&
                    (item.name === directSlash.commandName ||
                        item.aliases.some(
                            (alias) =>
                                alias.toLowerCase() === directSlash.commandName,
                        )),
            );
            if (matchedBuiltin) {
                executeSlashCommand(matchedBuiltin, directSlash.args, null);
                return;
            }
        }

        const effectivePrompt = composePromptWithSkills(trimmed, selectedSkills);
        if (!effectivePrompt || isExecuting || sending || savingWorkspace || (selectedTaskId && !activeTask)) return;
        if (!activeFolderId && !supportsFolderlessChat) {
            showToast(t.home.agentNeedsFolder);
            return;
        }

        setSlashTrigger(null);
        setMentionTrigger(null);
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
        const supportedRolesForActiveAgent: ReadonlyArray<AgentModelRole> =
            agentModelsQuery.data?.supportedModelRoles ?? [];
        const chosenRoleModels =
            effectiveModelChoice?.kind === "peony"
                ? resolveAgentRoleModelsPayload(
                      supportedRolesForActiveAgent,
                      roleModelsByAgent[normalizedActiveAgentId],
                      enabledModelProviders,
                  )
                : undefined;
        const filesToSend = attachedFiles.length > 0 ? attachedFiles : undefined;
        try {
            if (!activeTask) {
                const created = await hostClient.createTask({
                    folderId: activeFolderId,
                    prompt: effectivePrompt,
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
                setSelectedSkills((current) => current === selectedSkills ? [] : current);
                queryClient.setQueryData(["tasks", "detail", created.id], created);
                setTaskPageNumber(1);
                taskListRef.current?.scrollTo(0, 0);
                setSelectedTaskId(created.id);
                await queryClient.invalidateQueries({ queryKey: ["tasks"] });
            } else {
                await hostClient.sendTaskMessage(
                    activeTask.id,
                    effectivePrompt,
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
                    setSelectedSkills((current) => current === selectedSkills ? [] : current);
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
                            setImagePreviews({});
                            setSelectedSkills([]);
                        }}
                    >
                        <span className="new-task-left">
                            <span>{t.home.newTask}</span>
                        </span>
                        <Plus size={15} aria-hidden="true" />
                    </button>
                </div>

                <div className="sidebar-search-bar">
                    <div className="sidebar-search-input-wrap">
                        <Search size={13} aria-hidden="true" />
                        <input
                            type="search"
                            className="sidebar-search-input"
                            value={taskSearchQuery}
                            placeholder={t.home.searchTasksPlaceholder}
                            aria-label={t.home.searchTasksPlaceholder}
                            onChange={(e) => {
                                setTaskSearchQuery(e.target.value);
                                setTaskPageNumber(1);
                            }}
                        />
                        {taskSearchQuery && (
                            <button
                                type="button"
                                className="sidebar-search-clear"
                                aria-label={t.common.remove}
                                onClick={() => {
                                    setTaskSearchQuery("");
                                    setTaskPageNumber(1);
                                }}
                            >
                                <X size={12} aria-hidden="true" />
                            </button>
                        )}
                    </div>
                    {allAgents.length > 1 && (
                        <select
                            className="sidebar-agent-filter"
                            value={taskAgentFilter}
                            aria-label={t.home.allAgentsFilter}
                            onChange={(e) => {
                                setTaskAgentFilter(e.target.value);
                                setTaskPageNumber(1);
                            }}
                        >
                            <option value="">{t.home.allAgentsFilter}</option>
                            {allAgents.map((agent) => (
                                <option key={agent.id} value={agent.id}>
                                    {agent.name}
                                </option>
                            ))}
                        </select>
                    )}
                </div>

                <div className="task-nav" ref={taskListRef} aria-busy={tasksQuery.isPending || tasksQuery.isFetching && tasksQuery.isPlaceholderData}>
                    {tasks.length === 0 ? (
                        tasksQuery.isPending ? <Loading label={t.home.tasksLoading} size="sm" layout="inline" /> : (
                            <div className="empty-drawer" role="status">
                                {tasksQuery.isError
                                    ? t.home.tasksUnavailable
                                    : taskSearchQuery.trim() || taskAgentFilter
                                      ? t.home.noMatchingTasks
                                      : t.home.emptyTasks}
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
                        {activeTask && turns.length > 0 && (
                            <>
                                <button
                                    className="drawer-toggle-btn"
                                    type="button"
                                    title={locale === "zh-CN" ? "复制整段会话为 Markdown" : "Copy conversation as Markdown"}
                                    onClick={() => {
                                        const normalizedAgentId =
                                            activeTask.agentId === "peony"
                                                ? "peony-agent"
                                                : activeTask.agentId;
                                        const taskAgent = allAgents.find((a) => a.id === normalizedAgentId);
                                        const md = formatConversationMarkdown({
                                            title: activeTask.title,
                                            agentName: taskAgent?.name ?? activeTask.agentId,
                                            folderName: activeFolder?.name,
                                            turns,
                                            locale,
                                        });
                                        void navigator.clipboard
                                            .writeText(md)
                                            .then(() =>
                                                showToast(
                                                    locale === "zh-CN"
                                                        ? "已复制整段会话（Markdown）"
                                                        : "Conversation copied as Markdown",
                                                ),
                                            )
                                            .catch(() =>
                                                showToast(
                                                    locale === "zh-CN" ? "复制失败" : "Copy failed",
                                                ),
                                            );
                                    }}
                                >
                                    <Copy size={13} aria-hidden="true" />
                                    <span>{locale === "zh-CN" ? "复制会话" : "Copy"}</span>
                                </button>
                                <button
                                    className="drawer-toggle-btn"
                                    type="button"
                                    title={locale === "zh-CN" ? "导出会话为 Markdown 文件" : "Export conversation as Markdown file"}
                                    onClick={() => {
                                        const normalizedAgentId =
                                            activeTask.agentId === "peony"
                                                ? "peony-agent"
                                                : activeTask.agentId;
                                        const taskAgent = allAgents.find((a) => a.id === normalizedAgentId);
                                        const md = formatConversationMarkdown({
                                            title: activeTask.title,
                                            agentName: taskAgent?.name ?? activeTask.agentId,
                                            folderName: activeFolder?.name,
                                            turns,
                                            locale,
                                        });
                                        const fileName = `${sanitizeFileName(activeTask.title, "conversation")}.md`;
                                        void saveTextWithFallback({
                                            defaultFileName: fileName,
                                            content: md,
                                            title: locale === "zh-CN" ? "导出对话为 Markdown" : "Export conversation",
                                            mimeType: "text/markdown;charset=utf-8",
                                            filters: [{ name: "Markdown", extensions: ["md"] }],
                                        })
                                            .then((saved) => {
                                                if (saved) {
                                                    showToast(
                                                        locale === "zh-CN"
                                                            ? "已导出 Markdown 对话记录"
                                                            : "Conversation exported to Markdown",
                                                    );
                                                }
                                            })
                                            .catch(() =>
                                                showToast(
                                                    locale === "zh-CN" ? "导出失败" : "Export failed",
                                                ),
                                            );
                                    }}
                                >
                                    <Download size={13} aria-hidden="true" />
                                    <span>{locale === "zh-CN" ? "导出 MD" : "Export MD"}</span>
                                </button>
                            </>
                        )}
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
                    <div
                        className={`composer-box ${composerDragOver ? "is-drag-over" : ""}`}
                        onDragOver={(e) => {
                            if (e.dataTransfer.types.includes("Files")) {
                                e.preventDefault();
                                setComposerDragOver(true);
                            }
                        }}
                        onDragLeave={(e) => {
                            if (!e.currentTarget.contains(e.relatedTarget as Node | null)) {
                                setComposerDragOver(false);
                            }
                        }}
                        onDrop={(e) => {
                            setComposerDragOver(false);
                            const dropped = Array.from(e.dataTransfer.files ?? []);
                            if (dropped.length > 0) {
                                e.preventDefault();
                                void attachDroppedOrPastedFiles(dropped);
                            }
                        }}
                    >
                        {slashTrigger && (
                            <SlashCommandPopover
                                commands={filteredSlashCommands}
                                query={slashTrigger.query}
                                selectedIndex={activeSlashIndex}
                                onHoverIndex={setSlashSelectedIndex}
                                onSelect={(command) =>
                                    executeSlashCommand(
                                        command,
                                        "",
                                        slashTrigger,
                                    )
                                }
                                groupLabels={{
                                    builtin: t.home.slash.groupBuiltin,
                                    skill: t.home.slash.groupSkill,
                                }}
                                emptyLabel={t.home.slash.empty}
                                footerHints={{
                                    navigate: t.home.slash.hintNavigate,
                                    select: t.home.slash.hintSelect,
                                    close: t.home.slash.hintClose,
                                }}
                            />
                        )}
                        {!slashTrigger && mentionTrigger && (
                            <MentionPopover
                                items={filteredMentionItems}
                                query={mentionTrigger.query}
                                selectedIndex={activeMentionIndex}
                                onHoverIndex={setMentionSelectedIndex}
                                onSelect={(item) =>
                                    executeMentionItem(item, mentionTrigger)
                                }
                                groupLabels={{
                                    file: t.home.mention.groupFile,
                                    agent: t.home.mention.groupAgent,
                                }}
                                activeBadgeLabel={t.home.mention.activeBadge}
                                emptyLabel={t.home.mention.empty}
                                loadingLabel={t.home.mention.loadingFiles}
                                isLoading={
                                    Boolean(activeFolderId) &&
                                    folderFilesQuery.isLoading
                                }
                                footerHints={{
                                    navigate: t.home.slash.hintNavigate,
                                    select: t.home.slash.hintSelect,
                                    close: t.home.slash.hintClose,
                                }}
                            />
                        )}
                        {activeTask && todos && todos.items.length > 0 && clearedTodos[activeTask.id] !== todos.seq && (
                            <ConversationTodos key={activeTask.id} items={todos.items} title={t.home.runTodos}
                                clearLabel={t.home.clearRunTodos} statusLabels={t.home.toolStatus}
                                onClear={() => setClearedTodos((current) => ({ ...current, [activeTask.id]: todos.seq }))} />
                        )}
                        {(selectedSkills.length > 0 || attachedFiles.length > 0) && (
                            <div className="attached-files">
                                {selectedSkills.map((skill) => (
                                    <span
                                        key={`skill:${skill.id}`}
                                        className="attached-chip attached-skill-chip"
                                        title={skill.sourcePath}
                                    >
                                        <span>
                                            {`${t.home.slash.skillChipPrefix}: /${skill.name}`}
                                        </span>
                                        <button
                                            type="button"
                                            onClick={() =>
                                                setSelectedSkills((current) =>
                                                    current.filter(
                                                        (item) =>
                                                            item.id !== skill.id,
                                                    ),
                                                )
                                            }
                                        >
                                            ×
                                        </button>
                                    </span>
                                ))}
                                {attachedFiles.map((file) => {
                                    const label =
                                        file.split(/[\\/]/).pop() || file;
                                    const previewSrc = imagePreviews[file];
                                    return (
                                        <span
                                            key={file}
                                            className={`attached-chip ${previewSrc ? "attached-image-chip" : ""}`}
                                            title={file}
                                        >
                                            {previewSrc && (
                                                <img
                                                    src={previewSrc}
                                                    alt={label}
                                                    className="attached-image-thumb"
                                                />
                                            )}
                                            <span>{label}</span>
                                            <button
                                                type="button"
                                                onClick={() => {
                                                    setAttachedFiles((current) =>
                                                        current.filter(
                                                            (item) =>
                                                                item !== file,
                                                        ),
                                                    );
                                                    if (previewSrc) {
                                                        setImagePreviews((current) => {
                                                            const next = { ...current };
                                                            delete next[file];
                                                            return next;
                                                        });
                                                    }
                                                }}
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
                            onPaste={(e) => {
                                const clipboardFiles = Array.from(
                                    e.clipboardData?.files ?? [],
                                ).filter((file) => file.type.startsWith("image/"));
                                if (clipboardFiles.length > 0) {
                                    e.preventDefault();
                                    void attachDroppedOrPastedFiles(clipboardFiles);
                                }
                            }}
                            onChange={(e) => {
                                const nextValue = e.target.value;
                                const cursor =
                                    e.target.selectionStart ?? nextValue.length;
                                setPrompt(nextValue);
                                const nextSlash = parseSlashTrigger(
                                    nextValue,
                                    cursor,
                                );
                                if (nextSlash) {
                                    setSlashTrigger(nextSlash);
                                    setSlashSelectedIndex(0);
                                    setMentionTrigger(null);
                                } else {
                                    setSlashTrigger(null);
                                    const nextMention = parseMentionTrigger(
                                        nextValue,
                                        cursor,
                                    );
                                    setMentionTrigger(nextMention);
                                    setMentionSelectedIndex(0);
                                }
                            }}
                            onKeyDown={(e) => {
                                if (
                                    e.nativeEvent.isComposing ||
                                    e.nativeEvent.keyCode === 229
                                ) {
                                    return;
                                }
                                if (slashTrigger) {
                                    if (e.key === "Escape") {
                                        e.preventDefault();
                                        setSlashTrigger(null);
                                        return;
                                    }
                                    if (
                                        e.key === "ArrowDown" &&
                                        filteredSlashCommands.length > 0
                                    ) {
                                        e.preventDefault();
                                        setSlashSelectedIndex(
                                            (activeSlashIndex + 1) %
                                                filteredSlashCommands.length,
                                        );
                                        return;
                                    }
                                    if (
                                        e.key === "ArrowUp" &&
                                        filteredSlashCommands.length > 0
                                    ) {
                                        e.preventDefault();
                                        setSlashSelectedIndex(
                                            (activeSlashIndex -
                                                1 +
                                                filteredSlashCommands.length) %
                                                filteredSlashCommands.length,
                                        );
                                        return;
                                    }
                                    if (
                                        (e.key === "Tab" ||
                                            (e.key === "Enter" && !e.shiftKey)) &&
                                        filteredSlashCommands.length > 0
                                    ) {
                                        e.preventDefault();
                                        executeSlashCommand(
                                            filteredSlashCommands[
                                                activeSlashIndex
                                            ],
                                            "",
                                            slashTrigger,
                                        );
                                        return;
                                    }
                                }
                                if (mentionTrigger) {
                                    if (e.key === "Escape") {
                                        e.preventDefault();
                                        setMentionTrigger(null);
                                        return;
                                    }
                                    if (
                                        e.key === "ArrowDown" &&
                                        filteredMentionItems.length > 0
                                    ) {
                                        e.preventDefault();
                                        setMentionSelectedIndex(
                                            (activeMentionIndex + 1) %
                                                filteredMentionItems.length,
                                        );
                                        return;
                                    }
                                    if (
                                        e.key === "ArrowUp" &&
                                        filteredMentionItems.length > 0
                                    ) {
                                        e.preventDefault();
                                        setMentionSelectedIndex(
                                            (activeMentionIndex -
                                                1 +
                                                filteredMentionItems.length) %
                                                filteredMentionItems.length,
                                        );
                                        return;
                                    }
                                    if (
                                        (e.key === "Tab" ||
                                            (e.key === "Enter" && !e.shiftKey)) &&
                                        filteredMentionItems.length > 0
                                    ) {
                                        e.preventDefault();
                                        executeMentionItem(
                                            filteredMentionItems[
                                                activeMentionIndex
                                            ],
                                            mentionTrigger,
                                        );
                                        return;
                                    }
                                }
                                if (e.key === "Enter" && !e.shiftKey) {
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

                                {showModelSelector && (
                                    <ModelSelectorPopover
                                        isOpen={openPopover === "model"}
                                        onOpenChange={(open) =>
                                            setOpenPopover(open ? "model" : null)
                                        }
                                        activeAgentName={activeAgent?.name}
                                        allowsRuntimeModels={allowsRuntimeModels}
                                        allowsPeonyModels={allowsPeonyModels}
                                        runtimeModels={runtimeModels}
                                        isLoadingRuntimeModels={
                                            agentModelsQuery.isLoading ||
                                            agentModelsQuery.isFetching
                                        }
                                        onRefreshRuntimeModels={() => {
                                            void queryClient
                                                .fetchQuery({
                                                    queryKey: [
                                                        "agent-models",
                                                        normalizedActiveAgentId,
                                                    ],
                                                    queryFn: () =>
                                                        hostClient.getAgentModels(
                                                            normalizedActiveAgentId,
                                                            true,
                                                        ),
                                                    staleTime: 0,
                                                })
                                                .catch(() => {
                                                    // Ignore transient probe errors; UI stays responsive.
                                                });
                                        }}
                                        enabledModelProviders={
                                            enabledModelProviders
                                        }
                                        effectiveModelChoice={
                                            effectiveModelChoice
                                        }
                                        activeModelButtonLabel={
                                            activeModelButtonLabel
                                        }
                                        supportedModelRoles={
                                            agentModelsQuery.data
                                                ?.supportedModelRoles ?? []
                                        }
                                        roleSelections={
                                            roleModelsByAgent[
                                                normalizedActiveAgentId
                                            ]
                                        }
                                        onRoleSelectionChange={(
                                            role,
                                            providerId,
                                        ) => {
                                            const next: AgentRoleSelectionsByAgent =
                                                {
                                                    ...roleModelsByAgent,
                                                    [normalizedActiveAgentId]: {
                                                        ...(roleModelsByAgent[
                                                            normalizedActiveAgentId
                                                        ] ?? {}),
                                                        [role]: providerId,
                                                    },
                                                };
                                            setRoleModelsByAgent(next);
                                            writeStoredAgentRoleModels(next);
                                        }}
                                        onSelectModel={setDraftModelSelection}
                                        onManageModels={() => {
                                            setActiveView("settings");
                                            setSettingsSection("models");
                                        }}
                                        labels={{
                                            runtimeModelsGroup:
                                                t.home.runtimeModelsGroup,
                                            peonyModelsGroup:
                                                t.home.peonyModelsGroup,
                                            runtimeDefaultModel:
                                                t.home.runtimeDefaultModel,
                                            noCustomModels:
                                                t.home.noCustomModels,
                                            loadingModels: t.home.loadingModels,
                                            reloadModels: t.home.reloadModels,
                                            manageModels: t.home.manageModels,
                                            roleHint: t.home.claudeRoleHint,
                                            roleCustomize:
                                                t.home.claudeRoleCustomize,
                                            roleCollapse:
                                                t.home.claudeRoleCollapse,
                                            roleFollowMain:
                                                t.home.claudeRoleFollowMain,
                                            roleLabels: {
                                                auxiliary:
                                                    t.home.claudeRoleAuxiliary,
                                                subagent:
                                                    t.home.claudeRoleSubagent,
                                            },
                                        }}
                                    />
                                )}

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
                                <ReasoningEffortPopover
                                    isOpen={openPopover === "reasoning"}
                                    onOpenChange={(open) =>
                                        setOpenPopover(open ? "reasoning" : null)
                                    }
                                    stops={reasoningStops}
                                    effectiveEffort={effectiveReasoningEffort}
                                    onSelectEffort={setDraftReasoningEffort}
                                    label={t.home.reasoningLabel}
                                    title={t.home.reasoningTitle}
                                    hints={t.home.reasoningHints}
                                />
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
