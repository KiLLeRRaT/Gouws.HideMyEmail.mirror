import { isApiError } from "./client";

/** Best human-readable message for any thrown value. */
export function errorMessage(error: unknown, fallback = "Something went wrong."): string {
	if (isApiError(error)) {
		const { problem } = error;
		if (problem?.detail && problem.title && problem.detail !== problem.title) {
			return `${problem.title}: ${problem.detail}`;
		}
		return problem?.detail || problem?.title || error.message || fallback;
	}
	if (error instanceof Error && error.message) {
		return error.message;
	}
	return fallback;
}

export interface SplitValidationErrors<TField extends string> {
	/** Messages keyed by a known form field. */
	fields: Partial<Record<TField, string>>;
	/** Messages whose key didn't match a field (including the "" / "$" model-level keys). */
	other: string[];
}

/**
 * Split a ValidationProblemDetails `errors` map into per-field and leftover messages. Keys are
 * matched case-insensitively and with any `$.` JSON-path prefix removed, because ASP.NET emits
 * `LocalPart` for model validation and `$.localPart` for JSON binding errors.
 */
export function splitValidationErrors<TField extends string>(
	error: unknown,
	knownFields: readonly TField[]
): SplitValidationErrors<TField> {
	const result: SplitValidationErrors<TField> = { fields: {}, other: [] };
	if (!isApiError(error) || !error.problem?.errors) {
		return result;
	}
	Object.entries(error.problem.errors).forEach(([rawKey, messages]) => {
		const key = rawKey.replace(/^\$\.?/, "").toLowerCase();
		const field = knownFields.find((f) => f.toLowerCase() === key);
		const text = (Array.isArray(messages) ? messages : [String(messages)]).join(" ");
		if (field) {
			result.fields[field] = text;
		} else if (text) {
			result.other.push(text);
		}
	});
	return result;
}
