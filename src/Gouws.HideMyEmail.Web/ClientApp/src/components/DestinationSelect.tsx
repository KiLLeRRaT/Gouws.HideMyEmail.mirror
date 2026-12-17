import type { ReactNode, Ref } from "react";
import ListItemText from "@mui/material/ListItemText";
import MenuItem from "@mui/material/MenuItem";
import TextField from "@mui/material/TextField";
import type { DestinationDto } from "../models/api";
import { selectFieldProps } from "../utils/fieldProps";

export interface DestinationSelectProps {
	name: string;
	value: string;
	onChange: (value: string) => void;
	onBlur: () => void;
	inputRef: Ref<HTMLInputElement>;
	destinations: DestinationDto[] | undefined;
	loading: boolean;
	loadError: boolean;
	error?: string;
	/** Keep a current value selectable even if the provider no longer lists it. */
	currentValue?: string;
	label?: string;
	/** Shown when there is no loading, error or "none verified" message to give instead. */
	helperText?: string;
	/** Makes the field optional: adds a first choice with this label and the value "". */
	emptyLabel?: string;
	disabled?: boolean;
}

/**
 * Destination picker. Unverified destinations are listed but disabled, with a hint, because the
 * provider will refuse to forward to them until the owner confirms the verification email.
 */
export function DestinationSelect({
	name,
	value,
	onChange,
	onBlur,
	inputRef,
	destinations,
	loading,
	loadError,
	error,
	currentValue,
	label = "Forward to",
	helperText,
	emptyLabel,
	disabled
}: DestinationSelectProps) {
	const list = destinations ?? [];
	const hasUnverified = list.some((d) => !d.verified);
	const hasVerified = list.some((d) => d.verified);
	const showCurrent = !!currentValue && !list.some((d) => d.email === currentValue);

	const optional = emptyLabel !== undefined;
	const { name: inputName, slotProps } = selectFieldProps(name);

	let hint: ReactNode = helperText;
	if (loadError) {
		hint = "Couldn't load destinations. Close and try again.";
	} else if (loading) {
		hint = "Loading destinations…";
	} else if (!hasVerified && !showCurrent) {
		hint = "No verified destinations yet. Verify an address with your provider first.";
	} else if (hasUnverified && !helperText) {
		hint = "Unverified addresses can't receive mail until they confirm the provider's email.";
	}

	return (
		<TextField
			name={inputName}
			slotProps={
				// The empty choice has visible text, so the label must not sit on top of it.
				optional
					? {
							inputLabel: { ...slotProps.inputLabel, shrink: true },
							select: { displayEmpty: true }
						}
					: slotProps
			}
			select
			label={label}
			value={loading && !showCurrent && !list.some((d) => d.email === value) ? "" : value}
			onChange={(event) => onChange(event.target.value)}
			onBlur={onBlur}
			inputRef={inputRef}
			error={!!error}
			helperText={error ?? hint}
			required={!optional}
			fullWidth
			disabled={disabled || loading}
		>
			{optional ? (
				<MenuItem value="">
					<ListItemText primary={emptyLabel} />
				</MenuItem>
			) : undefined}
			{showCurrent ? (
				<MenuItem value={currentValue}>
					<ListItemText primary={currentValue} secondary="Current destination" />
				</MenuItem>
			) : undefined}
			{list.map((destination) => (
				<MenuItem
					key={destination.email}
					value={destination.email}
					disabled={!destination.verified}
				>
					<ListItemText
						primary={destination.email}
						secondary={destination.verified ? undefined : "Not verified"}
					/>
				</MenuItem>
			))}
		</TextField>
	);
}
