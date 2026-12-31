import { useEffect, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Search } from "lucide-react";
import { GlobalSearchModal } from "./components/global-search-modal";
import { NoticeBar } from "./components/notice-bar";
import { resources } from "./shared/i18n/resources";
import { hostClient } from "./shared/network/host-client";
import { useLocalService } from "./shared/network/use-local-service";
import { useAppStore, type GlobalNotice, type PrimaryView } from "./stores/app-store";
import { HomeView } from "./views/home-view";
import { SchedulesView } from "./views/schedules-view";
import { SettingsView } from "./views/settings-view";
import { SkillsView } from "./views/skills-view";

const initialsOf = (name?: string): string => {
  const trimmed = (name ?? "P").trim();
  if (!trimmed) return "P";
  return /^[a-zA-Z]/.test(trimmed) ? trimmed.slice(0, 2).toUpperCase() : trimmed.slice(0, 1);
};

export function App() {
  const {
    locale,
    toggleLocale,
    toggleTheme,
    activeView,
    setActiveView,
    setSettingsSection,
    toastMessage,
    notices,
    removeNotice,
  } = useAppStore();

  const t = resources[locale];
  const [searchOpen, setSearchOpen] = useState(false);
  const service = useLocalService();
  const serviceOnline = service.state === "online";
  const queryClient = useQueryClient();
  const profilesQuery = useQuery({ queryKey: ["profiles"], queryFn: hostClient.listProfiles });
  const activeProfile = (profilesQuery.data ?? []).find((p) => p.isActive) ?? profilesQuery.data?.[0];

  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === "k") {
        event.preventDefault();
        setSearchOpen((prev) => !prev);
      }
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, []);

  useEffect(() => {
    if (!serviceOnline) return;
    let active = true;
    const syncSecrets = async () => {
      try {
        const secrets = await window.peonyai?.loadAllSecrets?.() ?? {};
        const channelSecretsByChannel = new Map<string, Record<string, string>>();
        for (const [key, value] of Object.entries(secrets)) {
          if (!active || !value) continue;
          if (key.startsWith("model:")) {
            const providerId = key.slice("model:".length);
            await hostClient.setModelSecret(providerId, value);
          } else if (key.startsWith("channel:")) {
            const rest = key.slice("channel:".length);
            const sep = rest.indexOf(":");
            if (sep > 0 && sep < rest.length - 1) {
              const channelId = rest.slice(0, sep);
              const fieldKey = rest.slice(sep + 1);
              const bucket = channelSecretsByChannel.get(channelId) ?? {};
              bucket[fieldKey] = value;
              channelSecretsByChannel.set(channelId, bucket);
            }
          }
        }
        for (const [channelId, bucket] of channelSecretsByChannel.entries()) {
          if (active) {
            await hostClient.setChannelSecrets(channelId, bucket);
          }
        }
      } catch {
        // A secret sync failure must not block recovery of workspace data.
      } finally {
        if (active) void queryClient.invalidateQueries({ predicate: (query) => query.queryKey[0] !== "local-service" });
      }
    };
    void syncSecrets();
    return () => { active = false; };
  }, [queryClient, serviceOnline]);

  const openDiagnostics = () => {
    setSettingsSection("connection");
    setActiveView("settings");
  };
  const serviceNotice: GlobalNotice | null = service.state === "online" || service.state === "checking" ? null : {
    id: "local-service",
    message: t.connection[service.state],
    warning: service.state === "offline" || service.state === "failed",
    actions: service.state === "offline" || service.state === "failed" ? [
      { label: t.connection.retry, onSelect: () => service.retry(), disabled: service.retrying },
      { label: t.connection.diagnostics, onSelect: openDiagnostics },
    ] : [],
  };

  const navItems: Array<{ id: PrimaryView; title: string; icon: React.ReactNode }> = [
    {
      id: "home",
      title: t.rail.home,
      icon: (
        <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round">
          <path d="M3 10.5L12 3l9 7.5" />
          <path d="M5 9.5V20a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1V9.5" />
        </svg>
      ),
    },
    {
      id: "skills",
      title: t.rail.skills,
      icon: (
        <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round">
          <path d="M14.7 6.3a1 1 0 0 0 0 1.4l1.6 1.6a1 1 0 0 0 1.4 0l3.77-3.77a6 6 0 0 1-7.94 7.94l-6.91 6.91a2.12 2.12 0 0 1-3-3l6.91-6.91a6 6 0 0 1 7.94-7.94l-3.76 3.76z" />
        </svg>
      ),
    },
    {
      id: "schedules",
      title: t.rail.schedules,
      icon: (
        <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round">
          <circle cx="12" cy="12" r="9" />
          <polyline points="12 7 12 12 15.5 14" />
        </svg>
      ),
    },
    {
      id: "settings",
      title: t.rail.settings,
      icon: (
        <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round">
          <circle cx="12" cy="12" r="3" />
          <path d="M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 1 1-2.83 2.83l-.06-.06a1.65 1.65 0 0 0-1.82-.33 1.65 1.65 0 0 0-1 1.51V21a2 2 0 1 1-4 0v-.09a1.65 1.65 0 0 0-1-1.51 1.65 1.65 0 0 0-1.82.33l-.06.06a2 2 0 1 1-2.83-2.83l.06-.06a1.65 1.65 0 0 0 .33-1.82 1.65 1.65 0 0 0-1.51-1H3a2 2 0 1 1 0-4h.09a1.65 1.65 0 0 0 1.51-1 1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 1 1 2.83-2.83l.06.06a1.65 1.65 0 0 0 1.82.33h.01a1.65 1.65 0 0 0 .99-1.51V3a2 2 0 1 1 4 0v.09a1.65 1.65 0 0 0 1 1.51h.01a1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 1 1 2.83 2.83l-.06.06a1.65 1.65 0 0 0-.33 1.82v.01a1.65 1.65 0 0 0 1.51.99H21a2 2 0 1 1 0 4h-.09a1.65 1.65 0 0 0-1.51 1z" />
        </svg>
      ),
    },
  ];

  return (
    <div className="app-root">
      <nav className="icon-rail" aria-label="Main navigation">
        <div className="rail-top">
          <button
            className="rail-brand"
            type="button"
            title="Peony"
            onClick={() => setActiveView("home")}
          >
            <img src="./logo.svg" alt="Peony" width="32" height="32" />
          </button>
        </div>

        <div className="rail-nav">
          {navItems.map((item) => (
            <button
              key={item.id}
              className={`rail-item ${activeView === item.id ? "active" : ""}`}
              type="button"
              title={item.title}
              aria-label={item.title}
              onClick={() => setActiveView(item.id)}
            >
              {item.icon}
            </button>
          ))}
        </div>

        <div className="rail-bottom">
          <button
            className="rail-item"
            type="button"
            title={locale === "zh-CN" ? "全局搜索 (⌘K)" : "Search (⌘K)"}
            aria-label={locale === "zh-CN" ? "全局搜索" : "Search"}
            onClick={() => setSearchOpen(true)}
          >
            <Search size={17} aria-hidden="true" />
          </button>
          <button
            className="rail-item rail-lang"
            type="button"
            title={t.rail.toggleLanguage}
            aria-label={t.rail.toggleLanguage}
            onClick={toggleLocale}
          >
            {locale === "zh-CN" ? "EN" : "中"}
          </button>
          <button
            className="rail-item"
            type="button"
            title={t.rail.toggleTheme}
            aria-label={t.rail.toggleTheme}
            onClick={toggleTheme}
          >
            <svg width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8">
              <path d="M21 12.79A9 9 0 1 1 11.21 3 7 7 0 0 0 21 12.79z" />
            </svg>
          </button>
          <button
            className="rail-avatar-btn"
            type="button"
            title={activeProfile ? `${activeProfile.name} · ${activeProfile.role}` : t.rail.profile}
            onClick={() => {
              setActiveView("settings");
              setSettingsSection("profile");
            }}
          >
            <span className="user-avatar">{initialsOf(activeProfile?.name)}</span>
          </button>
        </div>
      </nav>

      <div className="app-main">
        {(serviceNotice ? [serviceNotice, ...notices] : notices).map((notice) => (
          <NoticeBar key={notice.id} notice={notice} closeLabel={t.connection.closeNotice} onClose={() => removeNotice(notice.id)} />
        ))}
        <div className="app-surface">
          {activeView === "home" && <HomeView />}
          {activeView === "skills" && <SkillsView />}
          {activeView === "schedules" && <SchedulesView />}
          {activeView === "settings" && <SettingsView service={service} />}
        </div>
      </div>

      <GlobalSearchModal open={searchOpen} onClose={() => setSearchOpen(false)} />

      {toastMessage && (
        <div className="toast" role="status" aria-live="polite">
          {toastMessage}
        </div>
      )}
    </div>
  );
}
