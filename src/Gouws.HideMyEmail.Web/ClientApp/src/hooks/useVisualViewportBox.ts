import { useCallback, useSyncExternalStore } from "react";

export interface ViewportBox {
	height: number;
	offsetTop: number;
}

const readKey = (): string => {
	const vv = typeof window === "undefined" ? undefined : window.visualViewport;
	if (!vv || vv.height >= window.innerHeight - 1) {
		return "";
	}
	return `${Math.round(vv.height)}:${Math.round(vv.offsetTop)}`;
};

/**
 * The part of the layout viewport the user can actually see, or `null` when that's all of it.
 *
 * iOS Safari doesn't shrink the layout viewport (or `100dvh`) for the on-screen keyboard; it only
 * shrinks `window.visualViewport`. A full-screen dialog sized to this box keeps its actions just
 * above the keyboard instead of underneath it. Chromium's device emulation has no on-screen
 * keyboard, so this is unit-tested with a fake `visualViewport` rather than end-to-end.
 */
export function useVisualViewportBox(enabled: boolean): ViewportBox | null {
	const subscribe = useCallback(
		(onChange: () => void) => {
			const vv = window.visualViewport;
			if (!enabled || !vv) {
				return () => undefined;
			}
			vv.addEventListener("resize", onChange);
			vv.addEventListener("scroll", onChange);
			return () => {
				vv.removeEventListener("resize", onChange);
				vv.removeEventListener("scroll", onChange);
			};
		},
		[enabled]
	);
	const key = useSyncExternalStore(
		subscribe,
		() => (enabled ? readKey() : ""),
		() => ""
	);
	if (!key) {
		return null;
	}
	const [height, offsetTop] = key.split(":").map(Number);
	return { height: height ?? 0, offsetTop: offsetTop ?? 0 };
}
