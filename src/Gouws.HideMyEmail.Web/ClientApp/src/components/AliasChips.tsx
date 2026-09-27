import Chip from "@mui/material/Chip";
import WarningAmberIcon from "@mui/icons-material/WarningAmber";
import type { AliasSource } from "../models/api";

export function SourceChip({ source }: { source: AliasSource }) {
	return (
		<Chip
			size="small"
			variant="outlined"
			label={source}
			color={source === "Imported" ? "secondary" : "default"}
			sx={{ color: "text.primary" }}
		/>
	);
}

/**
 * The rule behind this alias is gone at the provider, so mail isn't routed. Text stays in the
 * primary text colour (warning-orange text fails 4.5:1 on white); the icon and border carry
 * the colour, and the wording carries the meaning.
 */
export function MissingAtProviderChip() {
	return (
		<Chip
			size="small"
			variant="outlined"
			color="warning"
			icon={<WarningAmberIcon />}
			label="Missing at provider"
			sx={{ color: "text.primary" }}
		/>
	);
}
