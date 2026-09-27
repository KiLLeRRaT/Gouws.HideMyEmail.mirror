import useMediaQuery from "@mui/material/useMediaQuery";
import { useTheme } from "@mui/material/styles";

/** Phone landscape is wide enough for `sm` but too short for centred dialogs or open filters. */
export const SHORT_VIEWPORT_QUERY = "(max-height: 499.95px)";

/**
 * True on phones: narrower than `sm` (portrait) or shorter than 500px (landscape). Drives the
 * one compact pattern used app-wide: full-screen dialogs, a floating Create button, icon-only
 * Sync and collapsed filters.
 */
export function useCompactLayout(): boolean {
	const theme = useTheme();
	const narrow = useMediaQuery(theme.breakpoints.down("sm"));
	const short = useMediaQuery(SHORT_VIEWPORT_QUERY);
	return narrow || short;
}
