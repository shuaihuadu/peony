import {
    app,
    BrowserWindow,
    dialog,
    ipcMain,
    Menu,
    nativeImage,
    net,
    Notification,
    protocol,
    safeStorage,
    screen,
    shell,
    Tray,
} from "electron";
import { execFile, spawn, type ChildProcess } from "node:child_process";
import { randomBytes } from "node:crypto";
import { existsSync, mkdirSync, readFileSync, statSync, writeFileSync } from "node:fs";
import { dirname, extname, isAbsolute, join } from "node:path";
import { createInterface } from "node:readline";
import { pathToFileURL } from "node:url";
import type { HostConnection, HostLifecycle } from "../src/global.js";

declare const __PEONYAI_BUILD_NUMBER__: string;
declare const __PEONYAI_COMMIT_SHA__: string;

app.setName("Peony");

const desktopScheme = "peonyai";
const desktopHost = "desktop";
const rendererDirectory = join(__dirname, "../renderer");

if (app.isPackaged) {
    protocol.registerSchemesAsPrivileged([{
        scheme: desktopScheme,
        privileges: { standard: true, secure: true, supportFetchAPI: true, corsEnabled: true },
    }]);
}

if (!app.isPackaged && process.env.PEONYAI_DESKTOP_DATA_DIR) {
    mkdirSync(process.env.PEONYAI_DESKTOP_DATA_DIR, { recursive: true });
    app.setPath("userData", process.env.PEONYAI_DESKTOP_DATA_DIR);
}

let hostConnection: HostConnection | null = app.isPackaged ? null : {
    baseUrl: process.env.PEONYAI_HOST_URL || "http://127.0.0.1:19900",
    token: process.env.PEONYAI_HOST_TOKEN || null,
};
let hostLifecycle: HostLifecycle = { state: app.isPackaged ? "starting" : "external" };

const applicationIconPath = join(
    __dirname,
    app.isPackaged ? "../renderer" : "../../public",
    process.platform === "darwin" ? "logo-mac.png" : "logo.png",
);
let localSidecarProcess: ChildProcess | null = null;
let migratorProcess: ChildProcess | null = null;
let startingSidecar: Promise<void> | null = null;
let quitting = false;
let tray: Tray | null = null;
let closeToTray = false;
const maxHostLogLines = 150;
const hostLogs: string[] = [];

