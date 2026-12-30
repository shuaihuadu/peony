import { useState } from "react";
import type {
    AgentModelRole,
    AgentRoleModels,
    AgentRuntimeModelInfo,
    ModelProviderConfig,
} from "../shared/network/host-client";

const agentRoleModelsStorageKey = "peony.agentRoleModels.v1";

export type AgentRoleSelections = Partial<Record<AgentModelRole, string | null>>;
export type AgentRoleSelectionsByAgent = Record<string, AgentRoleSelections>;

export type DraftModelSelection =
    | { kind: "runtime"; modelId: string | null }
    | { kind: "peony"; providerId: string }
    | null;

export type EffectiveModelChoice =
    | { kind: "runtime"; modelId: string | null }
    | { kind: "peony"; provider: ModelProviderConfig }
    | null;

export const readStoredAgentRoleModels = (): AgentRoleSelectionsByAgent => {
    if (typeof window === "undefined") {
        return {};
    }
    try {
        const raw = window.localStorage.getItem(agentRoleModelsStorageKey);
        if (!raw) return {};
        const parsed = JSON.parse(raw) as Record<string, unknown>;
        if (!parsed || typeof parsed !== "object") return {};
        const result: AgentRoleSelectionsByAgent = {};
        for (const [agentId, entry] of Object.entries(parsed)) {
            if (!entry || typeof entry !== "object") continue;
            const roleMap: AgentRoleSelections = {};
            for (const [role, value] of Object.entries(entry as Record<string, unknown>)) {
                if (typeof value === "string" && value.trim()) {
                    roleMap[role as AgentModelRole] = value.trim();
                }
            }
            if (Object.keys(roleMap).length > 0) {
                result[agentId] = roleMap;
            }
        }
        return result;
    } catch {
        return {};
    }
};

export const writeStoredAgentRoleModels = (next: AgentRoleSelectionsByAgent) => {
    if (typeof window === "undefined") return;
    try {
        window.localStorage.setItem(agentRoleModelsStorageKey, JSON.stringify(next));
    } catch {
        // Ignore storage quota or private-mode errors.
    }
};

export const resolveAgentRoleModelsPayload = (
    supportedRoles: ReadonlyArray<AgentModelRole>,
    selections: AgentRoleSelections | undefined,
    enabledProviders: ReadonlyArray<ModelProviderConfig>,
): AgentRoleModels | undefined => {
    if (supportedRoles.length === 0 || !selections) {
        return undefined;
    }
    const resolved: AgentRoleModels = {};
    for (const role of supportedRoles) {
        const providerId = selections[role];
        if (!providerId) continue;
        const provider = enabledProviders.find((p) => p.id === providerId);
        if (provider) {
            resolved[role] = {
                providerId: provider.id,
                modelId: provider.defaultModel,
            };
        }
    }
    return Object.keys(resolved).length > 0 ? resolved : undefined;
};

interface ModelSelectorLabels {
    runtimeModelsGroup: string;
    peonyModelsGroup: string;
    runtimeDefaultModel: string;
    noCustomModels: string;
    manageModels: string;
    roleHint: string;
    roleCustomize: string;
    roleCollapse: string;
    roleFollowMain: string;
    roleLabels: Record<AgentModelRole, string>;
}

interface ModelSelectorPopoverProps {
    isOpen: boolean;
    onOpenChange: (open: boolean) => void;
    activeAgentName?: string;
    allowsRuntimeModels: boolean;
    allowsPeonyModels: boolean;
    runtimeModels: ReadonlyArray<AgentRuntimeModelInfo>;
    enabledModelProviders: ReadonlyArray<ModelProviderConfig>;
    effectiveModelChoice: EffectiveModelChoice;
    activeModelButtonLabel: string;
    supportedModelRoles: ReadonlyArray<AgentModelRole>;
    roleSelections: AgentRoleSelections | undefined;
    onRoleSelectionChange: (role: AgentModelRole, providerId: string | null) => void;
    onSelectModel: (selection: DraftModelSelection) => void;
    onManageModels: () => void;
    labels: ModelSelectorLabels;
}

