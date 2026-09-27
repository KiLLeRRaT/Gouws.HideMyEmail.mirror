import { useState } from "react";
import IconButton from "@mui/material/IconButton";
import InputAdornment from "@mui/material/InputAdornment";
import TextField, { type TextFieldProps } from "@mui/material/TextField";
import Visibility from "@mui/icons-material/Visibility";
import VisibilityOff from "@mui/icons-material/VisibilityOff";

/** A password TextField with a show/hide toggle. The toggle has its own accessible name. */
export function PasswordField(props: Omit<TextFieldProps, "type">) {
	const [visible, setVisible] = useState(false);
	const fieldLabel = typeof props.label === "string" ? props.label.toLowerCase() : "password";

	return (
		<TextField
			{...props}
			type={visible ? "text" : "password"}
			slotProps={{
				...props.slotProps,
				// Also applies while "Show password" turns it into a text field: iOS would otherwise
				// capitalise and autocorrect what you type.
				htmlInput: { autoCapitalize: "none", autoCorrect: "off", spellCheck: false },
				input: {
					endAdornment: (
						<InputAdornment position="end">
							<IconButton
								aria-label={visible ? `Hide ${fieldLabel}` : `Show ${fieldLabel}`}
								aria-pressed={visible}
								onClick={() => setVisible((v) => !v)}
								edge="end"
							>
								{visible ? <VisibilityOff /> : <Visibility />}
							</IconButton>
						</InputAdornment>
					)
				}
			}}
		/>
	);
}
