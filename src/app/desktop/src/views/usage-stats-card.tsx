import { useQuery } from "@tanstack/react-query";
import { Download } from "lucide-react";
import { useState } from "react";
import type { AppLocale } from "../shared/i18n/resources";
import {
    hostClient,
    type RegisteredAgentStatus,
} from "../shared/network/host-client";
import { formatUsageCsv, saveTextWithFallback } from "./export-helpers";

const usageCopy = {
    "zh-CN": {
        title: "Token 用量统计",
        desc: "按时间范围汇总所有内置与外部智能体的 Token 消耗（删除历史对话不影响统计）。",
        rangeToday: "今日",
        range7d: "近 7 天",
        range30d: "近 30 天",
        rangeAll: "全部",
        exportCsv: "导出 CSV",
        exportSuccess: "已导出 Token 用量 CSV",
        exportFailed: "导出 CSV 失败",
        dailyTrend: "按日趋势",
        totalTokens: "总 Token",
        inputTokens: "输入 Token",
        outputTokens: "输出 Token",
        runs: "完成轮次",
        cachedHint: (n: string) => `含缓存 ${n}`,
        reportedHint: (reported: number, total: number) =>
            reported === total ? `${total} 轮均已统计` : `${reported}/${total} 轮有数据`,
        byAgent: "按智能体",
        byModel: "按模型",
        empty: "当前时间范围内暂无 Token 用量记录。",
        defaultModel: "默认模型",
        runSuffix: (n: number) => `${n} 轮`,
    },
    "en-US": {
        title: "Token Usage",
        desc: "Aggregated token consumption across built-in and external agents (preserved even if conversations are deleted).",
        rangeToday: "Today",
        range7d: "7 days",
        range30d: "30 days",
        rangeAll: "All time",
        exportCsv: "Export CSV",
        exportSuccess: "Token usage exported to CSV",
        exportFailed: "Failed to export CSV",
        dailyTrend: "Daily trend",
        totalTokens: "Total tokens",
        inputTokens: "Input tokens",
        outputTokens: "Output tokens",
        runs: "Completed runs",
        cachedHint: (n: string) => `${n} cached`,
        reportedHint: (reported: number, total: number) =>
            reported === total ? `All ${total} reported` : `${reported}/${total} reported`,
        byAgent: "By agent",
        byModel: "By model",
        empty: "No token usage recorded for this time range yet.",
        defaultModel: "Default model",
        runSuffix: (n: number) => `${n} runs`,
    },
} as const;

type UsageWindow = 1 | 7 | 30 | null;

interface UsageStatsCardProps {
    locale: AppLocale;
    adapters: ReadonlyArray<RegisteredAgentStatus>;
    showToast?: (message: string) => void;
}

