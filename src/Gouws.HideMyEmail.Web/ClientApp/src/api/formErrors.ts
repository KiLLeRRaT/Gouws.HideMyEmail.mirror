import type { FieldValues, Path, UseFormSetError } from "react-hook-form";
import { isApiError } from "./client";
import { errorMessage, splitValidationErrors } from "./problem";

/**
 * Push a 400 ValidationProblemDetails onto the form: matching keys become field errors (focused
 * via react-hook-form), the rest are returned for a form-level alert. `aliases` maps server keys
 * that don't match a field name (e.g. `domain` → `target`).
 */
export function applyServerErrors<T extends FieldValues>(
	error: unknown,
	fields: readonly Path<T>[],
	setError: UseFormSetError<T>,
	aliases: Record<string, Path<T>> = {}
): string[] {
	const allKeys = [...fields, ...Object.keys(aliases)] as string[];
	const split = splitValidationErrors(error, allKeys);
	// Focus the first server-rejected field, as the 409/403 branches and client validation do.
	Object.entries(split.fields).forEach(([key, message], index) => {
		const field = (aliases[key] ?? key) as Path<T>;
		setError(field, { type: "server", message: String(message) }, { shouldFocus: index === 0 });
	});
	const other = [...split.other];
	const anyField = Object.keys(split.fields).length > 0;
	if (!anyField && other.length === 0) {
		other.push(errorMessage(error));
	} else if (other.length > 0 && isApiError(error) && error.problem?.title) {
		other.unshift(error.problem.title);
	}
	return other;
}
