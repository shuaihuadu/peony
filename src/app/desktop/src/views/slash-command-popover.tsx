import type { ReactNode } from "react";
import {
    Cpu,
    Eraser,
    FolderOpen,
    MessageSquarePlus,
    ShieldCheck,
    Sparkles,
    Square,
    Wand2,
} from "lucide-react";
import {
    ComposerPalettePopover,
    type PaletteItemDescriptor,
} from "./composer-palette-popover";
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
    model: <Cpu size={14} aria-hidden="true" />,
    mode: <ShieldCheck size={14} aria-hidden="true" />,
    effort: <Sparkles size={14} aria-hidden="true" />,
    stop: <Square size={13} aria-hidden="true" />,
};

const GROUP_ORDER: ReadonlyArray<SlashCommandGroup> = ["builtin", "skill"];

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
    const items: PaletteItemDescriptor<SlashCommandItem>[] = commands.map(
        (command) => ({
            id: command.id,
            group: command.group,
            prefix: "/",
            name: command.name,
            description: command.description,
            badge: command.usage,
            icon: command.builtinId ? (
                BUILTIN_ICON[command.builtinId]
            ) : (
                <Wand2 size={14} aria-hidden="true" />
            ),
            accentIcon: command.group === "skill",
            data: command,
        }),
    );

    return (
        <ComposerPalettePopover
            items={items}
            groupOrder={GROUP_ORDER}
            groupLabels={groupLabels}
            query={query}
            selectedIndex={selectedIndex}
            onHoverIndex={onHoverIndex}
            onSelect={onSelect}
            emptyLabel={emptyLabel}
            footerHints={footerHints}
        />
    );
}
