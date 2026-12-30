import { type ReactNode, useEffect, useRef } from "react";
import { CornerDownLeft } from "lucide-react";

export interface PaletteItemDescriptor<T> {
    id: string;
    group: string;
    prefix?: string;
    name: string;
    description: string;
    badge?: string;
    icon: ReactNode;
    accentIcon?: boolean;
    data: T;
}

interface ComposerPalettePopoverProps<T> {
    items: ReadonlyArray<PaletteItemDescriptor<T>>;
    groupOrder: ReadonlyArray<string>;
    groupLabels: Record<string, string>;
    query: string;
    selectedIndex: number;
    onHoverIndex: (index: number) => void;
    onSelect: (data: T) => void;
    emptyLabel: string;
    loadingLabel?: string;
    isLoading?: boolean;
    footerHints: {
        navigate: string;
        select: string;
        close: string;
    };
}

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

export function ComposerPalettePopover<T>({
    items,
    groupOrder,
    groupLabels,
    query,
    selectedIndex,
    onHoverIndex,
    onSelect,
    emptyLabel,
    loadingLabel,
    isLoading = false,
    footerHints,
}: ComposerPalettePopoverProps<T>) {
    const activeItemRef = useRef<HTMLButtonElement | null>(null);

    useEffect(() => {
        activeItemRef.current?.scrollIntoView({ block: "nearest" });
    }, [selectedIndex]);

    const grouped: Array<{
        group: string;
        entries: Array<{ item: PaletteItemDescriptor<T>; flatIndex: number }>;
    }> = [];

    for (const group of groupOrder) {
        const entries: Array<{
            item: PaletteItemDescriptor<T>;
            flatIndex: number;
        }> = [];
        items.forEach((item, flatIndex) => {
            if (item.group === group) {
                entries.push({ item, flatIndex });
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
                {isLoading && grouped.length === 0 && loadingLabel ? (
                    <div className="model-popover-loading" role="status">
                        <span
                            className="model-popover-spinner"
                            aria-hidden="true"
                        />
                        <span>{loadingLabel}</span>
                    </div>
                ) : grouped.length === 0 ? (
                    <div className="slash-popover-empty">{emptyLabel}</div>
                ) : (
                    grouped.map(({ group, entries }) => (
                        <div key={group} className="slash-popover-group">
                            <div className="slash-popover-group-head">
                                <span className="slash-popover-group-title">
                                    {groupLabels[group] ?? group}
                                </span>
                                <span className="slash-popover-group-count">
                                    {entries.length}
                                </span>
                            </div>
                            {entries.map(({ item, flatIndex }) => {
                                const isSelected = flatIndex === selectedIndex;
                                return (
                                    <button
                                        key={item.id}
                                        ref={isSelected ? activeItemRef : null}
                                        type="button"
                                        role="option"
                                        aria-selected={isSelected}
                                        className={`slash-popover-item ${isSelected ? "selected" : ""}`}
                                        onMouseEnter={() =>
                                            onHoverIndex(flatIndex)
                                        }
                                        onClick={() => onSelect(item.data)}
                                    >
                                        <span
                                            className={`slash-popover-icon ${item.accentIcon ? "is-skill" : ""}`}
                                        >
                                            {item.icon}
                                        </span>
                                        <div className="slash-popover-content">
                                            <div className="slash-popover-item-head">
                                                <span className="slash-popover-cmd">
                                                    {item.prefix && (
                                                        <span className="slash-popover-slash">
                                                            {item.prefix}
                                                        </span>
                                                    )}
                                                    {renderHighlightedName(
                                                        item.name,
                                                        query,
                                                    )}
                                                </span>
                                                {item.badge && (
                                                    <span className="slash-popover-usage">
                                                        {item.badge}
                                                    </span>
                                                )}
                                            </div>
                                            <span className="slash-popover-desc">
                                                {item.description}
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
