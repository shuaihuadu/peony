import { type ReactNode, useEffect, useRef } from "react";
import {
    Bot,
    CornerDownLeft,
    Cpu,
    Eraser,
    FolderOpen,
    MessageSquarePlus,
    ShieldCheck,
    Sparkles,
    Square,
    Wand2,
} from "lucide-react";
import type {
    BuiltinSlashCommandId,
    SlashCommandGroup,
    SlashCommandItem,
} from "./slash-commands";

interface SlashCommandPopoverProps {
    commands: ReadonlyArray<SlashCommandItem>;
    query: string;
    selectedIndex: number;
    onHoverIndex: (index: number) => void;
    onSelect: (command: SlashCommandItem) => void;
    groupLabels: Record<SlashCommandGroup, string>;
    emptyLabel: string;
    footerHints: {
        navigate: string;
        select: string;
        close: string;
    };
}

const BUILTIN_ICON: Record<BuiltinSlashCommandId, ReactNode> = {
    new: <MessageSquarePlus size={14} aria-hidden="true" />,
    clear: <Eraser size={14} aria-hidden="true" />,
    folder: <FolderOpen size={14} aria-hidden="true" />,
    agent: <Bot size={14} aria-hidden="true" />,
    model: <Cpu size={14} aria-hidden="true" />,
    mode: <ShieldCheck size={14} aria-hidden="true" />,
    effort: <Sparkles size={14} aria-hidden="true" />,
    stop: <Square size={13} aria-hidden="true" />,
};

const renderHighlightedName = (name: string, query: string): ReactNode => {
    const q = query.trim();
    if (!q) return name;
    const idx = name.toLowerCase().indexOf(q.toLowerCase());
    if (idx < 0) return name;
    return (
        <>
            {name.slice(0, idx)}
            <mark className="slash-popover-match">
                {name.slice(idx, idx + q.length)}
            </mark>
            {name.slice(idx + q.length)}
        </>
    );
};

export function SlashCommandPopover({
    commands,
    query,
    selectedIndex,
    onHoverIndex,
    onSelect,
    groupLabels,
    emptyLabel,
    footerHints,
}: SlashCommandPopoverProps) {
    const activeItemRef = useRef<HTMLButtonElement | null>(null);

    useEffect(() => {
        activeItemRef.current?.scrollIntoView({ block: "nearest" });
    }, [selectedIndex]);

    const grouped: Array<{
        group: SlashCommandGroup;
        entries: Array<{ command: SlashCommandItem; flatIndex: number }>;
    }> = [];

    const groupOrder: SlashCommandGroup[] = ["builtin", "skill"];
    for (const group of groupOrder) {
        const entries: Array<{ command: SlashCommandItem; flatIndex: number }> =
            [];
        commands.forEach((command, flatIndex) => {
            if (command.group === group) {
                entries.push({ command, flatIndex });
            }
        });
        if (entries.length > 0) {
            grouped.push({ group, entries });
        }
    }

    return (
        <div
            className="popover slash-popover"
            role="listbox"
            onMouseDown={(e) => e.preventDefault()}
        >
            <div className="slash-popover-body">
                {grouped.length === 0 ? (
                    <div className="slash-popover-empty">{emptyLabel}</div>
                ) : (
                    grouped.map(({ group, entries }) => (
                        <div key={group} className="slash-popover-group">
                            <div className="slash-popover-group-head">
                                <span className="slash-popover-group-title">
                                    {groupLabels[group]}
                                </span>
                                <span className="slash-popover-group-count">
                                    {entries.length}
                                </span>
                            </div>
                            {entries.map(({ command, flatIndex }) => {
                                const isSelected = flatIndex === selectedIndex;
                                const icon = command.builtinId ? (
                                    BUILTIN_ICON[command.builtinId]
                                ) : (
                                    <Wand2 size={14} aria-hidden="true" />
                                );
                                return (
                                    <button
                                        key={command.id}
                                        ref={isSelected ? activeItemRef : null}
                                        type="button"
                                        role="option"
                                        aria-selected={isSelected}
                                        className={`slash-popover-item ${isSelected ? "selected" : ""}`}
                                        onMouseEnter={() =>
                                            onHoverIndex(flatIndex)
                                        }
                                        onClick={() => onSelect(command)}
                                    >
                                        <span
                                            className={`slash-popover-icon ${command.group === "skill" ? "is-skill" : ""}`}
                                        >
                                            {icon}
                                        </span>
                                        <div className="slash-popover-content">
                                            <div className="slash-popover-item-head">
                                                <span className="slash-popover-cmd">
                                                    <span className="slash-popover-slash">
                                                        /
                                                    </span>
                                                    {renderHighlightedName(
                                                        command.name,
                                                        query,
                                                    )}
                                                </span>
                                                {command.usage && (
                                                    <span className="slash-popover-usage">
                                                        {command.usage}
                                                    </span>
                                                )}
                                            </div>
                                            <span className="slash-popover-desc">
                                                {command.description}
                                            </span>
                                        </div>
                                        <span
                                            className="slash-popover-enter"
                                            aria-hidden="true"
                                        >
                                            <CornerDownLeft size={12} />
                                        </span>
                                    </button>
                                );
                            })}
                        </div>
                    ))
                )}
            </div>

            <div className="slash-popover-footer" aria-hidden="true">
                <span className="slash-popover-hint">
                    <kbd>↑</kbd>
                    <kbd>↓</kbd>
                    {footerHints.navigate}
                </span>
                <span className="slash-popover-hint">
                    <kbd>Enter</kbd>
                    {footerHints.select}
                </span>
                <span className="slash-popover-hint">
                    <kbd>Esc</kbd>
                    {footerHints.close}
                </span>
            </div>
        </div>
    );
}
