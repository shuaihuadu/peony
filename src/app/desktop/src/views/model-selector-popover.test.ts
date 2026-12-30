import { describe, expect, it } from "vitest";
import type { ModelProviderConfig } from "../shared/network/host-client";
import { resolveAgentRoleModelsPayload } from "./model-selector-popover";

const providers: ModelProviderConfig[] = [
    {
        id: "prov-main",
        name: "Azure Main",
        apiFormat: "OpenAIResponses",
        endpointType: "Azure",
        authenticationMethod: "DefaultAzureCredential",
        baseUrl: "https://example.services.ai.azure.com/",
        defaultModel: "gpt-6.1-sol",
        enabled: true,
        updatedAt: "2026-12-30T00:00:00Z",
    },
    {
        id: "prov-fast",
        name: "Fast Mini",
        apiFormat: "OpenAIChatCompletions",
        endpointType: "OpenAI",
        authenticationMethod: "ApiKey",
        baseUrl: "https://api.openai.com/v1",
        defaultModel: "gpt-4.1-mini",
        enabled: true,
        updatedAt: "2026-12-30T00:00:00Z",
    },
];

describe("resolveAgentRoleModelsPayload", () => {
    it("returns undefined when agent declares no supported model roles", () => {
        expect(
            resolveAgentRoleModelsPayload(
                [],
                { auxiliary: "prov-fast" },
                providers,
            ),
        ).toBeUndefined();
    });

    it("resolves only supported roles matching enabled providers", () => {
        expect(
            resolveAgentRoleModelsPayload(
                ["auxiliary", "subagent"],
                { auxiliary: "prov-fast", subagent: "prov-removed" },
                providers,
            ),
        ).toEqual({
            auxiliary: {
                providerId: "prov-fast",
                modelId: "gpt-4.1-mini",
            },
        });
    });
});
