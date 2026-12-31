import { describe, expect, it } from "vitest";
import {
    formatConversationMarkdown,
    formatUsageCsv,
    sanitizeFileName,
} from "./export-helpers";

describe("export-helpers", () => {
    it("sanitizes unsafe path characters for filenames", () => {
        expect(sanitizeFileName('  Q4: Budget / Plan? *"2026"  ')).toBe(
            "Q4- Budget - Plan- -2026",
        );
        expect(sanitizeFileName("   ", "fallback")).toBe("fallback");
    });

    it("formats conversation turns into readable Markdown with steps and token stats", () => {
        const md = formatConversationMarkdown({
            title: "季度总结",
            agentName: "GitHub Copilot",
            folderName: "docs",
            locale: "zh-CN",
            turns: [
                {
                    userMessage: "帮我总结本周进展",
                    entries: [
                        { key: "s1", type: "step", title: "读取文件", body: "", detail: "notes.md" },
                        { key: "t1", type: "text", body: "本周完成了 Token 统计功能。" },
                    ],
                    completion: {
                        timestamp: "2026-12-31T08:00:00Z",
                        durationMilliseconds: 2500,
                        modelId: "claude-sonnet-5.5",
                        inputTokenCount: 1000,
                        outputTokenCount: 250,
                        totalTokenCount: 1250,
                    },
                },
            ],
        });

        expect(md).toContain("# 季度总结");
        expect(md).toContain("- 智能体：GitHub Copilot");
        expect(md).toContain("- 工作目录：docs");
        expect(md).toContain("## 用户");
        expect(md).toContain("帮我总结本周进展");
        expect(md).toContain("> - 读取文件 (notes.md)");
        expect(md).toContain("本周完成了 Token 统计功能。");
        expect(md).toContain("模型: claude-sonnet-5.5");
        expect(md).toContain("1,250");
    });

    it("formats usage summary as UTF-8 BOM CSV with proper RFC 4180 escaping", () => {
        const csv = formatUsageCsv(
            {
                days: 30,
                runCount: 2,
                reportedRunCount: 2,
                inputTokens: 1500,
                outputTokens: 300,
                cachedInputTokens: 400,
                totalTokens: 1800,
                byAgent: [
                    {
                        key: "custom-1",
                        runCount: 2,
                        reportedRunCount: 2,
                        inputTokens: 1500,
                        outputTokens: 300,
                        cachedInputTokens: 400,
                        totalTokens: 1800,
                    },
                ],
                byModel: [
                    {
                        key: "gpt-6.1-sol",
                        runCount: 2,
                        reportedRunCount: 2,
                        inputTokens: 1500,
                        outputTokens: 300,
                        cachedInputTokens: 400,
                        totalTokens: 1800,
                    },
                ],
                daily: [{ date: "2026-12-31", runCount: 2, totalTokens: 1800 }],
            },
            new Map([["custom-1", 'Agent, "Pro"']]),
        );

        expect(csv.startsWith("\uFEFFSection,Key,Runs")).toBe(true);
        expect(csv).toContain('Agent,"Agent, ""Pro""",2,2,1500,300,400,1800');
        expect(csv).toContain("Daily,2026-12-31,2,,,,,1800");
        expect(csv).toContain("Model,gpt-6.1-sol,2,2,1500,300,400,1800");
    });
});
