import { describe, expect, it } from "vitest";
import type { SkillDescriptor } from "../shared/network/host-client";
import {
    buildSlashCommands,
    composePromptWithSkills,
    filterSlashCommands,
    parseDirectSlashCommand,
    parseEffortArgument,
    parseModeArgument,
    parseSlashTrigger,
    removeSlashTrigger,
} from "./slash-commands";

const sampleLabels = {
    newDesc: "New conversation",
    clearDesc: "Clear draft",
    folderDesc: "Switch folder",
    agentDesc: "Switch agent",
    modelDesc: "Switch model",
    modeDesc: "Switch mode",
    effortDesc: "Adjust thinking effort",
    stopDesc: "Stop current run",
};

const sampleSkills: SkillDescriptor[] = [
    {
        id: "code-review",
        name: "code-review",
        description: "Review git diff against standards",
        sourcePath: "/skills/code-review/SKILL.md",
        enabled: true,
    },
    {
        id: "disabled-skill",
        name: "disabled-skill",
        description: "Should not appear",
        sourcePath: "/skills/disabled/SKILL.md",
        enabled: false,
    },
];

describe("slash-commands", () => {
    it("detects slash trigger at start or after whitespace and closes after space", () => {
        expect(parseSlashTrigger("/", 1)).toEqual({
            query: "",
            startIndex: 0,
            endIndex: 1,
        });
        expect(parseSlashTrigger("/mod", 4)).toEqual({
            query: "mod",
            startIndex: 0,
            endIndex: 4,
        });
        expect(parseSlashTrigger("hello /code", 11)).toEqual({
            query: "code",
            startIndex: 6,
            endIndex: 11,
        });
        expect(parseSlashTrigger("/mode auto", 10)).toBeNull();
        expect(parseSlashTrigger("https://example.com", 19)).toBeNull();
    });

    it("removes slash trigger cleanly while preserving surrounding text", () => {
        const trigger = parseSlashTrigger("please /code", 12)!;
        expect(removeSlashTrigger("please /code", trigger)).toBe("please ");
        expect(removeSlashTrigger("/new", parseSlashTrigger("/new", 4)!)).toBe("");
    });

    it("filters built-in commands and enabled skills with prefix priority", () => {
        const commands = buildSlashCommands({
            skills: sampleSkills,
            isExecuting: false,
            canChooseFolder: true,
            hasReasoningStops: true,
            labels: sampleLabels,
        });

        expect(commands.some((c) => c.name === "stop")).toBe(false);
        expect(commands.some((c) => c.name === "disabled-skill")).toBe(false);
        expect(commands.some((c) => c.name === "code-review")).toBe(true);

        const filtered = filterSlashCommands(commands, "code");
        expect(filtered.map((c) => c.name)).toEqual(["code-review"]);

        const chineseAlias = filterSlashCommands(commands, "模型");
        expect(chineseAlias[0]?.name).toBe("model");
    });

    it("parses direct slash commands and mode/effort arguments", () => {
        expect(parseDirectSlashCommand("/mode auto")).toEqual({
            commandName: "mode",
            args: "auto",
        });
        expect(parseDirectSlashCommand("/compact")).toEqual({
            commandName: "compact",
            args: "",
        });
        expect(parseDirectSlashCommand("hello /mode auto")).toBeNull();
        expect(parseModeArgument("plan")).toBe("PlanOnly");
        expect(parseModeArgument("auto")).toBe("AutoHandle");
        expect(parseModeArgument("invalid")).toBeNull();
        expect(parseEffortArgument("max")).toEqual({
            matched: true,
            value: "ExtraHigh",
        });
        expect(parseEffortArgument("default")).toEqual({
            matched: true,
            value: null,
        });
        expect(parseEffortArgument("unknown")).toEqual({ matched: false });
    });

    it("composes prompt with attached skill chips", () => {
        const result = composePromptWithSkills("Check this PR", [sampleSkills[0]]);
        expect(result).toContain("code-review");
        expect(result).toContain("/skills/code-review/SKILL.md");
        expect(result).toContain("Check this PR");
        expect(composePromptWithSkills("Plain prompt", [])).toBe("Plain prompt");
    });
});
