interface AgentIconProps {
  agentId: string;
  displayName: string;
  accentColor: string;
  size?: number;
  decorative?: boolean;
}

const OFFICIAL_ICON_PATHS: Record<string, string> = {
  peony: "./logo.svg",
  "peony-agent": "./logo.svg",
  "claude-code": "./icons/agents/claude-code.svg",
  codex: "./icons/agents/codex.svg",
  "github-copilot": "./icons/agents/github-copilot.svg",
  antigravity: "./icons/agents/antigravity.svg",
  "pi-agent": "./icons/agents/pi-agent.svg",
  acp: "./icons/agents/acp.png",
};

const initialsOf = (name: string, compact: boolean): string => {
  const trimmed = name.trim();
  if (!trimmed) return "P";
  if (compact) return trimmed.slice(0, 1).toUpperCase();
  return /^[a-zA-Z]/.test(trimmed) ? trimmed.slice(0, 2).toUpperCase() : trimmed.slice(0, 1);
};

export function AgentIcon({
  agentId,
  displayName,
  accentColor,
  size = 38,
  decorative = false,
}: AgentIconProps) {
  const iconSrc = OFFICIAL_ICON_PATHS[agentId.toLowerCase()];
  const compact = size <= 24;
  const borderRadius = compact ? Math.max(4, Math.round(size * 0.28)) : 11;

  if (iconSrc) {
    const imgSize = Math.round(size * (compact ? 0.78 : 0.66));
    return (
      <span
        className="agent-badge-avatar agent-brand-icon"
        aria-hidden={decorative || undefined}
        style={{
          width: size,
          height: size,
          borderRadius,
          background: "#ffffff",
          border: "1px solid var(--border)",
        }}
        title={decorative ? undefined : displayName}
      >
        <img
          src={iconSrc}
          alt={decorative ? "" : displayName}
          style={{ width: imgSize, height: imgSize, objectFit: "contain", display: "block" }}
        />
      </span>
    );
  }

  return (
    <span
      className="agent-badge-avatar"
      aria-hidden={decorative || undefined}
      style={{
        width: size,
        height: size,
        borderRadius,
        fontSize: compact ? Math.max(9, Math.round(size * 0.56)) : 15,
        background: accentColor,
      }}
      title={decorative ? undefined : displayName}
    >
      {initialsOf(displayName, compact)}
    </span>
  );
}
