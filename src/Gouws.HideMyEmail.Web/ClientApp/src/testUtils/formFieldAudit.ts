const LABELABLE = new Set(["BUTTON", "INPUT", "METER", "OUTPUT", "PROGRESS", "SELECT", "TEXTAREA"]);

/**
 * The two Chrome DevTools "Issues" checks for forms, run over the live DOM:
 * - "A form field element should have an id or name attribute"
 * - "Incorrect use of <label for=FORM_ELEMENT>" (the `for` target isn't a labelable element)
 * Returns a readable description of each offender, so an assertion failure names it.
 */
export function formFieldIssues(root: ParentNode = document): string[] {
	const issues: string[] = [];
	root.querySelectorAll("input, select, textarea").forEach((field) => {
		// MUI multiline TextField renders a hidden, read-only "shadow" textarea only to measure
		// height; it's not a form field and MUI exposes no way to name it.
		const isAutosizeShadow =
			field.tagName === "TEXTAREA" &&
			field.getAttribute("aria-hidden") === "true" &&
			field.hasAttribute("readonly") &&
			field.getAttribute("tabindex") === "-1";
		if (!isAutosizeShadow && !field.id && !field.getAttribute("name")) {
			issues.push(`field without id or name: ${field.outerHTML}`);
		}
	});
	root.querySelectorAll("label[for]").forEach((label) => {
		const target = document.getElementById(label.getAttribute("for") ?? "");
		if (!target || !LABELABLE.has(target.tagName)) {
			issues.push(
				`label "${label.textContent}" for=${label.getAttribute("for")} → ${target?.tagName ?? "nothing"}`
			);
		}
	});
	return issues;
}
