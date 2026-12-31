import type { RefObject } from "react";
import { ChevronLeft, ChevronRight, Plus, Search, X } from "lucide-react";
import { Loading } from "../components/ui/loading";
import type { UiDictionary } from "../shared/i18n/resources";
import type { FolderInfo, TaskPage, TaskRecord } from "../shared/network/host-client";
import { TaskListRow } from "./task-list-row";

export interface SidebarAgentOption {
    id: string;
    name: string;
    color?: string;
}

export interface TaskSidebarProps {
    text: UiDictionary;
    tasks: ReadonlyArray<TaskRecord>;
    folders: ReadonlyArray<FolderInfo>;
    allAgents: ReadonlyArray<SidebarAgentOption>;
    activeTaskId?: string | null;
    taskPage?: TaskPage;
    taskPageNumber: number;
    taskSearchQuery: string;
    taskAgentFilter: string;
    isPending: boolean;
    isFetching: boolean;
    isPlaceholderData: boolean;
    isError: boolean;
    taskListRef: RefObject<HTMLDivElement | null>;
    onCollapse: () => void;
    onNewTask: () => void;
    onSearchChange: (query: string) => void;
    onAgentFilterChange: (agentId: string) => void;
    onSelectTask: (task: TaskRecord) => void;
    onTaskUpdated: (task: TaskRecord, action: "rename" | "pin" | "unpin" | "delete") => Promise<void>;
    onPageChange: (page: number) => void;
}

export function TaskSidebar({
    text: t,
    tasks,
    folders,
    allAgents,
    activeTaskId,
    taskPage,
    taskPageNumber,
    taskSearchQuery,
    taskAgentFilter,
    isPending,
    isFetching,
    isPlaceholderData,
    isError,
    taskListRef,
    onCollapse,
    onNewTask,
    onSearchChange,
    onAgentFilterChange,
    onSelectTask,
    onTaskUpdated,
    onPageChange,
}: TaskSidebarProps) {
    return (
        <aside className="task-sidebar">
            <div className="sidebar-header">
                <span className="sidebar-title">{t.home.title}</span>
                <button
                    className="icon-btn"
                    type="button"
                    title={t.home.title}
                    onClick={onCollapse}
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
                    onClick={onNewTask}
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
                        onChange={(e) => onSearchChange(e.target.value)}
                    />
                    {taskSearchQuery && (
                        <button
                            type="button"
                            className="sidebar-search-clear"
                            aria-label={t.common.remove}
                            onClick={() => onSearchChange("")}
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
                        onChange={(e) => onAgentFilterChange(e.target.value)}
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

            <div
                className="task-nav"
                ref={taskListRef}
                aria-busy={isPending || (isFetching && isPlaceholderData)}
            >
                {tasks.length === 0 ? (
                    isPending ? (
                        <Loading label={t.home.tasksLoading} size="sm" layout="inline" />
                    ) : (
                        <div className="empty-drawer" role="status">
                            {isError
                                ? t.home.tasksUnavailable
                                : taskSearchQuery.trim() || taskAgentFilter
                                  ? t.home.noMatchingTasks
                                  : t.home.emptyTasks}
                        </div>
                    )
                ) : (
                    <div className="task-group">
                        <div className="task-group-label">{t.home.today}</div>
                        {tasks.map((task) => {
                            const folder = folders.find((f) => f.id === task.folderId);
                            const normalizedTaskAgentId =
                                task.agentId === "peony" ? "peony-agent" : task.agentId;
                            const agent = allAgents.find((a) => a.id === normalizedTaskAgentId);
                            return (
                                <TaskListRow
                                    key={task.id}
                                    task={task}
                                    active={activeTaskId === task.id}
                                    agentId={normalizedTaskAgentId}
                                    agentName={agent?.name ?? task.agentId}
                                    agentColor={agent?.color ?? "var(--accent)"}
                                    folderName={folder?.name ?? ""}
                                    running={["running", "approval", "queued"].includes(task.status)}
                                    text={t}
                                    onSelect={() => onSelectTask(task)}
                                    onUpdated={(action) => onTaskUpdated(task, action)}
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
                        disabled={taskPageNumber === 1 || isPlaceholderData}
                        onClick={() => onPageChange(taskPageNumber - 1)}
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
                        disabled={taskPageNumber >= (taskPage?.totalPages ?? 0) || isPlaceholderData}
                        onClick={() => onPageChange(taskPageNumber + 1)}
                    >
                        <ChevronRight size={16} aria-hidden="true" />
                    </button>
                </nav>
            )}
        </aside>
    );
}
