import type {
    AgentModelRole,
    AgentRoleModels,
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
            for (const [role, value] of Object.entries(
                entry as Record<string, unknown>,
            )) {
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
        window.localStorage.setItem(
            agentRoleModelsStorageKey,
            JSON.stringify(next),
        );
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
