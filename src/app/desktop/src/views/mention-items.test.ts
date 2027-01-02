import { describe, expect, it } from "vitest";
import {
    buildMentionItems,
    filterMentionItems,
    parseMentionTrigger,
    removeMentionTrigger,
} from "./mention-items";

const sampleAgents = [
    {
        id: "peony-agent",
        name: "Peony",
        desc: "Built-in agent",
        available: true,
        color: "#5a45c6",
    },
    {
        id: "codex",
        name: "Codex",
        desc: "OpenAI Codex CLI",
        available: true,
        color: "#2563eb",
    },
    {
        id: "antigravity",
        name: "Antigravity",
        desc: "Not installed",
        available: false,
        color: "#666",
    },
];

describe("mention-items", () => {
    it("detects @ trigger at start or after whitespace and ignores email addresses", () => {
        expect(parseMentionTrigger("@", 1)).toEqual({
            query: "",
            startIndex: 0,
            endIndex: 1,
        });
        expect(parseMentionTrigger("check @src/views/home", 21)).toEqual({
            query: "src/views/home",
            startIndex: 6,
            endIndex: 21,
        });
        expect(parseMentionTrigger("email user@example.com", 22)).toBeNull();
        expect(parseMentionTrigger("@file done", 10)).toBeNull();
    });

    it("removes @ trigger cleanly while keeping surrounding text", () => {
        const trigger = parseMentionTrigger("summarize @README.md", 20)!;
        expect(removeMentionTrigger("summarize @README.md", trigger)).toBe(
            "summarize ",
        );
    });

    it("filters workspace files and available agents while respecting attached files and switch permission", () => {
        const itemsNewChat = buildMentionItems({
            files: ["README.md", "src/views/home-view.tsx", "already.ts"],
            attachedFiles: ["already.ts"],
            agents: sampleAgents,
            canSwitchAgent: true,
            activeAgentId: "peony-agent",
        });

        expect(itemsNewChat.some((i) => i.filePath === "already.ts")).toBe(
            false,
        );
        expect(itemsNewChat.some((i) => i.agent?.id === "antigravity")).toBe(
            false,
        );
        expect(itemsNewChat.some((i) => i.agent?.id === "codex")).toBe(true);

        const matchedByPath = filterMentionItems(itemsNewChat, "views/home");
        expect(matchedByPath.map((i) => i.filePath)).toEqual([
            "src/views/home-view.tsx",
        ]);

        const matchedAgent = filterMentionItems(itemsNewChat, "codex");
        expect(matchedAgent[0]?.agent?.id).toBe("codex");

        const itemsExistingTask = buildMentionItems({
            files: ["README.md"],
            attachedFiles: [],
            agents: sampleAgents,
            canSwitchAgent: false,
            activeAgentId: "peony-agent",
        });
        expect(itemsExistingTask.some((i) => i.group === "agent")).toBe(false);
    });
});
