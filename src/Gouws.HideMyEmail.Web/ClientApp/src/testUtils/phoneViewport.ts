/**
 * Make every `max-width` media query match (a portrait phone) until the returned restore function
 * runs. setupTests' default matchMedia matches nothing, i.e. the desktop layout.
 */
export function emulatePhoneViewport(): () => void {
	const original = window.matchMedia;
	window.matchMedia = ((query: string) => ({
		...original(query),
		matches: query.includes("max-width")
	})) as typeof window.matchMedia;
	return () => {
		window.matchMedia = original;
	};
}
