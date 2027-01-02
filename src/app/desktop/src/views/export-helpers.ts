import type { AppLocale } from "../shared/i18n/resources";
import type { UsageSummary } from "../shared/network/host-client";
import type { RunCompletion, TimelineEntry } from "./task-conversation";

export interface ExportableTurn {
    userMessage?: string;
    entries: readonly TimelineEntry[];
    completion?: RunCompletion;
}

export function sanitizeFileName(raw: string, fallback = "export"): string {
    const cleaned = raw
        .trim()
        .replace(/[<>:"/\\|?*]+/g, "-")
        .replace(/[\r\n\t]+/g, " ")
        .replace(/\s+/g, " ")
        .replace(/^[.\s-]+|[.\s-]+$/g, "")
        .slice(0, 80);
    return cleaned || fallback;
}

export function formatConversationMarkdown(options: {
    title: string;
    agentName?: string;
    folderName?: string;
    turns: readonly ExportableTurn[];
    locale: AppLocale;
}): string {
    const isZh = options.locale === "zh-CN";
    const lines: string[] = [`# ${options.title || (isZh ? "对话记录" : "Conversation")}`, ""];

    const meta: string[] = [];
    if (options.agentName) {
        meta.push(isZh ? `- 智能体：${options.agentName}` : `- Agent: ${options.agentName}`);
    }
    if (options.folderName) {
        meta.push(isZh ? `- 工作目录：${options.folderName}` : `- Workspace: ${options.folderName}`);
    }
    meta.push(
        isZh
            ? `- 导出时间：${new Date().toISOString()}`
            : `- Exported at: ${new Date().toISOString()}`,
    );
    lines.push(...meta, "", "---", "");

    const fmt = new Intl.NumberFormat(options.locale);

    for (let i = 0; i < options.turns.length; i++) {
        const turn = options.turns[i];
        if (turn.userMessage) {
            lines.push(isZh ? `## 用户` : `## User`, "", turn.userMessage.trim(), "");
        }

        const assistantTexts = turn.entries
            .filter((entry) => entry.type === "text" && entry.body.trim().length > 0)
            .map((entry) => entry.body.trim());

        const stepTitles = turn.entries
            .filter((entry) => entry.type === "step" && (entry.title?.trim() || entry.body.trim()))
            .map((entry) => {
                const label = entry.title?.trim() || entry.body.trim();
                return entry.detail?.trim() ? `${label} (${entry.detail.trim()})` : label;
            });

        const errors = turn.entries
            .filter((entry) => entry.type === "error")
            .map((entry) => `${entry.title ?? "Error"}: ${entry.body}`);

        if (assistantTexts.length > 0 || stepTitles.length > 0 || errors.length > 0) {
            lines.push(isZh ? `## 助手` : `## Assistant`, "");
            if (stepTitles.length > 0) {
                lines.push(isZh ? `> 执行步骤：` : `> Steps:`);
                for (const step of stepTitles) {
                    lines.push(`> - ${step}`);
                }
                lines.push("");
            }
            if (assistantTexts.length > 0) {
                lines.push(assistantTexts.join("\n\n"), "");
            }
            if (errors.length > 0) {
                for (const err of errors) {
                    lines.push(`> **${err}**`, "");
                }
            }
        }

        if (turn.completion) {
            const c = turn.completion;
            const stats: string[] = [];
            if (c.modelId) {
                stats.push(isZh ? `模型: ${c.modelId}` : `Model: ${c.modelId}`);
            }
            stats.push(
                isZh
                    ? `耗时: ${(c.durationMilliseconds / 1000).toFixed(2)}s`
                    : `Duration: ${(c.durationMilliseconds / 1000).toFixed(2)}s`,
            );
            if (c.totalTokenCount !== undefined) {
                let tok = `${fmt.format(c.totalTokenCount)}`;
                if (c.inputTokenCount !== undefined && c.outputTokenCount !== undefined) {
                    tok += isZh
                        ? ` (输入 ${fmt.format(c.inputTokenCount)} / 输出 ${fmt.format(c.outputTokenCount)})`
                        : ` (in ${fmt.format(c.inputTokenCount)} / out ${fmt.format(c.outputTokenCount)})`;
                }
                stats.push(`Tokens: ${tok}`);
            }
            lines.push(`*${stats.join(" · ")}*`, "");
        }

        if (i < options.turns.length - 1) {
            lines.push("---", "");
        }
    }

    return `${lines.join("\n").trimEnd()}\n`;
}

function escapeCsvCell(value: string | number | null | undefined): string {
    const str = value === null || value === undefined ? "" : String(value);
    if (/[",\r\n]/.test(str)) {
        return `"${str.replace(/"/g, '""')}"`;
    }
    return str;
}

export function formatUsageCsv(
    summary: UsageSummary,
    agentNames: ReadonlyMap<string, string>,
    rangeLabel?: string,
): string {
    const rows: string[] = [];
    const pushRow = (cells: Array<string | number | null | undefined>) => {
        rows.push(cells.map(escapeCsvCell).join(","));
    };

    pushRow([
        "Section",
        "Key",
        "Runs",
        "ReportedRuns",
        "InputTokens",
        "OutputTokens",
        "CachedInputTokens",
        "TotalTokens",
    ]);

    pushRow([
        "Summary",
        rangeLabel ?? (summary.days ? `Last ${summary.days} days` : "All time"),
        summary.runCount,
        summary.reportedRunCount,
        summary.inputTokens,
        summary.outputTokens,
        summary.cachedInputTokens,
        summary.totalTokens,
    ]);

    for (const day of summary.daily) {
        pushRow(["Daily", day.date, day.runCount, "", "", "", "", day.totalTokens]);
    }

    for (const agent of summary.byAgent) {
        pushRow([
            "Agent",
            agentNames.get(agent.key) ?? agent.key,
            agent.runCount,
            agent.reportedRunCount,
            agent.inputTokens,
            agent.outputTokens,
            agent.cachedInputTokens,
            agent.totalTokens,
        ]);
    }

    for (const model of summary.byModel) {
        pushRow([
            "Model",
            model.key,
            model.runCount,
            model.reportedRunCount,
            model.inputTokens,
            model.outputTokens,
            model.cachedInputTokens,
            model.totalTokens,
        ]);
    }

    // UTF-8 BOM so Excel opens Chinese agent names without garbling.
    return `\uFEFF${rows.join("\r\n")}\r\n`;
}

export async function saveTextWithFallback(options: {
    defaultFileName: string;
    content: string;
    title?: string;
    mimeType: string;
    filters?: Array<{ name: string; extensions: string[] }>;
}): Promise<boolean> {
    if (window.peonyai?.saveTextFile) {
        const savedPath = await window.peonyai.saveTextFile({
            defaultFileName: options.defaultFileName,
            content: options.content,
            title: options.title,
            filters: options.filters,
        });
        return Boolean(savedPath);
    }

    const blob = new Blob([options.content], { type: options.mimeType });
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = options.defaultFileName;
    document.body.appendChild(link);
    link.click();
    link.remove();
    URL.revokeObjectURL(url);
    return true;
}
