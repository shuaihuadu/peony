import { useEffect, useMemo, useRef, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { CalendarClock, FileText, MessageSquare, Search, X } from "lucide-react";
import {
    hostClient,
    type WorkspaceSearchHit,
    type WorkspaceSearchScope,
} from "../shared/network/host-client";
import { useAppStore } from "../stores/app-store";

const searchCopy = {
    "zh-CN": {
        placeholder: "搜索聊天会话、产物文件或定时任务…",
        scopeAll: "全部",
        scopeTasks: "聊天会话",
        scopeArtifacts: "产物",
        scopeSchedules: "定时任务",
        groupTasks: "聊天会话",
        groupArtifacts: "产物",
        groupSchedules: "定时任务",
        empty: "没有找到匹配的结果",
        loading: "搜索中…",
        hint: "↑↓ 切换 · Enter 打开 · Esc 关闭",
        close: "关闭搜索",
        active: "运行中",
        paused: "已暂停",
    },
    "en-US": {
        placeholder: "Search conversations, artifacts, or schedules…",
        scopeAll: "All",
        scopeTasks: "Conversations",
        scopeArtifacts: "Artifacts",
        scopeSchedules: "Schedules",
        groupTasks: "Conversations",
        groupArtifacts: "Artifacts",
        groupSchedules: "Schedules",
        empty: "No matching results found",
        loading: "Searching…",
        hint: "↑↓ Navigate · Enter Open · Esc Close",
        close: "Close search",
        active: "Active",
        paused: "Paused",
    },
} as const;

interface GlobalSearchModalProps {
    open: boolean;
    onClose: () => void;
}

export function GlobalSearchModal({ open, onClose }: GlobalSearchModalProps) {
    const locale = useAppStore((s) => s.locale);
    const setActiveView = useAppStore((s) => s.setActiveView);
    const setSelectedTaskId = useAppStore((s) => s.setSelectedTaskId);
    const setDrawerOpen = useAppStore((s) => s.setDrawerOpen);
    const setDrawerTab = useAppStore((s) => s.setDrawerTab);
    const setSchedulesSection = useAppStore((s) => s.setSchedulesSection);

    const text = searchCopy[locale];
    const [query, setQuery] = useState("");
    const [debouncedQuery, setDebouncedQuery] = useState("");
    const [scope, setScope] = useState<WorkspaceSearchScope>("all");
    const [activeIndex, setActiveIndex] = useState(0);
    const inputRef = useRef<HTMLInputElement | null>(null);

    useEffect(() => {
        if (!open) return;
        const timer = setTimeout(() => inputRef.current?.focus(), 0);
        return () => clearTimeout(timer);
    }, [open]);

    useEffect(() => {
        const timer = setTimeout(() => setDebouncedQuery(query.trim()), 150);
        return () => clearTimeout(timer);
    }, [query]);

    const searchQuery = useQuery({
        queryKey: ["workspace-search", debouncedQuery, scope],
        queryFn: () => hostClient.searchWorkspace(debouncedQuery, scope, 8),
        enabled: open,
        staleTime: 5_000,
    });

    const groups = useMemo(() => {
        const data = searchQuery.data;
        if (!data) return [];
        const list: Array<{ key: string; label: string; items: WorkspaceSearchHit[] }> = [];
        if (data.tasks.length > 0) {
            list.push({ key: "tasks", label: text.groupTasks, items: data.tasks });
        }
        if (data.artifacts.length > 0) {
            list.push({ key: "artifacts", label: text.groupArtifacts, items: data.artifacts });
        }
        if (data.schedules.length > 0) {
            list.push({ key: "schedules", label: text.groupSchedules, items: data.schedules });
        }
        return list;
    }, [searchQuery.data, text.groupArtifacts, text.groupSchedules, text.groupTasks]);

    const flatItems = useMemo(
        () => groups.flatMap((g) => g.items),
        [groups],
    );

    const safeIndex =
        flatItems.length === 0 ? 0 : Math.min(activeIndex, flatItems.length - 1);

    const handleSelect = (hit: WorkspaceSearchHit) => {
        if (hit.category === "task" && hit.taskId) {
            setSelectedTaskId(hit.taskId);
            setActiveView("home");
        } else if (hit.category === "artifact" && hit.taskId) {
            setSelectedTaskId(hit.taskId);
            setDrawerTab("artifacts");
            setDrawerOpen(true);
            setActiveView("home");
        } else if (hit.category === "schedule") {
            setSchedulesSection("all");
            setActiveView("schedules");
        }
        onClose();
    };

    if (!open) return null;

    const scopes: Array<{ id: WorkspaceSearchScope; label: string }> = [
        { id: "all", label: text.scopeAll },
        { id: "tasks", label: text.scopeTasks },
        { id: "artifacts", label: text.scopeArtifacts },
        { id: "schedules", label: text.scopeSchedules },
    ];

    const renderIcon = (category: WorkspaceSearchHit["category"]) => {
        if (category === "artifact") return <FileText size={15} aria-hidden="true" />;
        if (category === "schedule") return <CalendarClock size={15} aria-hidden="true" />;
        return <MessageSquare size={15} aria-hidden="true" />;
    };

    let runningIdx = 0;

    return (
        <div
            className="global-search-backdrop"
            role="presentation"
            onMouseDown={(e) => {
                if (e.target === e.currentTarget) onClose();
            }}
        >
            <div
                className="global-search-dialog"
                role="dialog"
                aria-modal="true"
                aria-label={text.placeholder}
                onKeyDown={(e) => {
                    if (e.key === "Escape") {
                        e.preventDefault();
                        onClose();
                    } else if (e.key === "ArrowDown") {
                        e.preventDefault();
                        if (flatItems.length > 0) {
                            setActiveIndex((safeIndex + 1) % flatItems.length);
                        }
                    } else if (e.key === "ArrowUp") {
                        e.preventDefault();
                        if (flatItems.length > 0) {
                            setActiveIndex(
                                (safeIndex - 1 + flatItems.length) % flatItems.length,
                            );
                        }
                    } else if (e.key === "Enter" && flatItems[safeIndex]) {
                        e.preventDefault();
                        handleSelect(flatItems[safeIndex]);
                    }
                }}
            >
                <div className="global-search-input-row">
                    <Search size={16} className="global-search-icon" aria-hidden="true" />
                    <input
                        ref={inputRef}
                        type="text"
                        className="global-search-input"
                        value={query}
                        placeholder={text.placeholder}
                        onChange={(e) => {
                            setQuery(e.target.value);
                            setActiveIndex(0);
                        }}
                    />
                    {query && (
                        <button
                            type="button"
                            className="icon-btn"
                            aria-label={text.close}
                            onClick={() => {
                                setQuery("");
                                setActiveIndex(0);
                                inputRef.current?.focus();
                            }}
                        >
                            <X size={14} aria-hidden="true" />
                        </button>
                    )}
                </div>

                <div className="global-search-scopes" role="tablist">
                    {scopes.map((item) => (
                        <button
                            key={item.id}
                            type="button"
                            role="tab"
                            aria-selected={scope === item.id}
                            className={`global-search-scope-tab ${scope === item.id ? "active" : ""}`}
                            onClick={() => {
                                setScope(item.id);
                                setActiveIndex(0);
                            }}
                        >
                            {item.label}
                        </button>
                    ))}
                </div>

                <div className="global-search-results">
                    {searchQuery.isPending ? (
                        <div className="global-search-empty">{text.loading}</div>
                    ) : groups.length === 0 ? (
                        <div className="global-search-empty">{text.empty}</div>
                    ) : (
                        groups.map((group) => (
                            <div key={group.key} className="global-search-group">
                                <div className="global-search-group-label">
                                    {group.label}
                                </div>
                                {group.items.map((hit) => {
                                    const itemIndex = runningIdx++;
                                    const isActive = itemIndex === safeIndex;
                                    const badgeText =
                                        hit.category === "schedule"
                                            ? hit.status === "active"
                                                ? text.active
                                                : text.paused
                                            : hit.agentId ?? hit.status ?? "";
                                    return (
                                        <button
                                            key={`${hit.category}-${hit.id}`}
                                            type="button"
                                            className={`global-search-item ${isActive ? "active" : ""}`}
                                            onMouseEnter={() => setActiveIndex(itemIndex)}
                                            onClick={() => handleSelect(hit)}
                                        >
                                            <span className="global-search-item-icon">
                                                {renderIcon(hit.category)}
                                            </span>
                                            <span className="global-search-item-body">
                                                <span className="global-search-item-title">
                                                    {hit.title}
                                                </span>
                                                {hit.subtitle && (
                                                    <span className="global-search-item-sub">
                                                        {hit.subtitle}
                                                    </span>
                                                )}
                                            </span>
                                            {badgeText && (
                                                <span className="global-search-item-badge">
                                                    {badgeText}
                                                </span>
                                            )}
                                        </button>
                                    );
                                })}
                            </div>
                        ))
                    )}
                </div>

                <div className="global-search-footer">
                    <span>{text.hint}</span>
                </div>
            </div>
        </div>
    );
}
