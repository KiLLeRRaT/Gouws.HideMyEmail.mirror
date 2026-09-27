import "@testing-library/jest-dom";
import { TextDecoder, TextEncoder } from "util";

// jest-environment-jsdom doesn't expose these; react-router needs them at import time.
Object.assign(globalThis, { TextEncoder, TextDecoder });

// jsdom has no matchMedia; MUI's useMediaQuery and colour-scheme code need it. Default: no
// query matches (desktop layout, light scheme). Tests can override window.matchMedia.
if (!window.matchMedia) {
	Object.defineProperty(window, "matchMedia", {
		writable: true,
		configurable: true,
		value: (query: string): MediaQueryList => ({
			matches: false,
			media: query,
			onchange: null,
			addListener: () => undefined,
			removeListener: () => undefined,
			addEventListener: () => undefined,
			removeEventListener: () => undefined,
			dispatchEvent: () => false
		})
	});
}