const sanitizeHostLogLine = (raw: string, hostToken?: string): string => {
    let cleaned = raw.replace(/\r?\n/g, "").trimEnd();
    if (hostToken) {
        cleaned = cleaned.split(hostToken).join("<REDACTED>");
    }
    cleaned = cleaned.replace(/(Bearer\s+)[A-Za-z0-9._~+/=-]+/gi, "$1<REDACTED>");
    cleaned = cleaned.replace(/((?:api[_-]?key|x-api-key|x-peonyai-token|authorization|secret|password)\s*[:=]\s*)[^\s,;"]+/gi, "$1<REDACTED>");
    return cleaned;
};

const appendHostLog = (source: "stdout" | "stderr", line: string, hostToken?: string): void => {
    if (!line || line.startsWith("PEONYAI_HOST_READY ")) return;
    const sanitized = sanitizeHostLogLine(line, hostToken);
    if (!sanitized) return;
    const stamp = new Date().toISOString().slice(11, 19);
    hostLogs.push(`[${stamp}] [${source}] ${sanitized}`);
    if (hostLogs.length > maxHostLogLines) {
        hostLogs.splice(0, hostLogs.length - maxHostLogLines);
    }
};

const getSecretsFilePath = (): string => {
    const dir = app.getPath("userData");
    mkdirSync(dir, { recursive: true });
    return join(dir, "secrets.enc.json");
};

const readEncryptedSecrets = (): Record<string, string> => {
    const filePath = getSecretsFilePath();
    if (!existsSync(filePath)) return {};
    try {
        const raw = readFileSync(filePath, "utf8");
        const parsed = JSON.parse(raw) as Record<string, string>;
        return parsed && typeof parsed === "object" ? parsed : {};
    } catch {
        return {};
    }
};

const writeEncryptedSecrets = (records: Record<string, string>): void => {
    const filePath = getSecretsFilePath();
    writeFileSync(filePath, JSON.stringify(records, null, 2), "utf8");
};

async function waitForHostAddress(child: ChildProcess): Promise<string> {
    if (!child.stdout) throw new Error("Missing local host output.");
    const output = createInterface({ input: child.stdout });
    let timer: ReturnType<typeof setTimeout> | undefined;
    try {
        return await new Promise<string>((resolve, reject) => {
            timer = setTimeout(() => reject(new Error("Local host startup timed out.")), 20_000);
            child.once("error", reject);
            child.once("exit", () => reject(new Error("Local host exited before startup.")));
            output.on("line", (line) => {
                const match = /^PEONYAI_HOST_READY (http:\/\/127\.0\.0\.1:([1-9]\d{0,4}))$/.exec(line);
                if (match && Number(match[2]) <= 65535) resolve(match[1]);
            });
        });
    } finally {
        clearTimeout(timer);
        output.close();
        child.stdout.resume();
    }
}

async function terminateSidecar(): Promise<boolean> {
    const child = localSidecarProcess;
    if (!child) return true;
    return new Promise((resolve) => {
        const force = setTimeout(() => child.kill("SIGKILL"), 2_000);
        const deadline = setTimeout(() => resolve(false), 5_000);
        child.once("close", () => {
            clearTimeout(force);
            clearTimeout(deadline);
            resolve(true);
        });
        child.kill("SIGTERM");
    });
}

async function launchLocalSidecar(): Promise<void> {
    hostConnection = null;
    hostLifecycle = { state: "starting" };

    if (!(await terminateSidecar())) {
        hostLifecycle = { state: "failed", issue: "hostStartup" };
        return;
    }
    if (quitting) return;

    const executableName =
        process.platform === "win32" ? "PeonyAI.Api.exe" : "PeonyAI.Api";
    const executablePath = join(
        process.resourcesPath,
        "local-host",
        executableName,
    );

    const migratorPath = join(
        process.resourcesPath,
        "local-host",
        "migrator",
        process.platform === "win32"
            ? "PeonyAI.Migrator.exe"
            : "PeonyAI.Migrator",
    );
    if (!existsSync(executablePath) || !existsSync(migratorPath)) {
        hostLifecycle = { state: "failed", issue: "missingFiles" };
        return;
    }
    const token = randomBytes(24).toString("hex");
    const environment = {
        ...process.env,
        PEONYAI_HOST_URL: "http://127.0.0.1:0",
        PEONYAI_HOST_TOKEN: token,
        PEONYAI_DATA_DIR: app.getPath("userData"),
    };
    const migrated = await new Promise<boolean>((resolve) => {
        migratorProcess = execFile(
            migratorPath,
            [],
            { env: environment, timeout: 120_000, killSignal: "SIGKILL" },
            (error) => {
                migratorProcess = null;
                resolve(!error);
            },
        );
    });
    if (quitting) return;
    if (!migrated) {
        hostLifecycle = { state: "failed", issue: "migration" };
        return;
    }

    const child = spawn(executablePath, [], {
        env: { ...environment, PEONYAI_REPORT_HOST_READY: "1", PEONYAI_PACKAGED_DESKTOP: "1" },
        stdio: ["ignore", "pipe", "pipe"],
    });
    localSidecarProcess = child;
    if (child.stderr) {
        const stderrReader = createInterface({ input: child.stderr });
        stderrReader.on("line", (line) => appendHostLog("stderr", line, token));
        child.once("close", () => stderrReader.close());
    }
    child.once("close", () => {
        if (localSidecarProcess !== child) return;
        localSidecarProcess = null;
        hostConnection = null;
        if (!quitting && hostLifecycle.state === "ready") {
            hostLifecycle = { state: "offline", issue: "hostExited" };
        }
    });

    const baseUrl = await waitForHostAddress(child);
    if (child.stdout) {
        const stdoutReader = createInterface({ input: child.stdout });
        stdoutReader.on("line", (line) => appendHostLog("stdout", line, token));
        child.once("close", () => stdoutReader.close());
    }
    if (quitting) return;
    if (localSidecarProcess !== child || child.exitCode !== null || child.signalCode !== null) {
        throw new Error("Local host exited during startup.");
    }
    hostConnection = { baseUrl, token };
    hostLifecycle = { state: "ready" };
}

const startLocalSidecar = (): void => {
    if (!app.isPackaged || quitting || startingSidecar) return;
    startingSidecar = launchLocalSidecar().catch(async () => {
        await terminateSidecar();
        if (!quitting) hostLifecycle = { state: "failed", issue: "hostStartup" };
    }).finally(() => {
        startingSidecar = null;
    });
};

const stopLocalSidecar = (): void => {
    quitting = true;
    migratorProcess?.kill("SIGKILL");
    localSidecarProcess?.kill("SIGTERM");
};

const registerIpcHandlers = (): void => {
    ipcMain.handle("peonyai:host-logs", () => [...hostLogs]);
    ipcMain.handle("peonyai:data-directory", () => app.getPath("userData"));
    ipcMain.handle("peonyai:open-data-directory", async (_event, preferredPath?: string): Promise<boolean> => {
        let targetDir = app.getPath("userData");
        if (typeof preferredPath === "string" && preferredPath.trim() && isAbsolute(preferredPath.trim())) {
            const candidate = preferredPath.trim();
            try {
                if (existsSync(candidate)) {
                    targetDir = statSync(candidate).isDirectory() ? candidate : dirname(candidate);
                } else if (existsSync(dirname(candidate))) {
                    targetDir = dirname(candidate);
                }
            } catch {
                // Fall back to userData directory.
            }
        }
        mkdirSync(targetDir, { recursive: true });
        return (await shell.openPath(targetDir)) === "";
    });

    ipcMain.handle("peonyai:set-close-to-tray", (_event, enabled: boolean): boolean => {
        closeToTray = Boolean(enabled);
        return closeToTray;
    });

    ipcMain.handle(
        "peonyai:notify",
        (_event, payload: { title: string; body: string; onlyWhenBackground?: boolean }): boolean => {
            if (!Notification.isSupported() || !payload?.title) return false;
            const win = BrowserWindow.getAllWindows()[0];
            if (payload.onlyWhenBackground && win && win.isVisible() && win.isFocused()) {
                return false;
            }
            const notification = new Notification({
                title: payload.title,
                body: payload.body ?? "",
                icon: existsSync(applicationIconPath) ? applicationIconPath : undefined,
            });
            notification.on("click", () => {
                const target = BrowserWindow.getAllWindows()[0];
                if (target) {
                    if (target.isMinimized()) target.restore();
                    target.show();
                    target.focus();
                }
            });
            notification.show();
            return true;
        },
    );

    ipcMain.handle("peonyai:check-app-update", async () => {
        const currentVersion = app.getVersion();
        try {
            const response = await fetch(
                "https://api.github.com/repos/shuaihuadu/peony/releases/latest",
                {
                    headers: {
                        Accept: "application/vnd.github+json",
                        "User-Agent": `Peony-Desktop/${currentVersion}`,
                    },
                    signal: AbortSignal.timeout(8_000),
                },
            );
            if (!response.ok) {
                return {
                    currentVersion,
                    latestVersion: null,
                    hasUpdate: false,
                    releaseUrl: "https://github.com/shuaihuadu/peony/releases",
                    error: `HTTP ${response.status}`,
                };
            }
            const data = (await response.json()) as { tag_name?: string; html_url?: string };
            const rawTag = (data.tag_name ?? "").trim();
            const latestVersion = rawTag.replace(/^v/i, "") || null;
            const hasUpdate = Boolean(
                latestVersion && compareSemver(latestVersion, currentVersion) > 0,
            );
            return {
                currentVersion,
                latestVersion,
                hasUpdate,
                releaseUrl: data.html_url || "https://github.com/shuaihuadu/peony/releases",
            };
        } catch (err) {
            return {
                currentVersion,
                latestVersion: null,
                hasUpdate: false,
                releaseUrl: "https://github.com/shuaihuadu/peony/releases",
                error: err instanceof Error ? err.message : String(err),
            };
        }
    });

    ipcMain.handle("peonyai:app-metadata", () => ({
        version: app.getVersion(),
        buildNumber: __PEONYAI_BUILD_NUMBER__ || null,
        commit: __PEONYAI_COMMIT_SHA__ || null,
    }));

    ipcMain.handle("peonyai:host-connection", () => hostConnection);
    ipcMain.handle("peonyai:host-lifecycle", () => hostLifecycle);
    ipcMain.handle("peonyai:host-retry", () => startLocalSidecar());

    ipcMain.handle(
        "peonyai:select-directory",
        async (_event, defaultPath?: string): Promise<string | null> => {
            const result = await dialog.showOpenDialog({
                defaultPath: defaultPath || undefined,
                properties: [
                    "openDirectory",
                    "createDirectory",
                    "showHiddenFiles",
                ],
            });
            if (result.canceled || result.filePaths.length === 0) {
                return null;
            }
            return result.filePaths[0];
        },
    );

    ipcMain.handle(
        "peonyai:select-path",
        async (
            _event,
            options?: {
                mode?: "file" | "directory" | "any";
                defaultPath?: string;
                title?: string;
            },
        ): Promise<string | null> => {
            const mode = options?.mode ?? "file";
            const properties: Array<
                | "openFile"
                | "openDirectory"
                | "createDirectory"
                | "showHiddenFiles"
            > =
                mode === "directory"
                    ? ["openDirectory", "createDirectory", "showHiddenFiles"]
                    : mode === "any" && process.platform === "darwin"
                      ? ["openFile", "openDirectory", "showHiddenFiles"]
                      : ["openFile", "showHiddenFiles"];
            const result = await dialog.showOpenDialog({
                title: options?.title,
                defaultPath: options?.defaultPath || undefined,
                properties,
            });
            if (result.canceled || result.filePaths.length === 0) {
                return null;
            }
            return result.filePaths[0];
        },
    );

    ipcMain.handle(
        "peonyai:select-files",
        async (
            _event,
            options?: { defaultPath?: string; title?: string },
        ): Promise<string[]> => {
            const result = await dialog.showOpenDialog({
                title: options?.title,
                defaultPath: options?.defaultPath || undefined,
                properties: ["openFile", "multiSelections", "showHiddenFiles"],
            });
            return result.canceled ? [] : result.filePaths;
        },
    );

    ipcMain.handle(
        "peonyai:save-pasted-image",
        async (
            _event,
            payload: { base64: string; mimeType: string; fileName?: string },
        ): Promise<string | null> => {
            if (!payload || typeof payload.base64 !== "string" || !payload.base64) {
                return null;
            }
            const extMap: Record<string, string> = {
                "image/png": ".png",
                "image/jpeg": ".jpg",
                "image/gif": ".gif",
                "image/webp": ".webp",
            };
            const ext = extMap[payload.mimeType?.toLowerCase()] ?? ".png";
            const buffer = Buffer.from(payload.base64, "base64");
            if (buffer.length === 0 || buffer.length > 8 * 1024 * 1024) {
                return null;
            }
            const attachmentsDir = join(app.getPath("userData"), "attachments");
            mkdirSync(attachmentsDir, { recursive: true });
            const base = payload.fileName
                ? payload.fileName.replace(/[^a-zA-Z0-9._-]/g, "_").replace(/\.[^.]+$/, "")
                : "pasted-image";
            const stamp = Date.now();
            const rand = randomBytes(3).toString("hex");
            const filePath = join(attachmentsDir, `${base || "image"}-${stamp}-${rand}${ext}`);
            writeFileSync(filePath, buffer);
            return filePath;
        },
    );

    ipcMain.handle(
        "peonyai:save-text-file",
        async (
            _event,
            payload: {
                defaultFileName: string;
                content: string;
                title?: string;
                filters?: Array<{ name: string; extensions: string[] }>;
            },
        ): Promise<string | null> => {
            if (!payload || typeof payload.content !== "string") {
                return null;
            }
            const defaultName =
                typeof payload.defaultFileName === "string" && payload.defaultFileName.trim()
                    ? payload.defaultFileName.trim()
                    : "export.txt";
            const result = await dialog.showSaveDialog({
                title: payload.title,
                defaultPath: join(app.getPath("downloads"), defaultName),
                filters: payload.filters,
            });
            if (result.canceled || !result.filePath) {
                return null;
            }
            writeFileSync(result.filePath, payload.content, "utf8");
            return result.filePath;
        },
    );

    ipcMain.handle(
        "peonyai:open-task-artifact",
        async (_event, taskId: string, artifactId: string): Promise<boolean> => {
            if (typeof taskId !== "string" || typeof artifactId !== "string" || !taskId || !artifactId) return false;
            try {
                if (!hostConnection) return false;
                const response = await fetch(`${hostConnection.baseUrl}/api/tasks/${encodeURIComponent(taskId)}/artifacts/${encodeURIComponent(artifactId)}?preview=false`, {
                    headers: { "X-PeonyAI-Token": hostConnection.token || "" },
                    redirect: "error",
                    signal: AbortSignal.timeout(5_000),
                });
                if (!response.ok) return false;
                const { path } = await response.json() as { path?: unknown };
                if (typeof path !== "string" || !isAbsolute(path) ||
                    !/^\.(md|markdown|txt|csv|tsv|pdf|docx?|xlsx?|pptx?|odt|ods|odp|rtf|json|png|jpe?g|gif|webp|bmp|tiff?|mp3|mp4|wav|mov|zip)$/i.test(extname(path))) {
                    return false;
                }
                return (await shell.openPath(path)) === "";
            } catch {
                return false;
            }
        },
    );

    ipcMain.handle(
        "peonyai:open-external",
        async (_event, url: string): Promise<void> => {
            if (url.startsWith("https://") || url.startsWith("http://")) {
                await shell.openExternal(url);
            }
        },
    );

    ipcMain.handle(
        "peonyai:secret-available",
        (): boolean =>
            safeStorage.isEncryptionAvailable() &&
            (process.platform !== "linux" ||
                safeStorage.getSelectedStorageBackend() !== "basic_text"),
    );

    ipcMain.handle(
        "peonyai:secret-save",
        (_event, key: string, value: string): boolean => {
            if (!key) return false;
            const records = readEncryptedSecrets();
            if (!value) {
                delete records[key];
            } else if (
                safeStorage.isEncryptionAvailable() &&
                (process.platform !== "linux" ||
                    safeStorage.getSelectedStorageBackend() !== "basic_text")
            ) {
                records[key] = safeStorage
                    .encryptString(value)
                    .toString("base64");
            } else {
                throw new Error(
                    "Operating system secure storage is unavailable.",
                );
            }
            writeEncryptedSecrets(records);
            return true;
        },
    );

    ipcMain.handle("peonyai:secret-load-all", (): Record<string, string> => {
        const entries = Object.entries(readEncryptedSecrets());
        if (entries.length === 0) return {};

        if (
            !safeStorage.isEncryptionAvailable() ||
            (process.platform === "linux" &&
                safeStorage.getSelectedStorageBackend() === "basic_text")
        ) {
            throw new Error("Operating system secure storage is unavailable.");
        }
        const result: Record<string, string> = {};
        for (const [key, encoded] of entries) {
            try {
                const buffer = Buffer.from(encoded, "base64");
                result[key] = safeStorage.decryptString(buffer);
            } catch {
                // Skip unreadable entries.
            }
        }
        return result;
    });

    ipcMain.handle("peonyai:secret-delete", (_event, key: string): boolean => {
        const records = readEncryptedSecrets();
        if (!(key in records)) return false;
        delete records[key];
        writeEncryptedSecrets(records);
        return true;
    });
};

const compareSemver = (a: string, b: string): number => {
    const parse = (v: string) =>
        v
            .split("-")[0]
            .split(".")
            .map((part) => Number.parseInt(part, 10) || 0);
    const pa = parse(a);
    const pb = parse(b);
    for (let i = 0; i < Math.max(pa.length, pb.length); i++) {
        const diff = (pa[i] ?? 0) - (pb[i] ?? 0);
        if (diff !== 0) return diff;
    }
    return 0;
};

const createSystemTray = (): void => {
    if (tray || !existsSync(applicationIconPath)) return;
    try {
        const icon = nativeImage.createFromPath(applicationIconPath).resize({ width: 18, height: 18 });
        tray = new Tray(icon);
        tray.setToolTip("Peony");
        const showWindow = () => {
            const win = BrowserWindow.getAllWindows()[0];
            if (win) {
                if (win.isMinimized()) win.restore();
                win.show();
                win.focus();
            } else {
                createWindow();
            }
        };
        tray.setContextMenu(
            Menu.buildFromTemplate([
                { label: "Peony", click: showWindow },
                { type: "separator" },
                {
                    label: "Quit",
                    click: () => {
                        quitting = true;
                        app.quit();
                    },
                },
            ]),
        );
        tray.on("click", showWindow);
    } catch {
        // Ignore tray initialization errors on headless environments.
    }
};

const registerDesktopProtocol = (): void => {
    protocol.handle(desktopScheme, (request) => {
        const url = new URL(request.url);
        const pathname = url.pathname === "/" ? "/index.html" : url.pathname;
        if (request.method !== "GET" || url.host !== desktopHost || url.username || url.password ||
            !/^(?:\/[a-zA-Z0-9_.-]+)+$/.test(pathname) ||
            pathname.split("/").some((segment) => segment === "." || segment === "..")) {
            return new Response(null, { status: 404 });
        }

        return net.fetch(pathToFileURL(join(rendererDirectory, pathname.slice(1))).href);
    });
};

const createWindow = (): void => {
    const { workAreaSize } = screen.getPrimaryDisplay();
    const window = new BrowserWindow({
        width: Math.min(1800, workAreaSize.width),
        height: Math.min(1000, workAreaSize.height),
        minWidth: Math.min(1080, workAreaSize.width),
        minHeight: Math.min(720, workAreaSize.height),
        icon: applicationIconPath,
        show: false,
        title: "Peony",
        backgroundColor: "#f2f3f0",
        webPreferences: {
            preload: join(__dirname, "../preload/index.cjs"),
            contextIsolation: true,
            nodeIntegration: false,
            sandbox: true,
        },
    });

    window.once("ready-to-show", () => window.show());
    window.on("close", (event) => {
        if (!quitting && closeToTray) {
            event.preventDefault();
            window.hide();
        }
    });
    window.webContents.setWindowOpenHandler(({ url }) => {
        if (url.startsWith("https://")) {
            void shell.openExternal(url);
        }

        return { action: "deny" };
    });

    if (app.isPackaged) {
        void window.loadURL(`${desktopScheme}://${desktopHost}/index.html`);
    } else if (process.env.ELECTRON_RENDERER_URL) {
        void window.loadURL(process.env.ELECTRON_RENDERER_URL);
    } else {
        void window.loadFile(join(rendererDirectory, "index.html"));
    }
};

app.whenReady().then(() => {
    app.dock?.setIcon(applicationIconPath);
    if (app.isPackaged) registerDesktopProtocol();
    registerIpcHandlers();
    createWindow();
    createSystemTray();
    startLocalSidecar();

    app.on("activate", () => {
        const existing = BrowserWindow.getAllWindows()[0];
        if (existing) {
            existing.show();
            existing.focus();
        } else {
            createWindow();
        }
    });
});

app.on("window-all-closed", () => {
    if (process.platform !== "darwin" && !closeToTray) {
        app.quit();
    }
});

app.on("before-quit", () => {
    quitting = true;
    stopLocalSidecar();
});
