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
        rangeCustom: "自定义",
        fromDate: "开始日期",
        toDate: "结束日期",
        invalidRange: "开始日期不能晚于结束日期。",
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
        loadFailed: "无法加载 Token 用量数据，请确认本地后端服务已更新并正常运行。",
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
        rangeCustom: "Custom",
        fromDate: "Start date",
        toDate: "End date",
        invalidRange: "Start date must be on or before end date.",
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
        loadFailed: "Could not load token usage data. Make sure the local host service is up to date and running.",
        defaultModel: "Default model",
        runSuffix: (n: number) => `${n} runs`,
    },
} as const;

type UsageWindow = 1 | 7 | 30 | null | "custom";

function formatLocalDateInput(date: Date): string {
    const year = date.getFullYear();
    const month = String(date.getMonth() + 1).padStart(2, "0");
    const day = String(date.getDate()).padStart(2, "0");
    return `${year}-${month}-${day}`;
}

interface UsageStatsCardProps {
    locale: AppLocale;
    adapters: ReadonlyArray<RegisteredAgentStatus>;
    showToast?: (message: string) => void;
}

export function UsageStatsCard({ locale, adapters, showToast }: UsageStatsCardProps) {
    const text = usageCopy[locale];
    const [windowMode, setWindowMode] = useState<UsageWindow>(30);
    const [customFrom, setCustomFrom] = useState<string>(() => {
        const d = new Date();
        d.setDate(d.getDate() - 6);
        return formatLocalDateInput(d);
    });
    const [customTo, setCustomTo] = useState<string>(() =>
        formatLocalDateInput(new Date()),
    );
    const fmt = new Intl.NumberFormat(locale);

    const isCustom = windowMode === "custom";
    const isCustomRangeValid =
        !isCustom ||
        (Boolean(customFrom) && Boolean(customTo) && customFrom <= customTo);

    const summaryQuery = useQuery({
        queryKey: isCustom
            ? ["usage-summary", "custom", customFrom, customTo]
            : ["usage-summary", windowMode],
        queryFn: () =>
            isCustom
                ? hostClient.getUsageSummary(null, {
                      from: customFrom,
                      to: customTo,
                  })
                : hostClient.getUsageSummary(windowMode),
        enabled: isCustomRangeValid,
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
        { value: "custom", label: text.rangeCustom },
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
            const rangeLabel = isCustom
                ? `${customFrom}..${customTo}`
                : undefined;
            const csv = formatUsageCsv(summary, agentNames, rangeLabel);
            const today = formatLocalDateInput(new Date());
            const fileName = isCustom
                ? `peony-token-usage-${customFrom}_to_${customTo}.csv`
                : `peony-token-usage-${windowMode === null ? "all" : `${windowMode}d`}-${today}.csv`;
            const saved = await saveTextWithFallback({
                defaultFileName: fileName,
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
                                aria-selected={windowMode === r.value}
                                className={`usage-range-tab ${windowMode === r.value ? "active" : ""}`}
                                onClick={() => setWindowMode(r.value)}
                            >
                                {r.label}
                            </button>
                        ))}
                    </div>
                    {summary && summary.runCount > 0 && isCustomRangeValid && (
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

            {isCustom && (
                <div className="usage-custom-range">
                    <label className="usage-date-field">
                        <span>{text.fromDate}</span>
                        <input
                            type="date"
                            className="usage-date-input"
                            value={customFrom}
                            max={customTo || undefined}
                            onChange={(e) => setCustomFrom(e.target.value)}
                        />
                    </label>
                    <span className="usage-date-sep" aria-hidden="true">—</span>
                    <label className="usage-date-field">
                        <span>{text.toDate}</span>
                        <input
                            type="date"
                            className="usage-date-input"
                            value={customTo}
                            min={customFrom || undefined}
                            onChange={(e) => setCustomTo(e.target.value)}
                        />
                    </label>
                    {!isCustomRangeValid && (
                        <span className="usage-range-error" role="alert">
                            {text.invalidRange}
                        </span>
                    )}
                </div>
            )}

            <div className="studio-group other-section-card">

            {!isCustomRangeValid ? (
                summaryQuery.isError ? (
                <p className="usage-range-error" role="alert">
                    {text.loadFailed}
                </p>
            ) : <p className="other-logs-empty">{text.invalidRange}</p>
            ) : !summary || summary.runCount === 0 ? (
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
