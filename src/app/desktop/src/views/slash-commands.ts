import type {
    ExecutionMode,
    ReasoningEffort,
    SkillDescriptor,
} from "../shared/network/host-client";

export type SlashCommandGroup = "builtin" | "skill";

export type BuiltinSlashCommandId =
    | "new"
    | "clear"
    | "folder"
    | "agent"
    | "model"
    | "mode"
    | "effort"
    | "stop";

export interface SlashCommandItem {
    id: string;
    name: string;
    aliases: ReadonlyArray<string>;
    group: SlashCommandGroup;
    description: string;
    usage?: string;
    builtinId?: BuiltinSlashCommandId;
    skill?: SkillDescriptor;
}

export interface SlashTriggerMatch {
    query: string;
    startIndex: number;
    endIndex: number;
}

export interface SlashCommandLabels {
    newDesc: string;
    clearDesc: string;
    folderDesc: string;
    agentDesc: string;
    modelDesc: string;
    modeDesc: string;
    effortDesc: string;
    stopDesc: string;
}

/**
 * 解析输入框在当前光标位置是否处于 `/` 命令补全触发态。
 * 仅当 `/` 位于文本开头或空白字符之后，且 `/` 到光标之间不含空白时触发。
 */
export const parseSlashTrigger = (
    text: string,
    cursorPos: number,
): SlashTriggerMatch | null => {
    const safeCursor = Math.max(0, Math.min(cursorPos, text.length));
    const beforeCursor = text.slice(0, safeCursor);
    const match = /(^|\s)\/([^\s/]*)$/.exec(beforeCursor);
    if (!match) {
        return null;
    }

    const slashOffset = match.index + match[1].length;
    return {
        query: match[2],
        startIndex: slashOffset,
        endIndex: safeCursor,
    };
};

/**
 * 从文本中移除已触发的 `/query` 片段，并清理多余前导空格。
 */
export const removeSlashTrigger = (
    text: string,
    trigger: SlashTriggerMatch,
): string => {
    const before = text.slice(0, trigger.startIndex);
    const after = text.slice(trigger.endIndex);
    if (!before.trim() && !after.trim()) {
        return "";
    }
    return `${before}${after.replace(/^\s+/, "")}`.replace(/\s{2,}/g, " ").trimStart();
};

export const buildSlashCommands = (options: {
    skills: ReadonlyArray<SkillDescriptor>;
    isExecuting: boolean;
    canChooseFolder: boolean;
    hasReasoningStops: boolean;
    labels: SlashCommandLabels;
}): SlashCommandItem[] => {
    const builtins: SlashCommandItem[] = [
        {
            id: "builtin:new",
            builtinId: "new",
            name: "new",
            aliases: ["新建", "reset"],
            group: "builtin",
            description: options.labels.newDesc,
        },
        {
            id: "builtin:clear",
            builtinId: "clear",
            name: "clear",
            aliases: ["清空"],
            group: "builtin",
            description: options.labels.clearDesc,
        },
    ];

    if (options.canChooseFolder) {
        builtins.push({
            id: "builtin:folder",
            builtinId: "folder",
            name: "folder",
            aliases: ["workspace", "目录", "文件夹"],
            group: "builtin",
            description: options.labels.folderDesc,
        });
    }

    builtins.push(
        {
            id: "builtin:agent",
            builtinId: "agent",
            name: "agent",
            aliases: ["智能体"],
            group: "builtin",
            description: options.labels.agentDesc,
        },
        {
            id: "builtin:model",
            builtinId: "model",
            name: "model",
            aliases: ["模型"],
            group: "builtin",
            description: options.labels.modelDesc,
        },
        {
            id: "builtin:mode",
            builtinId: "mode",
            name: "mode",
            aliases: ["模式"],
            group: "builtin",
            description: options.labels.modeDesc,
            usage: "plan | ask | auto",
        },
    );

    if (options.hasReasoningStops) {
        builtins.push({
            id: "builtin:effort",
            builtinId: "effort",
            name: "effort",
            aliases: ["thinking", "reasoning", "思考"],
            group: "builtin",
            description: options.labels.effortDesc,
            usage: "low | medium | high | max",
        });
    }

    if (options.isExecuting) {
        builtins.push({
            id: "builtin:stop",
            builtinId: "stop",
            name: "stop",
            aliases: ["cancel", "停止"],
            group: "builtin",
            description: options.labels.stopDesc,
        });
    }

    const skillCommands: SlashCommandItem[] = options.skills
        .filter((skill) => skill.enabled && skill.name.trim().length > 0)
        .map((skill) => ({
            id: `skill:${skill.id}`,
            name: skill.name.trim(),
            aliases: [skill.id],
            group: "skill" as const,
            description: skill.description.trim() || skill.sourcePath,
            skill,
        }));

    return [...builtins, ...skillCommands];
};