export function UsageStatsCard({ locale, adapters, showToast }: UsageStatsCardProps) {
    const text = usageCopy[locale];
    const [days, setDays] = useState<UsageWindow>(30);
    const fmt = new Intl.NumberFormat(locale);

    const summaryQuery = useQuery({
        queryKey: ["usage-summary", days],
        queryFn: () => hostClient.getUsageSummary(days),
        staleTime: 15_000,
    });

    const summary = summaryQuery.data;
    const agentNames = new Map(
        adapters.map((item) => [item.descriptor.id, item.descriptor.displayName]),
    );

    const ranges: Array<{ value: UsageWindow; label: string }> = [
        { value: 1, label: text.rangeToday },
        { value: 7, label: text.range7d },
        { value: 30, label: text.range30d },
        { value: null, label: text.rangeAll },
    ];

    const dailyPoints = summary?.daily ?? [];
    const maxDailyTokens = Math.max(
        1,
        ...dailyPoints.map((point) => point.totalTokens),
    );
    const maxAgentTokens = Math.max(
        1,
        ...(summary?.byAgent.map((item) => item.totalTokens) ?? [0]),
    );
    const maxModelTokens = Math.max(
        1,
        ...(summary?.byModel.map((item) => item.totalTokens) ?? [0]),
    );

    const handleExportCsv = async () => {
        if (!summary || summary.runCount === 0) return;
        try {
            const csv = formatUsageCsv(summary, agentNames);
            const rangeTag = days === null ? "all" : `${days}d`;
            const today = new Date().toISOString().slice(0, 10);
            const saved = await saveTextWithFallback({
                defaultFileName: `peony-token-usage-${rangeTag}-${today}.csv`,
                content: csv,
                title: text.exportCsv,
                mimeType: "text/csv;charset=utf-8",
                filters: [{ name: "CSV", extensions: ["csv"] }],
            });
            if (saved) {
                showToast?.(text.exportSuccess);
            }
        } catch {
            showToast?.(text.exportFailed);
        }
    };

    return (
        <>
            <div className="page-section-head">
                <div>
                    <h2>{text.title}</h2>
                    <p>{text.desc}</p>
                </div>
                <div className="usage-head-controls">
                    <div className="usage-range-tabs" role="tablist">
                        {ranges.map((r) => (
                            <button
                                key={String(r.value)}
                                type="button"
                                role="tab"
                                aria-selected={days === r.value}
                                className={`usage-range-tab ${days === r.value ? "active" : ""}`}
                                onClick={() => setDays(r.value)}
                            >
                                {r.label}
                            </button>
                        ))}
                    </div>
                    {summary && summary.runCount > 0 && (
                        <button
                            type="button"
                            className="btn-secondary usage-export-btn"
                            onClick={() => void handleExportCsv()}
                        >
                            <Download size={13} aria-hidden="true" />
                            <span>{text.exportCsv}</span>
                        </button>
                    )}
                </div>
            </div>

            <div className="studio-group other-section-card">

            {!summary || summary.runCount === 0 ? (
                <p className="other-logs-empty">{text.empty}</p>
            ) : (
                <>
                    <div className="usage-kpi-grid">
                        <div className="usage-kpi-card">
                            <span className="other-info-label">{text.totalTokens}</span>
                            <strong className="usage-kpi-value">
                                {fmt.format(summary.totalTokens)}
                            </strong>
                        </div>
                        <div className="usage-kpi-card">
                            <span className="other-info-label">{text.inputTokens}</span>
                            <strong className="usage-kpi-value">
                                {fmt.format(summary.inputTokens)}
                            </strong>
                            {summary.cachedInputTokens > 0 && (
                                <span className="usage-kpi-sub">
                                    {text.cachedHint(fmt.format(summary.cachedInputTokens))}
                                </span>
                            )}
                        </div>
                        <div className="usage-kpi-card">
                            <span className="other-info-label">{text.outputTokens}</span>
                            <strong className="usage-kpi-value">
                                {fmt.format(summary.outputTokens)}
                            </strong>
                        </div>
                        <div className="usage-kpi-card">
                            <span className="other-info-label">{text.runs}</span>
                            <strong className="usage-kpi-value">
                                {fmt.format(summary.runCount)}
                            </strong>
                            <span className="usage-kpi-sub">
                                {text.reportedHint(summary.reportedRunCount, summary.runCount)}
                            </span>
                        </div>
                    </div>

                    {dailyPoints.length > 0 && (
                        <div className="usage-daily-section">
                            <div className="usage-daily-head">
                                <h4 className="usage-breakdown-title">{text.dailyTrend}</h4>
                                <span className="usage-kpi-sub">
                                    {dailyPoints.length === 1
                                        ? dailyPoints[0].date
                                        : `${dailyPoints[0].date} — ${dailyPoints[dailyPoints.length - 1].date}`}
                                </span>
                            </div>
                            <div className="usage-daily-chart" role="img" aria-label={text.dailyTrend}>
                                {dailyPoints.map((point) => {
                                    const heightPct =
                                        point.totalTokens > 0
                                            ? Math.max(8, Math.round((point.totalTokens / maxDailyTokens) * 100))
                                            : 4;
                                    return (
                                        <div
                                            key={point.date}
                                            className="usage-daily-col"
                                            title={`${point.date} · ${fmt.format(point.totalTokens)} tokens · ${text.runSuffix(point.runCount)}`}
                                        >
                                            <div className="usage-daily-bar-wrap">
                                                <div
                                                    className="usage-daily-bar"
                                                    style={{ height: `${heightPct}%` }}
                                                />
                                            </div>
                                            {dailyPoints.length <= 10 && (
                                                <span className="usage-daily-label">
                                                    {point.date.slice(5)}
                                                </span>
                                            )}
                                        </div>
                                    );
                                })}
                            </div>
                        </div>
                    )}

                    <div className="usage-breakdown-grid">
                        <div className="usage-breakdown-col">
                            <h4 className="usage-breakdown-title">{text.byAgent}</h4>
                            <div className="usage-breakdown-list">
                                {summary.byAgent.slice(0, 8).map((item) => (
                                    <div key={item.key} className="usage-breakdown-row">
                                        <div className="usage-breakdown-head">
                                            <span className="usage-breakdown-name">
                                                {agentNames.get(item.key) ?? item.key}
                                            </span>
                                            <span className="usage-breakdown-meta">
                                                {fmt.format(item.totalTokens)} · {text.runSuffix(item.runCount)}
                                            </span>
                                        </div>
                                        <div className="usage-bar-track">
                                            <div
                                                className="usage-bar-fill"
                                                style={{
                                                    width: `${Math.min(100, Math.round((item.totalTokens / maxAgentTokens) * 100))}%`,
                                                }}
                                            />
                                        </div>
                                    </div>
                                ))}
                            </div>
                        </div>

                        <div className="usage-breakdown-col">
                            <h4 className="usage-breakdown-title">{text.byModel}</h4>
                            <div className="usage-breakdown-list">
                                {summary.byModel.slice(0, 8).map((item) => (
                                    <div key={item.key} className="usage-breakdown-row">
                                        <div className="usage-breakdown-head">
                                            <span className="usage-breakdown-name">
                                                {item.key === "(default)" ? text.defaultModel : item.key}
                                            </span>
                                            <span className="usage-breakdown-meta">
                                                {fmt.format(item.totalTokens)} · {text.runSuffix(item.runCount)}
                                            </span>
                                        </div>
                                        <div className="usage-bar-track">
                                            <div
                                                className="usage-bar-fill"
                                                style={{
                                                    width: `${Math.min(100, Math.round((item.totalTokens / maxModelTokens) * 100))}%`,
                                                }}
                                            />
                                        </div>
                                    </div>
                                ))}
                            </div>
                        </div>
                    </div>
                </>
            )}
            </div>
        </>
    );
}
