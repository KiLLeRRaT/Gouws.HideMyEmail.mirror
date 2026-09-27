import type { ReactNode } from "react";
import type {
	ControllerFieldState,
	ControllerRenderProps,
	FieldPath,
	FieldValues
} from "react-hook-form";

/**
 * `slotProps.htmlInput` for email-address fields: the iOS email keyboard, and no automatic
 * capitalisation, autocorrect or spellcheck (iOS would otherwise type "Admin@…").
 */
export const emailHtmlInput = {
	inputMode: "email",
	autoCapitalize: "none",
	autoCorrect: "off",
	spellCheck: false
} as const;

/**
 * Extra props for every MUI `TextField select`.
 *
 * - `name` lands on the Select's hidden native <input> (Chrome: "A form field element should have
 *   an id or name attribute").
 * - TextField points `<label for>` at the Select's display `<div role="combobox">`, which isn't a
 *   labelable element (Chrome: "Incorrect use of <label for=FORM_ELEMENT>"). The combobox is named
 *   by `aria-labelledby` → the label's id either way, so drop `for`, exactly as MUI's
 *   FormControl + InputLabel + `Select labelId` pattern renders it.
 */
export function selectFieldProps(name: string) {
	return { name, slotProps: { inputLabel: { htmlFor: undefined } } };
}

/**
 * Map a react-hook-form Controller render arg onto MUI TextField props. The ref goes to
 * `inputRef` (the <input>) so RHF can focus the first invalid field, and the error message is
 * rendered as helper text, which MUI wires to the input via aria-describedby + aria-invalid.
 */
export function textFieldProps<T extends FieldValues, N extends FieldPath<T>>(
	field: ControllerRenderProps<T, N>,
	fieldState: ControllerFieldState,
	hint?: ReactNode
) {
	const { ref, ...rest } = field;
	return {
		...rest,
		inputRef: ref,
		error: !!fieldState.error,
		helperText: fieldState.error?.message ?? hint
	};
}
