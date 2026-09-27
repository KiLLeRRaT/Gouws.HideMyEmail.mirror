/**
 * Padding that clears the iPhone notch / Dynamic Island / home indicator. Only non-zero because
 * index.html sets `viewport-fit=cover`; elsewhere `env()` resolves to 0 and the base applies.
 */
export const safeInset = (side: "top" | "right" | "bottom" | "left", basePx = 0) =>
	basePx > 0
		? `max(${basePx}px, env(safe-area-inset-${side}))`
		: `env(safe-area-inset-${side}, 0px)`;

/** Horizontal padding for full-width bars and page content: the gutter or the inset. */
export const safeGutters = (basePx: number) => ({
	paddingLeft: safeInset("left", basePx),
	paddingRight: safeInset("right", basePx)
});
