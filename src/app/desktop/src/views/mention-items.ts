export type MentionGroup = "file" | "agent";

export interface MentionAgentOption {
    id: string;
    name: string;
    desc: string;
    available: boolean;
    color: string;
}

export interface MentionItem {
    id: string;
    group: MentionGroup;
    name: string;
    description: string;
    badge?: string;
    filePath?: string;
    agent?: MentionAgentOption;
}

export interface MentionTriggerMatch {
    query: string;
    startIndex: number;
    endIndex: number;
}

/**
 * 解析输入框光标处是否处于 `@` 提及触发态。
 * 仅当 `@` 位于开头或空白之后触发（避免误触发邮箱地址如 user@example.com）；
 * 允许查询词中包含 `/` 或 `\` 以便按子路径过滤工作区文件。
 */
export const parseMentionTrigger = (
    text: string,
    cursorPos: number,
): MentionTriggerMatch | null => {
    const safeCursor = Math.max(0, Math.min(cursorPos, text.length));
    const beforeCursor = text.slice(0, safeCursor);
    const match = /(^|\s)@([^\s@]*)$/.exec(beforeCursor);
    if (!match) {
        return null;
    }

    const atOffset = match.index + match[1].length;
    return {
        query: match[2],
        startIndex: atOffset,
        endIndex: safeCursor,
    };
};

export const removeMentionTrigger = (
    text: string,
    trigger: MentionTriggerMatch,
): string => {
    const before = text.slice(0, trigger.startIndex);
    const after = text.slice(trigger.endIndex);
    if (!before.trim() && !after.trim()) {
        return "";
    }
    return `${before}${after.replace(/^\s+/, "")}`
        .replace(/\s{2,}/g, " ")
        .trimStart();
};

const getBaseName = (relativePath: string): string => {
    const parts = relativePath.split(/[\\/]/);
    return parts[parts.length - 1] || relativePath;
};

const getParentDir = (relativePath: string): string => {
    const normalized = relativePath.replace(/\\/g, "/");
    const lastSlash = normalized.lastIndexOf("/");
    return lastSlash > 0 ? normalized.slice(0, lastSlash) : "";
};

export const buildMentionItems = (options: {
    files: ReadonlyArray<string>;
    attachedFiles: ReadonlyArray<string>;
    agents: ReadonlyArray<MentionAgentOption>;
    canSwitchAgent: boolean;
    activeAgentId: string;
}): MentionItem[] => {
    const attachedSet = new Set(options.attachedFiles);
    const fileItems: MentionItem[] = options.files
        .filter((filePath) => Boolean(filePath) && !attachedSet.has(filePath))
        .map((filePath) => {
            const baseName = getBaseName(filePath);
            const parent = getParentDir(filePath);
            return {
                id: `file:${filePath}`,
                group: "file" as const,
                name: baseName,
                description: parent || filePath,
                filePath,
            };
        });

    const agentItems: MentionItem[] = options.canSwitchAgent
        ? options.agents
              .filter((agent) => agent.available)
              .map((agent) => ({
                  id: `agent:${agent.id}`,
                  group: "agent" as const,
                  name: agent.name,
                  description: agent.desc,
                  badge:
                      agent.id === options.activeAgentId ? "active" : undefined,
                  agent,
              }))
        : [];

    return [...fileItems, ...agentItems];
};

const scoreMentionItem = (item: MentionItem, query: string): number => {
    if (!query) {
        return item.group === "file" ? 100 : 50;
    }

    const name = item.name.toLowerCase();
    const pathOrId = (item.filePath ?? item.agent?.id ?? "").toLowerCase();
    const desc = item.description.toLowerCase();

    if (name === query || pathOrId === query) return 1000;
    if (name.startsWith(query)) return 850;
    if (pathOrId.startsWith(query)) return 700;
    if (name.includes(query)) return 500;
    if (pathOrId.includes(query)) return 350;
    if (desc.includes(query)) return 200;
    return 0;
};

export const filterMentionItems = (
    items: ReadonlyArray<MentionItem>,
    query: string,
    maxFiles = 25,
): MentionItem[] => {
    const normalized = query.trim().toLowerCase();
    const scored = items
        .map((item, index) => ({
            item,
            index,
            score: scoreMentionItem(item, normalized),
        }))
        .filter((entry) => entry.score > 0)
        .sort((a, b) => b.score - a.score || a.index - b.index);

    const result: MentionItem[] = [];
    let fileCount = 0;
    for (const entry of scored) {
        if (entry.item.group === "file") {
            if (fileCount >= maxFiles) continue;
            fileCount++;
        }
        result.push(entry.item);
    }
    return result;
};
