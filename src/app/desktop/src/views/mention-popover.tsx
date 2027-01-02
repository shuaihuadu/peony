import { FileText } from "lucide-react";
import { AgentIcon } from "../components/agent-icon";
import {
    ComposerPalettePopover,
    type PaletteItemDescriptor,
} from "./composer-palette-popover";
import type { MentionGroup, MentionItem } from "./mention-items";

interface MentionPopoverProps {
    items: ReadonlyArray<MentionItem>;
    query: string;
    selectedIndex: number;
    onHoverIndex: (index: number) => void;
    onSelect: (item: MentionItem) => void;
    groupLabels: Record<MentionGroup, string>;
    activeBadgeLabel: string;
    emptyLabel: string;
    loadingLabel: string;
    isLoading: boolean;
    footerHints: {
        navigate: string;
        select: string;
        close: string;
    };
}

const GROUP_ORDER: ReadonlyArray<MentionGroup> = ["file", "agent"];

export function MentionPopover({
    items,
    query,
    selectedIndex,
    onHoverIndex,
    onSelect,
    groupLabels,
    activeBadgeLabel,
    emptyLabel,
    loadingLabel,
    isLoading,
    footerHints,
}: MentionPopoverProps) {
    const descriptors: PaletteItemDescriptor<MentionItem>[] = items.map(
        (item) => ({
            id: item.id,
            group: item.group,
            prefix: item.group === "agent" ? "@" : undefined,
            name: item.name,
            description: item.description,
            badge: item.badge === "active" ? activeBadgeLabel : undefined,
            icon: item.agent ? (
                <AgentIcon
                    agentId={item.agent.id}
                    displayName={item.agent.name}
                    accentColor={item.agent.color}
                    size={16}
                    decorative
                />
            ) : (
                <FileText size={14} aria-hidden="true" />
            ),
            accentIcon: false,
            data: item,
        }),
    );

    return (
        <ComposerPalettePopover
            items={descriptors}
            groupOrder={GROUP_ORDER}
            groupLabels={groupLabels}
            query={query}
            selectedIndex={selectedIndex}
            onHoverIndex={onHoverIndex}
            onSelect={onSelect}
            emptyLabel={emptyLabel}
            loadingLabel={loadingLabel}
            isLoading={isLoading}
            footerHints={footerHints}
        />
    );
}
