import { useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import {
  hostClient,
  type ChannelProviderDescriptor,
  type ChannelView,
  type ExecutionMode,
} from "../shared/network/host-client";
import { useAppStore } from "../stores/app-store";

interface ChannelDraft {
  id: string;
  providerType: string;
  name: string;
  enabled: boolean;
  enableBidirectional: boolean;
  defaultAgentId: string;
  defaultFolderId: string;
  executionMode: ExecutionMode;
  allowedUserIdsText: string;
  options: Record<string, string>;
  secrets: Record<string, string>;
  configuredSecretKeys: string[];
}

const copyByLocale = {
  "zh-CN": {
    title: "消息通道",
    subtitle: "连接 Slack 等外部消息平台，推送定时任务结果并支持零公网 IP 双向远程操控智能体与审批。",
    addChannel: "添加消息通道",
    createTitle: "新建消息通道",
    editTitle: "编辑消息通道",
    providerType: "通道类型",
    name: "名称",
    namePlaceholder: "例如：团队 Slack 通道",
    enableChannel: "启用此通道",
    enableBidirectional: "启用双向远程操控（Socket Mode，无需公网 IP）",
    bidirectionalHint: "开启后，白名单内的用户可在私聊或频道 @机器人 直接操控智能体，并接收审批确认按钮。",
    allowedUsers: "允许操控的用户 ID 白名单",
    allowedUsersPlaceholder: "多个用户 ID 用逗号或换行分隔，例如 U01234567",
    allowedUsersHint: "安全默认：留空时仅允许单向通知，拒绝一切外部入站对话指令。",
    defaultAgent: "默认智能体",
    defaultFolder: "默认工作目录",
    useWorkspaceDefault: "使用工作区默认目录",
    executionMode: "远程任务默认权限",
    modeReadOnly: "只读",
    modeAskBeforeEdit: "修改前确认（推荐）",
    modeAuto: "自动执行",
    secretSaved: "已安全保存（留空保持不变）",
    save: "保存",
    cancel: "取消",
    edit: "编辑",
    test: "测试推送",
    testing: "发送中…",
    remove: "移除",
    enabled: "已启用",
    disabled: "已停用",
    empty: "尚未配置消息通道。点击右上角「添加消息通道」接入 Slack。",
    savedToast: "消息通道已保存",
    removedToast: (name: string) => `已移除消息通道「${name}」`,
    testSuccess: (name: string) => `${name}：测试消息已发送`,
    testFailed: (name: string, msg: string) => `${name}：发送失败（${msg}）`,
    nameRequired: "请填写通道名称",
    commandsTitle: "支持的远程指令",
    commandsText: "/new 新开会话 · /agent <名称> 切换智能体 · /stop 停止运行 · /status 查看绑定状态 · /help 帮助",
    status: {
      connected: "已连接",
      connecting: "连接中…",
      outbound_only: "仅推送",
      disabled: "已停用",
      disconnected: "未连接",
      error: "连接异常",
    },
    capOutbound: "消息推送",
    capInbound: "双向对话",
    capApproval: "交互审批",
    capThreads: "线程会话",
  },
  "en-US": {
    title: "Messaging Channels",
    subtitle: "Connect Slack and other messaging platforms to push scheduled task notifications and control agents remotely without a public IP.",
    addChannel: "Add channel",
    createTitle: "New Messaging Channel",
    editTitle: "Edit Messaging Channel",
    providerType: "Provider",
    name: "Name",
    namePlaceholder: "e.g. Team Slack",
    enableChannel: "Enable channel",
    enableBidirectional: "Enable bidirectional control (Socket Mode, no public IP needed)",
    bidirectionalHint: "Allowlisted users can chat with agents in DMs or channel @mentions and approve actions with buttons.",
    allowedUsers: "Allowed external user IDs",
    allowedUsersPlaceholder: "Comma or newline separated user IDs, e.g. U01234567",
    allowedUsersHint: "Safe by default: leave empty for outbound-only mode (all inbound commands are rejected).",
    defaultAgent: "Default agent",
    defaultFolder: "Default working folder",
    useWorkspaceDefault: "Use default workspace folder",
    executionMode: "Remote execution mode",
    modeReadOnly: "Read only",
    modeAskBeforeEdit: "Ask before edit (recommended)",
    modeAuto: "Auto execute",
    secretSaved: "Saved securely (leave blank to keep)",
    save: "Save",
    cancel: "Cancel",
    edit: "Edit",
    test: "Test",
    testing: "Sending…",
    remove: "Remove",
    enabled: "Enabled",
    disabled: "Disabled",
    empty: "No messaging channels configured yet. Click Add channel to connect Slack.",
    savedToast: "Messaging channel saved",
    removedToast: (name: string) => `Removed channel "${name}"`,
    testSuccess: (name: string) => `${name}: test notification sent`,
    testFailed: (name: string, msg: string) => `${name}: failed (${msg})`,
    nameRequired: "Please enter a channel name",
    commandsTitle: "Remote slash commands",
    commandsText: "/new start fresh thread · /agent <id> switch agent · /stop cancel run · /status inspect binding · /help",
    status: {
      connected: "Connected",
      connecting: "Connecting…",
      outbound_only: "Outbound only",
      disabled: "Disabled",
      disconnected: "Disconnected",
      error: "Error",
    },
    capOutbound: "Outbound",
    capInbound: "Bidirectional",
    capApproval: "Approvals",
    capThreads: "Threads",
  },
} as const;

function parseUserIds(raw: string): string[] {
  return raw
    .split(/[\s,;]+/)
    .map((item) => item.trim())
    .filter((item, idx, arr) => item.length > 0 && arr.indexOf(item) === idx);
}

export function ChannelsPanel() {
  const queryClient = useQueryClient();
  const { locale, showToast } = useAppStore();
  const copy = copyByLocale[locale];

  const catalogQuery = useQuery({ queryKey: ["channel-catalog"], queryFn: hostClient.listChannelCatalog });
  const channelsQuery = useQuery({
    queryKey: ["channels"],
    queryFn: hostClient.listChannels,
    refetchInterval: 5000,
  });
  const agentsQuery = useQuery({ queryKey: ["agents"], queryFn: hostClient.listAgents });
  const foldersQuery = useQuery({ queryKey: ["folders"], queryFn: hostClient.listFolders });

  const catalog = catalogQuery.data ?? [];
  const channels = channelsQuery.data ?? [];
  const folders = foldersQuery.data ?? [];
  const availableAgents = [
    ...(agentsQuery.data?.adapters ?? [])
      .filter((a) => a.availability.isAvailable)
      .map((a) => ({
        id: a.descriptor.id === "peony" ? "peony-agent" : a.descriptor.id,
        name: a.descriptor.displayName,
      })),
    ...(agentsQuery.data?.userDefinedAgents ?? []).map((a) => ({ id: a.id, name: a.name })),
  ];

  const [draft, setDraft] = useState<ChannelDraft | null>(null);
  const [saving, setSaving] = useState(false);
  const [testingId, setTestingId] = useState<string | null>(null);

  const openNewDraft = (provider?: ChannelProviderDescriptor) => {
    const selected = provider ?? catalog[0];
    setDraft({
      id: "",
      providerType: selected?.providerType ?? "slack",
      name: selected ? `${selected.displayName}` : "Slack",
      enabled: true,
      enableBidirectional: false,
      defaultAgentId: availableAgents[0]?.id ?? "peony-agent",
      defaultFolderId: "",
      executionMode: "AskBeforeEdit",
      allowedUserIdsText: "",
      options: {},
      secrets: {},
      configuredSecretKeys: [],
    });
  };

  const openEditDraft = (view: ChannelView) => {
    setDraft({
      id: view.config.id,
      providerType: view.config.providerType,
      name: view.config.name,
      enabled: view.config.enabled,
      enableBidirectional: view.config.enableBidirectional,
      defaultAgentId: view.config.defaultAgentId ?? availableAgents[0]?.id ?? "peony-agent",
      defaultFolderId: view.config.defaultFolderId ?? "",
      executionMode: view.config.executionMode,
      allowedUserIdsText: (view.config.allowedUserIds ?? []).join(", "),
      options: { ...(view.config.options ?? {}) },
      secrets: {},
      configuredSecretKeys: view.configuredSecretKeys ?? [],
    });
  };

  const selectedProvider = draft
    ? catalog.find((p) => p.providerType === draft.providerType) ?? catalog[0]
    : undefined;

  const handleSave = async () => {
    if (!draft || saving) return;
    if (!draft.name.trim()) {
      showToast(copy.nameRequired);
      return;
    }

    setSaving(true);
    try {
      const saved = await hostClient.saveChannel({
        id: draft.id || null,
        providerType: draft.providerType,
        name: draft.name.trim(),
        enabled: draft.enabled,
        enableBidirectional: draft.enableBidirectional,
        defaultAgentId: draft.defaultAgentId || null,
        defaultFolderId: draft.defaultFolderId || null,
        executionMode: draft.executionMode,
        allowedUserIds: parseUserIds(draft.allowedUserIdsText),
        options: draft.options,
      });

      const secretUpdates: Record<string, string> = {};
      for (const [fieldKey, value] of Object.entries(draft.secrets)) {
        const trimmed = value.trim();
        if (trimmed) {
          secretUpdates[fieldKey] = trimmed;
          await window.peonyai?.saveSecret?.(`channel:${saved.config.id}:${fieldKey}`, trimmed);
        }
      }

      if (Object.keys(secretUpdates).length > 0) {
        await hostClient.setChannelSecrets(saved.config.id, secretUpdates);
      }

      setDraft(null);
      await queryClient.invalidateQueries({ queryKey: ["channels"] });
      showToast(copy.savedToast);
    } catch (err) {
      showToast(err instanceof Error ? err.message : String(err));
    } finally {
      setSaving(false);
    }
  };

  const handleDelete = async (view: ChannelView) => {
    try {
      await hostClient.deleteChannel(view.config.id);
      const provider = catalog.find((p) => p.providerType === view.config.providerType);
      for (const field of provider?.fields ?? []) {
        if (field.isSecret) {
          await window.peonyai?.deleteSecret?.(`channel:${view.config.id}:${field.key}`);
        }
      }
      await queryClient.invalidateQueries({ queryKey: ["channels"] });
      showToast(copy.removedToast(view.config.name));
    } catch (err) {
      showToast(err instanceof Error ? err.message : String(err));
    }
  };

  const handleTest = async (view: ChannelView) => {
    setTestingId(view.config.id);
    try {
      const result = await hostClient.testChannel(view.config.id);
      showToast(
        result.succeeded
          ? copy.testSuccess(view.config.name)
          : copy.testFailed(view.config.name, result.message),
      );
    } catch (err) {
      showToast(err instanceof Error ? err.message : String(err));
    } finally {
      setTestingId(null);
    }
  };

  const statusText = (state: string) =>
    Object.hasOwn(copy.status, state)
      ? copy.status[state as keyof typeof copy.status]
      : state;

  return (
    <>
      <div className="page-section-head">
        <div>
          <h2>{copy.title}</h2>
          <p>{copy.subtitle}</p>
        </div>
        {!draft && (
          <button
            className="btn-primary"
            type="button"
            disabled={catalog.length === 0}
            onClick={() => openNewDraft()}
          >
            {copy.addChannel}
          </button>
        )}
      </div>

      {draft && (
        <div className="studio-group">
          <div className="section-bar">
            <h3 className="studio-group-title">{draft.id ? copy.editTitle : copy.createTitle}</h3>
            <button className="btn-secondary" type="button" disabled={saving} onClick={() => setDraft(null)}>
              {copy.cancel}
            </button>
          </div>

          <div className="form-grid">
            <div className="form-field">
              <label htmlFor="channel-provider">{copy.providerType}</label>
              <select
                id="channel-provider"
                className="form-select"
                value={draft.providerType}
                disabled={Boolean(draft.id)}
                onChange={(e) => setDraft({ ...draft, providerType: e.target.value })}
              >
                {catalog.map((p) => (
                  <option key={p.providerType} value={p.providerType}>
                    {p.displayName}
                  </option>
                ))}
              </select>
            </div>

            <div className="form-field">
              <label htmlFor="channel-name">{copy.name}</label>
              <input
                id="channel-name"
                className="form-input"
                value={draft.name}
                placeholder={copy.namePlaceholder}
                onChange={(e) => setDraft({ ...draft, name: e.target.value })}
              />
            </div>

            {selectedProvider?.fields.map((field) => {
              const label = locale === "zh-CN" ? field.labelZh : field.labelEn;
              const desc = locale === "zh-CN" ? field.descriptionZh : field.descriptionEn;
              const isConfigured = field.isSecret && draft.configuredSecretKeys.includes(field.key);
              const value = field.isSecret
                ? draft.secrets[field.key] ?? ""
                : draft.options[field.key] ?? "";
              return (
                <div key={field.key} className="form-field" style={{ gridColumn: "1 / -1" }}>
                  <label htmlFor={`channel-field-${field.key}`}>
                    {label}
                    {isConfigured && (
                      <span className="mini-pill" style={{ marginLeft: 8 }}>
                        {copy.secretSaved}
                      </span>
                    )}
                  </label>
                  <input
                    id={`channel-field-${field.key}`}
                    className="form-input"
                    type={field.isSecret ? "password" : "text"}
                    autoComplete="off"
                    value={value}
                    placeholder={isConfigured ? "••••••••" : field.placeholder}
                    onChange={(e) => {
                      const next = e.target.value;
                      if (field.isSecret) {
                        setDraft({ ...draft, secrets: { ...draft.secrets, [field.key]: next } });
                      } else {
                        setDraft({ ...draft, options: { ...draft.options, [field.key]: next } });
                      }
                    }}
                  />
                  {desc && <small className="form-help">{desc}</small>}
                </div>
              );
            })}

            <div className="form-field" style={{ gridColumn: "1 / -1" }}>
              <label className="checkbox-row">
                <input
                  type="checkbox"
                  checked={draft.enabled}
                  onChange={(e) => setDraft({ ...draft, enabled: e.target.checked })}
                />
                <span>{copy.enableChannel}</span>
              </label>
            </div>

            {selectedProvider?.capabilities.supportsInboundCommands && (
              <>
                <div className="form-field" style={{ gridColumn: "1 / -1" }}>
                  <label className="checkbox-row">
                    <input
                      type="checkbox"
                      checked={draft.enableBidirectional}
                      onChange={(e) => setDraft({ ...draft, enableBidirectional: e.target.checked })}
                    />
                    <span>{copy.enableBidirectional}</span>
                  </label>
                  <small className="form-help">{copy.bidirectionalHint}</small>
                </div>

                {draft.enableBidirectional && (
                  <>
                    <div className="form-field" style={{ gridColumn: "1 / -1" }}>
                      <label htmlFor="channel-allowed-users">{copy.allowedUsers}</label>
                      <input
                        id="channel-allowed-users"
                        className="form-input"
                        value={draft.allowedUserIdsText}
                        placeholder={copy.allowedUsersPlaceholder}
                        onChange={(e) => setDraft({ ...draft, allowedUserIdsText: e.target.value })}
                      />
                      <small className="form-help">{copy.allowedUsersHint}</small>
                    </div>

                    <div className="form-field">
                      <label htmlFor="channel-default-agent">{copy.defaultAgent}</label>
                      <select
                        id="channel-default-agent"
                        className="form-select"
                        value={draft.defaultAgentId}
                        onChange={(e) => setDraft({ ...draft, defaultAgentId: e.target.value })}
                      >
                        {availableAgents.map((a) => (
                          <option key={a.id} value={a.id}>
                            {a.name}
                          </option>
                        ))}
                      </select>
                    </div>

                    <div className="form-field">
                      <label htmlFor="channel-execution-mode">{copy.executionMode}</label>
                      <select
                        id="channel-execution-mode"
                        className="form-select"
                        value={draft.executionMode}
                        onChange={(e) => setDraft({ ...draft, executionMode: e.target.value as ExecutionMode })}
                      >
                        <option value="ReadOnly">{copy.modeReadOnly}</option>
                        <option value="AskBeforeEdit">{copy.modeAskBeforeEdit}</option>
                        <option value="Auto">{copy.modeAuto}</option>
                      </select>
                    </div>

                    <div className="form-field" style={{ gridColumn: "1 / -1" }}>
                      <label htmlFor="channel-default-folder">{copy.defaultFolder}</label>
                      <select
                        id="channel-default-folder"
                        className="form-select"
                        value={draft.defaultFolderId}
                        onChange={(e) => setDraft({ ...draft, defaultFolderId: e.target.value })}
                      >
                        <option value="">{copy.useWorkspaceDefault}</option>
                        {folders.map((f) => (
                          <option key={f.id} value={f.id}>
                            {f.name} ({f.path})
                          </option>
                        ))}
                      </select>
                    </div>
                  </>
                )}
              </>
            )}
          </div>

          <div className="profile-actions">
            <button className="btn-primary ms-auto" type="button" disabled={saving} onClick={() => void handleSave()}>
              {copy.save}
            </button>
          </div>
        </div>
      )}

      {channels.length === 0 ? (
        <div className="empty-drawer">{copy.empty}</div>
      ) : (
        channels.map((view) => {
          const provider = catalog.find((p) => p.providerType === view.config.providerType);
          const isHealthy = view.status.state === "connected" || view.status.state === "outbound_only";
          return (
            <div key={view.config.id} className="path-row">
              <div className="path-row-left">
                <div className="schedule-title-row">
                  <strong>{view.config.name}</strong>
                  <span className="mini-pill">{provider?.displayName ?? view.config.providerType}</span>
                  <span className={`badge ${isHealthy ? "badge-added" : "badge-restored"}`}>
                    {statusText(view.status.state)}
                  </span>
                </div>
                <span className="path-code">
                  {view.config.enableBidirectional
                    ? `${copy.capInbound} · ${copy.allowedUsers}: ${view.config.allowedUserIds.length}`
                    : copy.capOutbound}
                  {view.status.message ? ` · ${view.status.message}` : ""}
                </span>
              </div>
              <div className="row-actions">
                <button
                  className="btn-secondary"
                  type="button"
                  disabled={testingId === view.config.id}
                  onClick={() => void handleTest(view)}
                >
                  {testingId === view.config.id ? copy.testing : copy.test}
                </button>
                <button className="btn-secondary" type="button" onClick={() => openEditDraft(view)}>
                  {copy.edit}
                </button>
                <button className="btn-ghost-danger" type="button" onClick={() => void handleDelete(view)}>
                  {copy.remove}
                </button>
              </div>
            </div>
          );
        })
      )}

      <div className="studio-group" style={{ marginTop: 16 }}>
        <h4 style={{ margin: "0 0 6px" }}>{copy.commandsTitle}</h4>
        <p style={{ margin: 0, opacity: 0.8, fontSize: 13 }}>{copy.commandsText}</p>
      </div>
    </>
  );
}