export function ModelSelectorPopover({
    isOpen,
    onOpenChange,
    activeAgentName,
    allowsRuntimeModels,
    allowsPeonyModels,
    runtimeModels,
    enabledModelProviders,
    effectiveModelChoice,
    activeModelButtonLabel,
    supportedModelRoles,
    roleSelections,
    onRoleSelectionChange,
    onSelectModel,
    onManageModels,
    labels,
}: ModelSelectorPopoverProps) {
    const [popoverTab, setPopoverTab] = useState<"runtime" | "peony">("runtime");
    const [roleEditorOpen, setRoleEditorOpen] = useState(false);

    const hasBothTabs = allowsRuntimeModels && allowsPeonyModels;
    const activeTab: "runtime" | "peony" = hasBothTabs
        ? popoverTab
        : allowsRuntimeModels
          ? "runtime"
          : "peony";

    const resolvedRoleEntries = supportedModelRoles
        .map((role) => {
            const providerId = roleSelections?.[role] ?? null;
            const provider = providerId
                ? enabledModelProviders.find((p) => p.id === providerId) ?? null
                : null;
            return { role, provider };
        });

    const activeRoleOverrides = resolvedRoleEntries.filter(
        (entry): entry is { role: AgentModelRole; provider: ModelProviderConfig } =>
            entry.provider !== null,
    );

    const activeBadgeCount =
        effectiveModelChoice?.kind === "peony" ? activeRoleOverrides.length : 0;

    const roleSummaryText =
        activeRoleOverrides.length > 0
            ? activeRoleOverrides
                  .map(
                      ({ role, provider }) =>
                          `${labels.roleLabels[role]}: ${provider.defaultModel}`,
                  )
                  .join(" · ")
            : labels.roleHint;

    return (
        <div className="popover-anchor" onClick={(e) => e.stopPropagation()}>
            <button
                className="pill-btn"
                type="button"
                onClick={() => {
                    if (isOpen) {
                        onOpenChange(false);
                        return;
                    }
                    setPopoverTab(
                        effectiveModelChoice?.kind === "peony"
                            ? "peony"
                            : "runtime",
                    );
                    onOpenChange(true);
                }}
            >
                <span>{activeModelButtonLabel}</span>
                {activeBadgeCount > 0 && (
                    <span className="pill-role-badge">+{activeBadgeCount}</span>
                )}
            </button>
            {isOpen && (
                <div className="popover model-popover">
                    {hasBothTabs && (
                        <div className="model-popover-tabs" role="tablist">
                            <button
                                type="button"
                                role="tab"
                                aria-selected={activeTab === "runtime"}
                                className={`model-popover-tab ${activeTab === "runtime" ? "active" : ""}`}
                                onClick={() => setPopoverTab("runtime")}
                            >
                                {activeAgentName ?? labels.runtimeModelsGroup}
                            </button>
                            <button
                                type="button"
                                role="tab"
                                aria-selected={activeTab === "peony"}
                                className={`model-popover-tab ${activeTab === "peony" ? "active" : ""}`}
                                onClick={() => setPopoverTab("peony")}
                            >
                                {labels.peonyModelsGroup}
                            </button>
                        </div>
                    )}

                    <div className="model-popover-list">
                        {activeTab === "runtime" ? (
                            runtimeModels.length > 0 ? (
                                runtimeModels.map((model) => (
                                    <button
                                        key={`runtime:${model.id}`}
                                        className={`popover-item ${effectiveModelChoice?.kind === "runtime" && effectiveModelChoice.modelId === model.id ? "selected" : ""}`}
                                        type="button"
                                        onClick={() => {
                                            onSelectModel({
                                                kind: "runtime",
                                                modelId: model.id,
                                            });
                                            onOpenChange(false);
                                        }}
                                    >
                                        <span className="popover-item-title">
                                            {model.displayName || model.id}
                                        </span>
                                        {model.description && (
                                            <span className="popover-item-desc">
                                                {model.description}
                                            </span>
                                        )}
                                    </button>
                                ))
                            ) : (
                                <button
                                    className={`popover-item ${effectiveModelChoice?.kind === "runtime" && effectiveModelChoice.modelId === null ? "selected" : ""}`}
                                    type="button"
                                    onClick={() => {
                                        onSelectModel({
                                            kind: "runtime",
                                            modelId: null,
                                        });
                                        onOpenChange(false);
                                    }}
                                >
                                    <span className="popover-item-title">
                                        {labels.runtimeDefaultModel}
                                    </span>
                                </button>
                            )
                        ) : enabledModelProviders.length > 0 ? (
                            enabledModelProviders.map((provider) => (
                                <button
                                    key={provider.id}
                                    className={`popover-item ${effectiveModelChoice?.kind === "peony" && effectiveModelChoice.provider.id === provider.id ? "selected" : ""}`}
                                    type="button"
                                    onClick={() => {
                                        onSelectModel({
                                            kind: "peony",
                                            providerId: provider.id,
                                        });
                                        onOpenChange(false);
                                    }}
                                >
                                    <span className="popover-item-title">
                                        {provider.defaultModel}
                                    </span>
                                    <span className="popover-item-desc">
                                        {provider.name}
                                    </span>
                                </button>
                            ))
                        ) : (
                            <div className="model-popover-empty">
                                {labels.noCustomModels}
                            </div>
                        )}
                    </div>

                    {allowsPeonyModels && activeTab === "peony" && (
                        <>
                            {supportedModelRoles.length > 0 &&
                                enabledModelProviders.length > 0 && (
                                    <>
                                        <div className="popover-divider" />
                                        <div className="model-popover-roles">
                                            <div className="model-popover-roles-head">
                                                <span className="model-popover-roles-hint">
                                                    {roleSummaryText}
                                                </span>
                                                <button
                                                    type="button"
                                                    className="model-popover-roles-toggle"
                                                    onClick={() =>
                                                        setRoleEditorOpen(
                                                            (prev) => !prev,
                                                        )
                                                    }
                                                >
                                                    {roleEditorOpen
                                                        ? labels.roleCollapse
                                                        : labels.roleCustomize}
                                                </button>
                                            </div>
                                            {roleEditorOpen && (
                                                <div className="model-popover-roles-grid">
                                                    {resolvedRoleEntries.map(
                                                        ({ role, provider }) => (
                                                            <label
                                                                key={role}
                                                                className="model-popover-role-row"
                                                            >
                                                                <span className="model-popover-role-label">
                                                                    {
                                                                        labels
                                                                            .roleLabels[
                                                                            role
                                                                        ]
                                                                    }
                                                                </span>
                                                                <select
                                                                    className="model-popover-role-select"
                                                                    value={
                                                                        provider?.id ??
                                                                        ""
                                                                    }
                                                                    onChange={(
                                                                        e,
                                                                    ) =>
                                                                        onRoleSelectionChange(
                                                                            role,
                                                                            e
                                                                                .target
                                                                                .value ||
                                                                                null,
                                                                        )
                                                                    }
                                                                >
                                                                    <option value="">
                                                                        {
                                                                            labels.roleFollowMain
                                                                        }
                                                                    </option>
                                                                    {enabledModelProviders.map(
                                                                        (
                                                                            option,
                                                                        ) => (
                                                                            <option
                                                                                key={
                                                                                    option.id
                                                                                }
                                                                                value={
                                                                                    option.id
                                                                                }
                                                                            >
                                                                                {
                                                                                    option.defaultModel
                                                                                }{" "}
                                                                                (
                                                                                {
                                                                                    option.name
                                                                                }
                                                                                )
                                                                            </option>
                                                                        ),
                                                                    )}
                                                                </select>
                                                            </label>
                                                        ),
                                                    )}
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
                                    onOpenChange(false);
                                    onManageModels();
                                }}
                            >
                                <span className="popover-item-title">
                                    {labels.manageModels}
                                </span>
                            </button>
                        </>
                    )}
                </div>
            )}
        </div>
    );
}
