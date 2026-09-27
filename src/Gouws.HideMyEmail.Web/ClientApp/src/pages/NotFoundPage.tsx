import Button from "@mui/material/Button";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import { Link as RouterLink } from "react-router-dom";

export function NotFoundPage() {
	return (
		<Stack spacing={2} sx={{ alignItems: "flex-start", py: 4 }}>
			<Typography variant="h5" component="h1">
				Page not found
			</Typography>
			<Typography color="text.secondary">That page doesn&apos;t exist.</Typography>
			<Button component={RouterLink} to="/" variant="contained">
				Back to aliases
			</Button>
		</Stack>
	);
}
