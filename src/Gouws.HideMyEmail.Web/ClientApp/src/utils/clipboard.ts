/**
 * Copy `text` to the clipboard. Returns whether it worked.
 *
 * `navigator.clipboard` only exists in a secure context (HTTPS or localhost), so on plain-http DEV
 * it's undefined; it can also reject (permission denied). Either way, fall back to the legacy
 * select-and-`execCommand("copy")`, which still runs inside a click handler.
 *
 * `anchor` is where the temporary textarea is inserted: next to the clicked control, so a MUI
 * Dialog's focus trap doesn't yank focus (and the selection) back before the copy runs.
 */
export async function copyText(text: string, anchor?: HTMLElement | null): Promise<boolean> {
	if (navigator.clipboard?.writeText) {
		try {
			await navigator.clipboard.writeText(text);
			return true;
		} catch {
			// Fall through to the legacy path.
		}
	}
	return legacyCopy(text, anchor);
}

function legacyCopy(text: string, anchor?: HTMLElement | null): boolean {
	if (typeof document.execCommand !== "function") {
		return false;
	}
	const previousFocus =
		document.activeElement instanceof HTMLElement ? document.activeElement : null;
	const textarea = document.createElement("textarea");
	textarea.value = text;
	// readonly: no on-screen keyboard on touch devices. Off-screen and hidden from AT: it only
	// exists for the few milliseconds the copy takes.
	textarea.readOnly = true;
	textarea.tabIndex = -1;
	textarea.setAttribute("aria-hidden", "true");
	Object.assign(textarea.style, {
		position: "fixed",
		top: "0",
		left: "-9999px",
		width: "1px",
		height: "1px",
		opacity: "0",
		pointerEvents: "none"
	});
	(anchor?.parentElement ?? document.body).appendChild(textarea);
	try {
		textarea.focus({ preventScroll: true });
		textarea.select();
		textarea.setSelectionRange(0, text.length); // iOS ignores select() on its own.
		return document.execCommand("copy");
	} catch {
		return false;
	} finally {
		textarea.remove();
		previousFocus?.focus({ preventScroll: true });
	}
}
