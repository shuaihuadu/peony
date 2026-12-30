import { type CSSProperties, useState } from "react";
import type { ReasoningEffort } from "../shared/network/host-client";

const REASONING_GRADIENT_STOPS: ReadonlyArray<
    readonly [number, readonly [number, number, number]]
> = [
    [0, [56, 189, 248]],
    [0.38, [99, 102, 241]],
    [0.72, [192, 38, 211]],
    [1, [249, 115, 22]],
];

const reasoningColorAt = (progress: number): string => {
    const clamped = Math.max(0, Math.min(1, progress));
    for (let i = 0; i < REASONING_GRADIENT_STOPS.length - 1; i++) {
        const [p0, c0] = REASONING_GRADIENT_STOPS[i];
        const [p1, c1] = REASONING_GRADIENT_STOPS[i + 1];
        if (clamped <= p1) {
            const ratio = p1 === p0 ? 0 : (clamped - p0) / (p1 - p0);
            const r = Math.round(c0[0] + (c1[0] - c0[0]) * ratio);
            const g = Math.round(c0[1] + (c1[1] - c0[1]) * ratio);
            const b = Math.round(c0[2] + (c1[2] - c0[2]) * ratio);
            return `rgb(${r}, ${g}, ${b})`;
        }
    }
    return "rgb(249, 115, 22)";
};

export interface ReasoningStop {
    value: ReasoningEffort | null;
    label: string;
}

interface ReasoningEffortPopoverProps {
    isOpen: boolean;
    onOpenChange: (open: boolean) => void;
    stops: ReadonlyArray<ReasoningStop>;
    effectiveEffort: ReasoningEffort | null;
    onSelectEffort: (effort: ReasoningEffort | null) => void;
    label: string;
    title: string;
    hints: Record<"default" | ReasoningEffort, string>;
}

export function ReasoningEffortPopover({
    isOpen,
    onOpenChange,
    stops,
    effectiveEffort,
    onSelectEffort,
    label,
    title,
    hints,
}: ReasoningEffortPopoverProps) {
    const [draggingValue, setDraggingValue] = useState<number | null>(null);

    if (stops.length === 0) {
        return null;
    }

    const activeIndex = Math.max(
        0,
        stops.findIndex((stop) => stop.value === effectiveEffort),
    );
    const activeLabel = stops[activeIndex]?.label ?? "";
    const maxIndex = Math.max(1, stops.length - 1);
    const isDragging = draggingValue !== null;
    const sliderValue = draggingValue ?? activeIndex;
    const progress = Math.max(0, Math.min(1, sliderValue / maxIndex));
    const activeColor = reasoningColorAt(progress);
    const isColored =
        effectiveEffort !== null || (isDragging && progress > 0.02);
    const activeHint = hints[effectiveEffort ?? "default"];

    return (
        <div className="popover-anchor" onClick={(e) => e.stopPropagation()}>
            <button
                className={`pill-btn reasoning-trigger-btn ${effectiveEffort ? "is-active" : ""}`}
                type="button"
                aria-expanded={isOpen}
                title={`${title}: ${activeLabel}`}
                style={
                    effectiveEffort
                        ? ({ "--reasoning-color": activeColor } as CSSProperties)
                        : undefined
                }
                onClick={() => {
                    setDraggingValue(null);
                    onOpenChange(!isOpen);
                }}
            >
                <span>{`${label} · ${activeLabel}`}</span>
            </button>
            {isOpen && (
                <div
                    className={`popover popover-right reasoning-popover ${isColored ? "is-active" : ""} ${isDragging ? "is-dragging" : ""}`}
                    style={
                        {
                            "--reasoning-level": String(progress),
                            "--reasoning-color": activeColor,
                        } as CSSProperties
                    }
                >
                    <div className="reasoning-popover-head">
                        <span className="reasoning-popover-title">{title}</span>
                        <div className="reasoning-popover-meta">
                            <span className="reasoning-wave" aria-hidden="true">
                                <i />
                                <i />
                                <i />
                                <i />
                                <i />
                            </span>
                            <span
                                key={activeLabel}
                                className="reasoning-level-badge"
                            >
                                {activeLabel}
                            </span>
                        </div>
                    </div>

                    <div className="reasoning-slider-wrap">
                        <div
                            className="reasoning-slider-glow"
                            aria-hidden="true"
                        />
                        <div
                            className="reasoning-track-bg"
                            aria-hidden="true"
                        >
                            <div className="reasoning-track-fill" />
                            <div className="reasoning-track-thumb" />
                        </div>
                        <input
                            className="reasoning-slider-input"
                            type="range"
                            min={0}
                            max={stops.length - 1}
                            step="any"
                            value={sliderValue}
                            aria-label={title}
                            aria-valuetext={activeLabel}
                            onChange={(e) => {
                                const raw = Number(e.target.value);
                                setDraggingValue(raw);
                                const snapped = Math.round(raw);
                                onSelectEffort(stops[snapped]?.value ?? null);
                            }}
                            onPointerUp={() => setDraggingValue(null)}
                            onPointerCancel={() => setDraggingValue(null)}
                            onBlur={() => setDraggingValue(null)}
                            onKeyDown={(e) => {
                                let nextIndex: number | null = null;
                                if (
                                    e.key === "ArrowRight" ||
                                    e.key === "ArrowUp"
                                ) {
                                    nextIndex = Math.min(
                                        stops.length - 1,
                                        activeIndex + 1,
                                    );
                                } else if (
                                    e.key === "ArrowLeft" ||
                                    e.key === "ArrowDown"
                                ) {
                                    nextIndex = Math.max(0, activeIndex - 1);
                                } else if (e.key === "Home") {
                                    nextIndex = 0;
                                } else if (e.key === "End") {
                                    nextIndex = stops.length - 1;
                                }
                                if (nextIndex !== null) {
                                    e.preventDefault();
                                    setDraggingValue(null);
                                    onSelectEffort(
                                        stops[nextIndex]?.value ?? null,
                                    );
                                }
                            }}
                        />
                    </div>

                    <div className="reasoning-stops">
                        {stops.map((stop, idx) => (
                            <button
                                key={stop.value ?? "default"}
                                type="button"
                                className={`reasoning-stop-btn ${idx === activeIndex ? "selected" : ""} ${idx <= activeIndex && isColored ? "reached" : ""}`}
                                onClick={() => {
                                    setDraggingValue(null);
                                    onSelectEffort(stop.value);
                                }}
                            >
                                <span
                                    className="reasoning-stop-dot"
                                    aria-hidden="true"
                                />
                                <span>{stop.label}</span>
                            </button>
                        ))}
                    </div>

                    <p key={activeHint} className="reasoning-hint">
                        {activeHint}
                    </p>
                </div>
            )}
        </div>
    );
}
