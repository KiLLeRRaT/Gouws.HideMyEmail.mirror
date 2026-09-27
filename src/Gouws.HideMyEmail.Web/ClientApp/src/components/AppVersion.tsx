import Box from "@mui/material/Box";
import Chip from "@mui/material/Chip";
import Typography from "@mui/material/Typography";
import useMediaQuery from "@mui/material/useMediaQuery";
import { useTheme } from "@mui/material/styles";
import { useVersion } from "../hooks/useApiData";
import { visuallyHidden } from "../utils/visuallyHidden";

const environmentAbbreviations: Record<string, string> = {
	development: "DEV",
	staging: "STG"
};

function abbreviate(environment: string): string {
	return (
		environmentAbbreviations[environment.toLowerCase()] ?? environment.slice(0, 3).toUpperCase()
	);
}

/**
 * The header's "v1.0.0" (informational version as a tooltip), plus an environment chip outside
 * production. Renders nothing while loading or on error: it's a nice-to-have, not a status.
 *
 * Screen readers get "Version …" / "Environment: …" as visually hidden text, not `aria-label`:
 * these are plain spans, and ARIA prohibits naming a generic element, so an aria-label there is
 * silently dropped by some screen readers. The short visible text is aria-hidden to avoid a
 * double read.
 */
export function AppVersion() {
	const { data } = useVersion();
	const theme = useTheme();
	// Width, not the compact layout: the header runs out of room below md, landscape phones too.
	const narrow = useMediaQuery(theme.breakpoints.down("md"));
	if (!data) {
		return null;
	}
	const environment = data.isProduction ? "" : data.environment.trim();

	return (
		<Box
			component="span"
			sx={{
				display: "inline-flex",
				alignItems: "center",
				gap: 0.5,
				minWidth: 0,
				overflow: "hidden"
			}}
		>
			<Typography
				component="span"
				variant="caption"
				color="text.secondary"
				sx={{
					fontSize: { xs: "0.6875rem", sm: "0.75rem" },
					lineHeight: 1,
					whiteSpace: "nowrap",
					overflow: "hidden",
					textOverflow: "ellipsis",
					minWidth: 0
				}}
			>
				<span aria-hidden="true" title={data.informationalVersion}>
					v{data.version}
				</span>
				<Box component="span" sx={visuallyHidden}>
					Version {data.informationalVersion}
				</Box>
			</Typography>
			{environment ? (
				<Chip
					size="small"
					color="warning"
					title={environment}
					label={
						<>
							<span aria-hidden="true">{narrow ? abbreviate(environment) : environment}</span>
							<Box component="span" sx={visuallyHidden}>
								Environment: {environment}
							</Box>
						</>
					}
					sx={{
						// TrackIt's `text-dark`: white on warning.main is ~3:1, black is 6.7:1+.
						color: "common.black",
						fontWeight: 600,
						fontSize: { xs: "0.625rem", sm: "0.6875rem" },
						height: 20,
						flexShrink: 0,
						"& .MuiChip-label": { px: 0.75 }
					}}
				/>
			) : undefined}
		</Box>
	);
}
