const dateFormat = new Intl.DateTimeFormat(undefined, { dateStyle: "medium" });
const dateTimeFormat = new Intl.DateTimeFormat(undefined, {
	dateStyle: "medium",
	timeStyle: "short"
});

function parse(iso: string | null | undefined): Date | null {
	if (!iso) {
		return null;
	}
	const date = new Date(iso);
	return Number.isNaN(date.getTime()) ? null : date;
}

export function formatDate(iso: string | null | undefined): string {
	const date = parse(iso);
	return date ? dateFormat.format(date) : "—";
}

export function formatDateTime(iso: string | null | undefined): string {
	const date = parse(iso);
	return date ? dateTimeFormat.format(date) : "Never";
}