const scoreSlashCommand = (
    item: SlashCommandItem,
    normalizedQuery: string,
): number => {
    if (!normalizedQuery) {
        return item.group === "builtin" ? 100 : 50;
    }

    const name = item.name.toLowerCase();
    if (name === normalizedQuery) return 1000;
    if (name.startsWith(normalizedQuery)) return 800;
    if (item.aliases.some((alias) => alias.toLowerCase() === normalizedQuery)) {
        return 750;
    }
    if (
        item.aliases.some((alias) =>
            alias.toLowerCase().startsWith(normalizedQuery),
        )
    ) {
        return 600;
    }
    if (name.includes(normalizedQuery)) return 400;
    if (item.description.toLowerCase().includes(normalizedQuery)) return 200;
    return 0;
};

export const filterSlashCommands = (
    commands: ReadonlyArray<SlashCommandItem>,
    query: string,
): SlashCommandItem[] => {
    const normalized = query.trim().toLowerCase();
    return commands
        .map((item, index) => ({
            item,
            index,
            score: scoreSlashCommand(item, normalized),
        }))
        .filter((entry) => entry.score > 0)
        .sort((a, b) => b.score - a.score || a.index - b.index)
        .map((entry) => entry.item);
};

export interface ParsedDirectSlashCommand {
    commandName: string;
    args: string;
}

/**
 * 解析整条输入是否为直接提交的 `/command [args]` 形式（单行且以 `/` 开头）。
 */
export const parseDirectSlashCommand = (
    input: string,
): ParsedDirectSlashCommand | null => {
    const trimmed = input.trim();
    if (!trimmed.startsWith("/") || trimmed.includes("\n")) {
        return null;
    }
    const match = /^\/([^\s/]+)(?:\s+(.*))?$/.exec(trimmed);
    if (!match) {
        return null;
    }
    return {
        commandName: match[1].toLowerCase(),
        args: (match[2] ?? "").trim(),
    };
};

const MODE_ARG_MAP: Readonly<Record<string, ExecutionMode>> = {
    plan: "PlanOnly",
    planonly: "PlanOnly",
    ask: "AskBeforeEdit",
    askbeforeedit: "AskBeforeEdit",
    auto: "AutoHandle",
    autohandle: "AutoHandle",
};

export const parseModeArgument = (raw: string): ExecutionMode | null => {
    const key = raw.trim().toLowerCase();
    return MODE_ARG_MAP[key] ?? null;
};

const EFFORT_ARG_MAP: Readonly<Record<string, ReasoningEffort | null>> = {
    default: null,
    auto: null,
    none: "None",
    off: "None",
    low: "Low",
    medium: "Medium",
    med: "Medium",
    high: "High",
    xhigh: "ExtraHigh",
    extrahigh: "ExtraHigh",
    max: "ExtraHigh",
};

export const parseEffortArgument = (
    raw: string,
): { matched: true; value: ReasoningEffort | null } | { matched: false } => {
    const key = raw.trim().toLowerCase();
    if (key in EFFORT_ARG_MAP) {
        return { matched: true, value: EFFORT_ARG_MAP[key] };
    }
    return { matched: false };
};

/**
 * 当用户通过 `/skill` 挂载了技能芯片时，在最终发给智能体的提示词前附上清晰的技能指引。
 * 同时兼容内置 Peony Agent 与 Codex / Claude Code / GitHub Copilot / Pi Agent。
 */
export const composePromptWithSkills = (
    promptText: string,
    selectedSkills: ReadonlyArray<SkillDescriptor>,
): string => {
    const trimmed = promptText.trim();
    if (selectedSkills.length === 0) {
        return trimmed;
    }

    const skillLines = selectedSkills.map(
        (skill) => `- ${skill.name} (${skill.sourcePath})`,
    );
    const header =
        selectedSkills.length === 1
            ? `Use the following local skill for this request:\n${skillLines[0]}`
            : `Use the following local skills for this request:\n${skillLines.join("\n")}`;

    return trimmed ? `${header}\n\n${trimmed}` : header;
};
