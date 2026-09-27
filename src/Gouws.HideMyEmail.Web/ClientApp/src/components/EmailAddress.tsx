import { Fragment } from "react";

/**
 * Browsers already treat `<wbr>` as inline. jsdom doesn't, and dom-accessibility-api puts a space
 * around any non-inline child, so without this the accessible name becomes "a. b @c. d".
 */
const wbrStyle = { display: "inline" } as const;

/** Split after each "." and before "@": `a.b@c.d` -> ["a.", "b", "@c.", "d"]. */
export function addressSegments(address: string): string[] {
	const segments: string[] = [];
	let current = "";
	for (const ch of address) {
		if (ch === "@" && current) {
			segments.push(current);
			current = "";
		}
		current += ch;
		if (ch === ".") {
			segments.push(current);
			current = "";
		}
	}
	if (current) {
		segments.push(current);
	}
	return segments;
}

/**
 * An email address with `<wbr>` break opportunities after dots and before the @, so a long one
 * wraps as `something.long.word.123@` / `mail.example.org` rather than mid-word. `<wbr>` adds no
 * text, so the accessible name, copy/paste and text matching all still see the plain address.
 * Pair it with `overflowWrap: "anywhere"` for a single segment that is still too long.
 * Safe on prose that merely contains an address (e.g. a snackbar message): it only adds break
 * opportunities, never breaks.
 */
export function EmailAddress({ address }: { address: string }) {
	return (
		<>
			{addressSegments(address).map((segment, i) => (
				<Fragment key={i}>
					{i > 0 ? <wbr style={wbrStyle} /> : undefined}
					{segment}
				</Fragment>
			))}
		</>
	);
}
