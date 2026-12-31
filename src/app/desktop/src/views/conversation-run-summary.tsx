import type { ReactElement } from "react";
import { resources } from "../shared/i18n/resources";
import type { RunCompletion } from "./task-conversation";

export function ConversationRunSummary({ completion, locale }: { completion: RunCompletion; locale: keyof typeof resources }): ReactElement {
    const labels = resources[locale].home.runSummary;
    const timestamp = new Intl.DateTimeFormat(locale, { dateStyle: "short", timeStyle: "medium" }).format(new Date(completion.timestamp));
    const duration = new Intl.NumberFormat(locale, { style: "unit", unit: "second", unitDisplay: "short", maximumFractionDigits: 2 })
        .format(completion.durationMilliseconds / 1000);
    const fmt = new Intl.NumberFormat(locale);
    const tokens = completion.totalTokenCount === undefined ? labels.unavailable : fmt.format(completion.totalTokenCount);
    const tokenDetailParts: string[] = [];
    if (completion.inputTokenCount !== undefined) {
        tokenDetailParts.push(
            locale === "zh-CN"
                ? `输入 ${fmt.format(completion.inputTokenCount)}`
                : `Input ${fmt.format(completion.inputTokenCount)}`,
        );
    }
    if (completion.outputTokenCount !== undefined) {
        tokenDetailParts.push(
            locale === "zh-CN"
                ? `输出 ${fmt.format(completion.outputTokenCount)}`
                : `Output ${fmt.format(completion.outputTokenCount)}`,
        );
    }
    if (completion.cachedInputTokenCount !== undefined && completion.cachedInputTokenCount > 0) {
        tokenDetailParts.push(
            locale === "zh-CN"
                ? `缓存命中 ${fmt.format(completion.cachedInputTokenCount)}`
                : `Cached ${fmt.format(completion.cachedInputTokenCount)}`,
        );
    }
    const tokenTitle = tokenDetailParts.length > 0 ? tokenDetailParts.join(" · ") : undefined;
    return <dl className="run-summary msg-response-footer">
        <div><dt>{labels.completed}</dt><dd><time dateTime={completion.timestamp}>{timestamp}</time></dd></div>
        <div><dt>{labels.duration}</dt><dd>{duration}</dd></div>
        <div><dt>{labels.model}</dt><dd>{completion.modelId ?? labels.unavailable}</dd></div>
        <div title={tokenTitle}><dt>{labels.tokens}</dt><dd>{tokens}</dd></div>
    </dl>;
}
