import { test, expect, _electron } from "@playwright/test";
import { execFileSync, spawn, type ChildProcess } from "node:child_process";
import { mkdir, mkdtemp, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";
import { createInterface } from "node:readline";
import { fileURLToPath } from "node:url";

const desktopRoot = resolve(fileURLToPath(new URL("..", import.meta.url)));
const repoRoot = resolve(desktopRoot, "../../..");
const binaryExt = process.platform === "win32" ? ".exe" : "";
const migratorBinary = join(
    repoRoot,
    "src/providers/persistence/PeonyAI.Migrator/bin/Release/net11.0",
    `PeonyAI.Migrator${binaryExt}`,
);
const apiBinary = join(
    repoRoot,
    "src/webapi/PeonyAI.Api/bin/Release/net11.0",
    `PeonyAI.Api${binaryExt}`,
);

async function startRealApi(dataDir: string, token: string): Promise<{ process: ChildProcess; baseUrl: string }> {
    const env = {
        ...process.env,
        PEONYAI_DATA_DIR: dataDir,
        PEONYAI_DATABASE_PROVIDER: "Sqlite",
        PEONYAI_HOST_URL: "http://127.0.0.1:0",
        PEONYAI_HOST_TOKEN: token,
        PEONYAI_REPORT_HOST_READY: "1",
        ASPNETCORE_ENVIRONMENT: "Production",
    };

    execFileSync(migratorBinary, [], { env, stdio: "pipe" });

    const child = spawn(apiBinary, [], {
        env,
        stdio: ["ignore", "pipe", "pipe"],
    });

    const baseUrl = await new Promise<string>((resolveUrl, rejectUrl) => {
        const timer = setTimeout(() => rejectUrl(new Error("Timed out waiting for PeonyAI.Api ready signal")), 20_000);
        const rl = createInterface({ input: child.stdout! });
        rl.on("line", (line) => {
            if (line.startsWith("PEONYAI_HOST_READY ")) {
                clearTimeout(timer);
                rl.close();
                resolveUrl(line.slice("PEONYAI_HOST_READY ".length).trim());
            }
        });
        child.once("exit", (code) => {
            clearTimeout(timer);
            rl.close();
            rejectUrl(new Error(`PeonyAI.Api exited early with code ${code}`));
        });
    });

    return { process: child, baseUrl };
}

test("Real E2E: slash commands, @ mentions, skill folder UI, custom CLI path, and Other diagnostics hub", async () => {
    const rootTmp = await mkdtemp(join(tmpdir(), "peony-e2e-full-"));
    const dataDir = join(rootTmp, "data");
    const desktopDataDir = join(rootTmp, "desktop-data");
    const workspaceDir = join(rootTmp, "workspace");
    const skillsDir = join(rootTmp, "skills");
    const demoSkillDir = join(skillsDir, "demo-review");
    const dummyCliPath = join(rootTmp, `fake-codex${binaryExt}`);
    await mkdir(join(workspaceDir, "src"), { recursive: true });
    await mkdir(demoSkillDir, { recursive: true });
    await writeFile(join(workspaceDir, "notes.md"), "# Notes\n", "utf8");
    await writeFile(join(workspaceDir, "src", "app.ts"), "export const ok = true;\n", "utf8");
    await writeFile(
        join(demoSkillDir, "SKILL.md"),
        "---\nname: demo-review\ndescription: Review demo files carefully\n---\n# Demo Review\n",
        "utf8",
    );
    await writeFile(dummyCliPath, "stub", "utf8");

    const token = "e2e-real-token";
    const api = await startRealApi(dataDir, token);
    const apiFetch = async (path: string, init?: RequestInit) => {
        const res = await fetch(`${api.baseUrl}${path}`, {
            ...init,
            headers: {
                "X-PeonyAI-Token": token,
                "Content-Type": "application/json",
                ...(init?.headers ?? {}),
            },
        });
        return res;
    };

    // Seed workspace default folder and custom skill directory via real API
    const wsRes = await apiFetch("/api/settings/workspace", {
        method: "PUT",
        body: JSON.stringify({ path: workspaceDir }),
    });
    expect(wsRes.ok).toBe(true);

    const skillPathRes = await apiFetch("/api/skills/paths", {
        method: "POST",
        body: JSON.stringify({ path: skillsDir }),
    });
    expect(skillPathRes.ok).toBe(true);
    const rescanRes = await apiFetch("/api/skills/rescan", { method: "POST" });
    expect(rescanRes.ok).toBe(true);

    const environment = Object.fromEntries(
        Object.entries(process.env).filter(
            ([key, value]) => value !== undefined && !["ELECTRON_RUN_AS_NODE", "ELECTRON_RENDERER_URL"].includes(key),
        ),
    ) as Record<string, string>;

    let application: Awaited<ReturnType<typeof _electron.launch>> | undefined;
    const pageErrors: string[] = [];
    const consoleErrors: string[] = [];

    try {
        application = await _electron.launch({
            args: [fileURLToPath(new URL("../out/main/index.js", import.meta.url))],
            env: {
                ...environment,
                PEONYAI_HOST_URL: api.baseUrl,
                PEONYAI_HOST_TOKEN: token,
                PEONYAI_DESKTOP_DATA_DIR: desktopDataDir,
            },
        });
        const page = await application.firstWindow();
        page.on("pageerror", (err) => pageErrors.push(err.message));
        page.on("console", (msg) => {
            if (msg.type() === "error") consoleErrors.push(msg.text());
        });

        const composer = page.locator(".composer-box");
        const textarea = composer.getByRole("textbox");
        await expect(textarea).toBeVisible({ timeout: 20_000 });

        // 1. Slash command palette: 7 built-ins (no /agent) + local skill chip
        await textarea.click();
        await textarea.fill("/");
        const palette = page.locator(".slash-popover");
        await expect(palette).toBeVisible();
        await expect(palette.getByText("快捷操作")).toBeVisible();
        await expect(palette.getByText("本机技能")).toBeVisible();
        await expect(palette.getByRole("option", { name: /\/agent\b/ })).toHaveCount(0);
        await expect(palette.getByRole("option", { name: /\/demo-review/ })).toBeVisible();

        // Select local skill via keyboard
        await textarea.fill("/demo");
        await expect(palette.locator(".slash-popover-match")).toHaveText("demo");
        await textarea.press("Enter");
        await expect(palette).toHaveCount(0);
        await expect(composer.locator(".attached-skill-chip")).toContainText("技能: /demo-review");
        await expect(textarea).toHaveValue("");

        // Direct slash command with argument: /mode auto
        await textarea.fill("/mode auto");
        await textarea.press("Enter");
        await expect(composer.getByRole("button", { name: "直接代办", exact: true })).toBeVisible();
        await expect(textarea).toHaveValue("");

        // Remove skill chip
        await composer.locator(".attached-skill-chip button").click();
        await expect(composer.locator(".attached-skill-chip")).toHaveCount(0);

        // 2. @ Mention palette: ignore email, attach workspace file, switch agent
        await textarea.fill("send to user@example.com");
        await expect(palette).toHaveCount(0);

        await textarea.fill("@");
        await expect(palette).toBeVisible();
        await expect(palette.getByText("当前目录文件")).toBeVisible({ timeout: 10_000 });
        await expect(palette.getByText("切换智能体")).toBeVisible();
        await expect(palette.getByRole("option", { name: /app\.ts/ })).toBeVisible();

        await textarea.fill("@src/app");
        await textarea.press("Enter");
        await expect(palette).toHaveCount(0);
        await expect(composer.locator(".attached-chip")).toContainText("app.ts");
        await expect(textarea).toHaveValue("");

        // 3. Skills -> Skill Folders: single primary "添加目录" button
        await page.getByRole("button", { name: "技能和工具", exact: true }).click();
        await page.getByRole("button", { name: "技能目录", exact: true }).click();
        await expect(page.getByRole("button", { name: "添加目录", exact: true })).toBeVisible();
        await expect(page.getByRole("button", { name: "选择目录", exact: true })).toHaveCount(0);
        await expect(page.locator(".path-add-bar")).toHaveCount(0);

        // 4. Settings -> Agents: local CLI path row + real PUT /api/agents/codex/executable
        await page.getByRole("button", { name: "设置", exact: true }).click();
        await page.getByRole("button", { name: "智能体", exact: true }).click();
        await expect(page.locator(".agent-card-path").first()).toBeVisible({ timeout: 10_000 });
        await expect(page.getByRole("button", { name: "指定路径", exact: true }).first()).toBeVisible();

        const setCliRes = await apiFetch("/api/agents/codex/executable", {
            method: "PUT",
            body: JSON.stringify({ path: dummyCliPath }),
        });
        expect(setCliRes.ok).toBe(true);
        const pinnedBody = (await setCliRes.json()) as { customExecutablePath?: string };
        expect(pinnedBody.customExecutablePath).toBe(dummyCliPath);

        const resetCliRes = await apiFetch("/api/agents/codex/executable", {
            method: "PUT",
            body: JSON.stringify({ path: null }),
        });
        expect(resetCliRes.ok).toBe(true);

        // 5. Settings -> System Settings: status, latency, data path, Open folder, live logs from /api/diagnostics/logs
        await page.getByRole("button", { name: "系统设置", exact: true }).click();
        await expect(page.getByRole("heading", { name: "系统设置", exact: true })).toBeVisible();
        await expect(page.getByText("后端服务已连接", { exact: true })).toBeVisible({ timeout: 10_000 });
        await expect(page.locator(".other-meta-pill")).toContainText("ms");
        await expect(page.getByText(api.baseUrl)).toBeVisible();
        await expect(page.getByRole("button", { name: "打开目录", exact: true })).toBeVisible();
        await expect(page.getByRole("button", { name: "复制诊断信息", exact: true })).toBeVisible();

        await page.getByRole("button", { name: "展开日志", exact: true }).click();
        const logsPre = page.locator(".other-logs-pre");
        await expect(logsPre).toBeVisible({ timeout: 10_000 });
        await expect(logsPre).toContainText("Now listening on:");

        expect(pageErrors).toEqual([]);
        expect(consoleErrors).toEqual([]);
    } finally {
        await application?.close();
        api.process.kill("SIGTERM");
        await rm(rootTmp, { recursive: true, force: true });
    }
});
