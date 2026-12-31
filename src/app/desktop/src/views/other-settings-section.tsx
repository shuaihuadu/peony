import { useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { resources, type AppLocale } from "../shared/i18n/resources";
import { viewCopy } from "../shared/i18n/view-copy";
import {
    hostClient,
    type RegisteredAgentStatus,
} from "../shared/network/host-client";
import type { LocalService } from "../shared/network/use-local-service";
import { UsageStatsCard } from "./usage-stats-card";

const closeToTrayStorageKey = "peony.closeToTray.v1";

const otherCopy = {
    "zh-CN": {
        subtitle: "查看本地服务状态、文件安全保护、桌面行为及诊断日志。",
        restart: "重启本地服务",
        restarting: "重启中…",
        latency: (ms: number) => `${ms} ms`,
        lastChecked: (time: string) => `上次检测 ${time}`,
        appVersion: "应用版本",
        checkUpdate: "检查更新",
        checkingUpdate: "检查中…",
        upToDate: "已是最新版",
        newVersionFound: (v: string) => `发现新版本 v${v}`,
        openRelease: "前往下载",
        updateCheckFailed: "检查更新失败，请稍后重试",
        trayTitle: "关闭窗口时最小化到系统托盘",
        trayDesc: "开启后关闭主窗口时应用会在系统托盘保持后台运行，确保定时任务正常触发。",
        serviceAddress: "服务地址",
        dataLocation: "本地数据位置",
        secureStorage: "系统安全存储",
        available: "可用",
        unavailable: "不可用",
        unknown: "未知",
        copy: "复制",
        copied: "已复制到剪贴板",
        copyFailed: "复制失败",
        openFolder: "打开目录",
        openFolderFailed: "无法打开本地数据目录",
        diagnosticsTitle: "诊断与日志",
        diagnosticsDesc: "一键复制脱敏诊断摘要（不包含任何 API 密钥或令牌），方便定位跨平台问题。",
        copyDiagnostics: "复制诊断信息",
        diagnosticsCopied: "已复制脱敏诊断信息",
        logsTitle: "运行日志",
        showLogs: "展开日志",
        hideLogs: "收起日志",
        refreshLogs: "刷新",
        copyLogs: "复制日志",
        logsCopied: "已复制运行日志",
        noLogsPackaged: "暂无本地宿主日志输出。",
        noLogsExternal: "当前为外部开发宿主模式，日志输出在开发终端中。",
    },
    "en-US": {
        subtitle: "Inspect local service status, file safety protections, desktop behavior, and diagnostic logs.",
        restart: "Restart service",
        restarting: "Restarting…",
        latency: (ms: number) => `${ms} ms`,
        lastChecked: (time: string) => `Last checked ${time}`,
        appVersion: "App version",
        checkUpdate: "Check for updates",
        checkingUpdate: "Checking…",
        upToDate: "Up to date",
        newVersionFound: (v: string) => `v${v} available`,
        openRelease: "Download",
        updateCheckFailed: "Could not check for updates",
        trayTitle: "Minimize to system tray on close",
        trayDesc: "Keep Peony running in the tray when closing the window so scheduled tasks keep firing.",
        serviceAddress: "Service address",
        dataLocation: "Local data location",
        secureStorage: "Secure storage",
        available: "Available",
        unavailable: "Unavailable",
        unknown: "Unknown",
        copy: "Copy",
        copied: "Copied to clipboard",
        copyFailed: "Copy failed",
        openFolder: "Open folder",
        openFolderFailed: "Unable to open the local data folder",
        diagnosticsTitle: "Diagnostics & Logs",
        diagnosticsDesc: "Copy a sanitized diagnostic report (no API keys or tokens) for troubleshooting.",
        copyDiagnostics: "Copy diagnostics",
        diagnosticsCopied: "Sanitized diagnostics copied",
        logsTitle: "Runtime logs",
        showLogs: "Show logs",
        hideLogs: "Hide logs",
        refreshLogs: "Refresh",
        copyLogs: "Copy logs",
        logsCopied: "Runtime logs copied",
        noLogsPackaged: "No local host logs captured yet.",
        noLogsExternal: "Running against an external dev host; logs are shown in the dev terminal.",
    },
} as const;

interface OtherSettingsSectionProps {
    locale: AppLocale;
    service: LocalService;
    adapters: ReadonlyArray<RegisteredAgentStatus>;
    showToast: (message: string) => void;
}

const formatCheckedTime = (iso?: string): string => {
    if (!iso) return "";
    const parsed = new Date(iso);
    if (Number.isNaN(parsed.getTime())) return "";
    return parsed.toLocaleTimeString([], {
        hour: "2-digit",
        minute: "2-digit",
        second: "2-digit",
    });
};

export function OtherSettingsSection({
    locale,
    service,
    adapters,
    showToast,
}: OtherSettingsSectionProps) {
    const t = resources[locale];
    const copy = viewCopy[locale];
    const text = otherCopy[locale];
    const [logsOpen, setLogsOpen] = useState(false);
    const [closeToTray, setCloseToTray] = useState<boolean>(() => {
        if (typeof window === "undefined") return false;
        try {
            return window.localStorage.getItem(closeToTrayStorageKey) === "1";
        } catch {
            return false;
        }
    });
    const [checkingUpdate, setCheckingUpdate] = useState(false);
    const [updateInfo, setUpdateInfo] = useState<{
        latestVersion: string | null;
        hasUpdate: boolean;
        releaseUrl: string;
    } | null>(null);

    useEffect(() => {
        void window.peonyai?.setCloseToTray?.(closeToTray);
    }, [closeToTray]);

    const handleToggleCloseToTray = async () => {
        const next = !closeToTray;
        setCloseToTray(next);
        try {
            window.localStorage.setItem(closeToTrayStorageKey, next ? "1" : "0");
        } catch {
            // Ignore storage errors.
        }
        await window.peonyai?.setCloseToTray?.(next);
    };

    const handleCheckAppUpdate = async () => {
        if (checkingUpdate || !window.peonyai?.checkAppUpdate) return;
        setCheckingUpdate(true);
        try {
            const result = await window.peonyai.checkAppUpdate();
            if (result.error) {
                showToast(`${text.updateCheckFailed} (${result.error})`);
                return;
            }
            setUpdateInfo({
                latestVersion: result.latestVersion,
                hasUpdate: result.hasUpdate,
                releaseUrl: result.releaseUrl,
            });
            showToast(
                result.hasUpdate && result.latestVersion
                    ? text.newVersionFound(result.latestVersion)
                    : text.upToDate,
            );
        } catch {
            showToast(text.updateCheckFailed);
        } finally {
            setCheckingUpdate(false);
        }
    };

    const metadataQuery = useQuery({
        queryKey: ["desktop-app-metadata"],
        queryFn: async () => (await window.peonyai?.getAppMetadata?.()) ?? null,
        staleTime: Infinity,
    });
    const hostConnectionQuery = useQuery({
        queryKey: ["desktop-host-connection", service.state],
        queryFn: async () => (await window.peonyai?.getHostConnection?.()) ?? null,
    });
    const dataDirectoryQuery = useQuery({
        queryKey: ["desktop-data-directory"],
        queryFn: async () => (await window.peonyai?.getDataDirectory?.()) ?? null,
        staleTime: Infinity,
    });
    const secureStorageQuery = useQuery({
        queryKey: ["desktop-secure-storage"],
        queryFn: async () => {
            if (!window.peonyai?.isSecureStorageAvailable) return null;
            return await window.peonyai.isSecureStorageAvailable();
        },
        staleTime: 30_000,
    });
    const fetchRecentLogs = async (): Promise<string[]> => {
        try {
            const apiLogs = await hostClient.getDiagnosticsLogs();
            if (Array.isArray(apiLogs.lines) && apiLogs.lines.length > 0) {
                return apiLogs.lines;
            }
        } catch {
            // Fall back to Electron sidecar stdout/stderr buffer when host API is offline.
        }
        try {
            return (await window.peonyai?.getHostLogs?.()) ?? [];
        } catch {
            return [];
        }
    };

    const logsQuery = useQuery({
        queryKey: ["desktop-host-logs"],
        queryFn: fetchRecentLogs,
        enabled: logsOpen,
        refetchInterval: logsOpen ? 3_000 : false,
    });

    const versionLabel = (() => {
        const meta = metadataQuery.data;
        if (!meta?.version) return text.unknown;
        const parts = [`v${meta.version}`];
        if (meta.buildNumber) parts.push(`#${meta.buildNumber}`);
        if (meta.commit) parts.push(meta.commit.slice(0, 7));
        return parts.join(" ");
    })();

    const serviceUrl = hostConnectionQuery.data?.baseUrl ?? null;
    const dataLocation = service.database ?? dataDirectoryQuery.data ?? null;
    const checkedTime = formatCheckedTime(service.lastCheckedAt);

    const statusTone =
        service.state === "online"
            ? "is-online"
            : service.state === "starting" || service.state === "checking"
              ? "is-pending"
              : service.state === "browser"
                ? "is-muted"
                : "is-error";

    const copyText = async (value: string, successMessage: string) => {
        try {
            await navigator.clipboard.writeText(value);
            showToast(successMessage);
        } catch {
            showToast(text.copyFailed);
        }
    };

    const handleOpenDataDir = async () => {
        try {
            const ok = await window.peonyai?.openDataDirectory?.(
                dataLocation ?? undefined,
            );
            if (!ok) showToast(text.openFolderFailed);
        } catch {
            showToast(text.openFolderFailed);
        }
    };

    const handleCopyDiagnostics = async () => {
        const recentLogs = await fetchRecentLogs();
        const lines: string[] = [
            "Peony AI Diagnostics (Sanitized)",
            `Timestamp: ${new Date().toISOString()}`,
            `Platform: ${window.peonyai?.platform ?? navigator.platform}`,
            `App Version: ${versionLabel}`,
            `Service State: ${service.state}${service.issue ? ` (${service.issue})` : ""}`,
            `Service Mode: ${service.isPackaged ? "packaged-sidecar" : "external-host"}`,
            ...(service.latencyMs !== undefined
                ? [`Health Latency: ${service.latencyMs} ms`]
                : []),
            `Service Endpoint: ${serviceUrl ?? "n/a"}`,
            `Data Location: ${dataLocation ?? "n/a"}`,
            `Secure Storage: ${secureStorageQuery.data === null || secureStorageQuery.data === undefined ? "unknown" : secureStorageQuery.data ? "available" : "unavailable"}`,
            "",
            "Registered Agents:",
            ...adapters.map((item) => {
                const cli =
                    item.customExecutablePath ??
                    item.resolvedExecutablePath ??
                    "n/a";
                return `- ${item.descriptor.id}: available=${item.availability.isAvailable}, version=${item.availability.version ?? "n/a"}, cli=${cli}`;
            }),
        ];
        if (recentLogs.length > 0) {
            lines.push("", "Recent Host Logs (last 40 lines):");
            lines.push(...recentLogs.slice(-40));
        }
        await copyText(lines.join("\n"), text.diagnosticsCopied);
    };

    const logLines = logsQuery.data ?? [];

    return (
        <>
            <div className="page-section-head">
                <div>
                    <h2>{t.settings.navOther}</h2>
                    <p>{text.subtitle}</p>
                </div>
            </div>

            <div className="studio-group other-section-card">
                <div className="other-card-head">
                    <div className="other-card-title-wrap">
                        <h3>{t.connection.title}</h3>
                        <div className="other-status-line">
                            <span
                                className={`other-status-dot ${statusTone}`}
                                aria-hidden="true"
                            />
                            <span role="status" className="other-status-text">
                                {t.connection[service.state]}
                            </span>
                            {service.latencyMs !== undefined && (
                                <span className="other-meta-pill">
                                    {text.latency(service.latencyMs)}
                                </span>
                            )}
                            {checkedTime && (
                                <span className="other-meta-time">
                                    {text.lastChecked(checkedTime)}
                                </span>
                            )}
                        </div>
                        {service.issue && (
                            <p className="other-status-issue">
                                {t.connection.issues[service.issue]}
                            </p>
                        )}
                    </div>

                    {service.state !== "browser" && (
                        <div className="other-card-actions">
                            <button
                                className="btn-secondary"
                                type="button"
                                disabled={service.checking || service.retrying}
                                onClick={() => service.check()}
                            >
                                {service.checking
                                    ? t.connection.checkInProgress
                                    : t.connection.check}
                            </button>
                            {(service.isPackaged || service.canRestart) && (
                                <button
                                    className="btn-secondary"
                                    type="button"
                                    disabled={
                                        service.checking || service.retrying
                                    }
                                    onClick={() => service.restart()}
                                >
                                    {service.retrying
                                        ? text.restarting
                                        : text.restart}
                                </button>
                            )}
                        </div>
                    )}
                </div>

                <div className="other-info-grid">
                    <div className="other-info-item">
                        <span className="other-info-label">
                            {text.appVersion}
                        </span>
                        <div className="other-info-inline">
                            <span className="other-info-value">{versionLabel}</span>
                            {window.peonyai?.checkAppUpdate && (
                                <button
                                    type="button"
                                    className="agent-card-path-btn"
                                    disabled={checkingUpdate}
                                    onClick={() => void handleCheckAppUpdate()}
                                >
                                    {checkingUpdate
                                        ? text.checkingUpdate
                                        : text.checkUpdate}
                                </button>
                            )}
                            {updateInfo?.hasUpdate && updateInfo.latestVersion && (
                                <button
                                    type="button"
                                    className="agent-card-path-btn"
                                    onClick={() =>
                                        void window.peonyai?.openExternal?.(
                                            updateInfo.releaseUrl,
                                        )
                                    }
                                >
                                    {`${text.newVersionFound(updateInfo.latestVersion)} · ${text.openRelease}`}
                                </button>
                            )}
                        </div>
                    </div>

                    <div className="other-info-item">
                        <span className="other-info-label">
                            {text.secureStorage}
                        </span>
                        <span className="other-info-value">
                            {secureStorageQuery.data === null ||
                            secureStorageQuery.data === undefined ? (
                                text.unknown
                            ) : (
                                <span
                                    className={`badge ${secureStorageQuery.data ? "badge-added" : "badge-restored"}`}
                                >
                                    {secureStorageQuery.data
                                        ? text.available
                                        : text.unavailable}
                                </span>
                            )}
                        </span>
                    </div>

                    <div className="other-info-item other-info-item-wide">
                        <span className="other-info-label">
                            {text.serviceAddress}
                        </span>
                        <div className="other-info-inline">
                            <code className="other-info-code">
                                {serviceUrl ?? text.unknown}
                            </code>
                            {serviceUrl && (
                                <button
                                    type="button"
                                    className="agent-card-path-btn"
                                    onClick={() =>
                                        void copyText(serviceUrl, text.copied)
                                    }
                                >
                                    {text.copy}
                                </button>
                            )}
                        </div>
                    </div>

                    <div className="other-info-item other-info-item-wide">
                        <span className="other-info-label">
                            {text.dataLocation}
                        </span>
                        <div className="other-info-inline">
                            <code
                                className="other-info-code"
                                title={dataLocation ?? undefined}
                            >
                                {dataLocation ?? text.unknown}
                            </code>
                            {window.peonyai?.openDataDirectory && (
                                <button
                                    type="button"
                                    className="agent-card-path-btn"
                                    onClick={() => void handleOpenDataDir()}
                                >
                                    {text.openFolder}
                                </button>
                            )}
                        </div>
                    </div>

                    {window.peonyai?.setCloseToTray && (
                        <div className="other-info-item other-info-item-wide">
                            <div
                                className="pref-row"
                                style={{ margin: 0, padding: "8px 10px" }}
                            >
                                <div>
                                    <h4>{text.trayTitle}</h4>
                                    <p>{text.trayDesc}</p>
                                </div>
                                <button
                                    type="button"
                                    className="btn-secondary"
                                    onClick={() =>
                                        void handleToggleCloseToTray()
                                    }
                                >
                                    {closeToTray
                                        ? t.common.enabled
                                        : t.common.disabled}
                                </button>
                            </div>
                        </div>
                    )}
                </div>
            </div>

            <UsageStatsCard locale={locale} adapters={adapters} />

            <div className="studio-group other-section-card">
                <div className="other-card-head">
                    <div className="other-card-title-wrap">
                        <h3>{t.settings.navSafety}</h3>
                        <p className="other-card-desc">
                            {copy.settings.safetyDescription}
                        </p>
                    </div>
                </div>
                <div className="pref-row">
                    <div>
                        <h4>{copy.settings.folderAccess}</h4>
                        <p>{copy.settings.folderAccessDescription}</p>
                    </div>
                    <span className="badge badge-added">
                        {t.common.enabled}
                    </span>
                </div>
                <div className="pref-row">
                    <div>
                        <h4>{copy.settings.backups}</h4>
                        <p>{copy.settings.backupsDescription}</p>
                    </div>
                    <span className="badge badge-added">
                        {t.common.enabled}
                    </span>
                </div>
            </div>

            <div className="studio-group other-section-card">
                <div className="other-card-head">
                    <div className="other-card-title-wrap">
                        <h3>{text.diagnosticsTitle}</h3>
                        <p className="other-card-desc">
                            {text.diagnosticsDesc}
                        </p>
                    </div>
                    <div className="other-card-actions">
                        <button
                            className="btn-secondary"
                            type="button"
                            onClick={() => void handleCopyDiagnostics()}
                        >
                            {text.copyDiagnostics}
                        </button>
                    </div>
                </div>

                <div className="other-logs-bar">
                    <span className="other-logs-title">{text.logsTitle}</span>
                    <div className="other-logs-actions">
                        {logsOpen && (
                            <>
                                <button
                                    type="button"
                                    className="agent-card-path-btn"
                                    onClick={() => void logsQuery.refetch()}
                                >
                                    {text.refreshLogs}
                                </button>
                                {logLines.length > 0 && (
                                    <button
                                        type="button"
                                        className="agent-card-path-btn"
                                        onClick={() =>
                                            void copyText(
                                                logLines.join("\n"),
                                                text.logsCopied,
                                            )
                                        }
                                    >
                                        {text.copyLogs}
                                    </button>
                                )}
                            </>
                        )}
                        <button
                            type="button"
                            className="agent-card-path-btn"
                            onClick={() => setLogsOpen((prev) => !prev)}
                        >
                            {logsOpen ? text.hideLogs : text.showLogs}
                        </button>
                    </div>
                </div>

                {logsOpen && (
                    <div className="other-logs-box">
                        {logLines.length > 0 ? (
                            <pre className="other-logs-pre">
                                {logLines.join("\n")}
                            </pre>
                        ) : (
                            <p className="other-logs-empty">
                                {text.noLogsPackaged}
                            </p>
                        )}
                    </div>
                )}
            </div>
        </>
    );
}
