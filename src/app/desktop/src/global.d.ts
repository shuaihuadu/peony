export interface HostConnection {
  baseUrl: string;
  token: string | null;
}

export type HostLifecycle =
  | { state: "starting" | "ready" | "external" }
  | { state: "failed"; issue: "missingFiles" | "migration" | "hostStartup" }
  | { state: "offline"; issue: "hostExited" };

export interface PeonyAIDesktopApi {
  platform: NodeJS.Platform;
  getAppMetadata: () => Promise<{
    version: string;
    buildNumber: string | null;
    commit: string | null;
  }>;
  getHostConnection: () => Promise<HostConnection | null>;
  getHostLifecycle: () => Promise<HostLifecycle>;
  retryHost: () => Promise<void>;
  getHostLogs?: () => Promise<string[]>;
  getDataDirectory?: () => Promise<string>;
  openDataDirectory?: (preferredPath?: string) => Promise<boolean>;
  setCloseToTray?: (enabled: boolean) => Promise<boolean>;
  notify?: (payload: {
    title: string;
    body: string;
    onlyWhenBackground?: boolean;
  }) => Promise<boolean>;
  checkAppUpdate?: () => Promise<{
    currentVersion: string;
    latestVersion: string | null;
    hasUpdate: boolean;
    releaseUrl: string;
    error?: string;
  }>;
  selectDirectory: (defaultPath?: string) => Promise<string | null>;
  selectFiles: (options?: {
    defaultPath?: string;
    title?: string;
  }) => Promise<string[]>;
  savePastedImage?: (payload: {
    base64: string;
    mimeType: string;
    fileName?: string;
  }) => Promise<string | null>;
  saveTextFile?: (payload: {
    defaultFileName: string;
    content: string;
    title?: string;
    filters?: Array<{ name: string; extensions: string[] }>;
  }) => Promise<string | null>;
  getPathForFile?: (file: File) => string;
  selectPath: (options?: {
    mode?: "file" | "directory" | "any";
    defaultPath?: string;
    title?: string;
  }) => Promise<string | null>;
  openTaskArtifact: (taskId: string, artifactId: string) => Promise<boolean>;
  openExternal: (url: string) => Promise<void>;
  isSecureStorageAvailable: () => Promise<boolean>;
  saveSecret: (key: string, value: string) => Promise<boolean>;
  loadAllSecrets: () => Promise<Record<string, string>>;
  deleteSecret: (key: string) => Promise<boolean>;
}

declare global {
  interface Window {
    peonyai?: PeonyAIDesktopApi;
  }
}

export {};
