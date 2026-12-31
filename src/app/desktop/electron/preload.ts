import { contextBridge, ipcRenderer, webUtils } from "electron";

const api = {
  platform: process.platform,
    getAppMetadata: () => ipcRenderer.invoke("peonyai:app-metadata"),
    getHostConnection: () => ipcRenderer.invoke("peonyai:host-connection"),
    getHostLifecycle: () => ipcRenderer.invoke("peonyai:host-lifecycle"),
    retryHost: () => ipcRenderer.invoke("peonyai:host-retry"),
    getHostLogs: (): Promise<string[]> => ipcRenderer.invoke("peonyai:host-logs"),
    getDataDirectory: (): Promise<string> => ipcRenderer.invoke("peonyai:data-directory"),
    openDataDirectory: (preferredPath?: string): Promise<boolean> =>
        ipcRenderer.invoke("peonyai:open-data-directory", preferredPath),
    setCloseToTray: (enabled: boolean): Promise<boolean> =>
        ipcRenderer.invoke("peonyai:set-close-to-tray", enabled),
    notify: (payload: {
        title: string;
        body: string;
        onlyWhenBackground?: boolean;
    }): Promise<boolean> => ipcRenderer.invoke("peonyai:notify", payload),
    checkAppUpdate: (): Promise<{
        currentVersion: string;
        latestVersion: string | null;
        hasUpdate: boolean;
        releaseUrl: string;
        error?: string;
    }> => ipcRenderer.invoke("peonyai:check-app-update"),
    selectDirectory: (defaultPath?: string) => ipcRenderer.invoke("peonyai:select-directory", defaultPath),
    selectFiles: (options?: { defaultPath?: string; title?: string }): Promise<string[]> =>
        ipcRenderer.invoke("peonyai:select-files", options),
    savePastedImage: (payload: {
        base64: string;
        mimeType: string;
        fileName?: string;
    }): Promise<string | null> =>
        ipcRenderer.invoke("peonyai:save-pasted-image", payload),
    saveTextFile: (payload: {
        defaultFileName: string;
        content: string;
        title?: string;
        filters?: Array<{ name: string; extensions: string[] }>;
    }): Promise<string | null> =>
        ipcRenderer.invoke("peonyai:save-text-file", payload),
    getPathForFile: (file: File): string => {
        try {
            return webUtils.getPathForFile(file);
        } catch {
            return "";
        }
    },
  selectPath: (options?: {
    mode?: "file" | "directory" | "any";
    defaultPath?: string;
    title?: string;
  }) =>
        ipcRenderer.invoke("peonyai:select-path", options),
    openTaskArtifact: (taskId: string, artifactId: string): Promise<boolean> =>
      ipcRenderer.invoke("peonyai:open-task-artifact", taskId, artifactId),
    openExternal: (url: string) => ipcRenderer.invoke("peonyai:open-external", url),
  isSecureStorageAvailable: () =>
    ipcRenderer.invoke("peonyai:secret-available"),
    saveSecret: (key: string, value: string) => ipcRenderer.invoke("peonyai:secret-save", key, value),
    loadAllSecrets: () => ipcRenderer.invoke("peonyai:secret-load-all"),
    deleteSecret: (key: string) => ipcRenderer.invoke("peonyai:secret-delete", key),
};

contextBridge.exposeInMainWorld("peonyai", api);
