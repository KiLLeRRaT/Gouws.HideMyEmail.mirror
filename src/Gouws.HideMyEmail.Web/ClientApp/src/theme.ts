import { createTheme } from "@mui/material/styles";

const systemFont = [
	"-apple-system",
	"BlinkMacSystemFont",
	'"SF Pro Text"',
	'"Segoe UI"',
	"Roboto",
	'"Helvetica Neue"',
	"Arial",
	"sans-serif"
].join(",");

/**
 * Light + dark colour schemes chosen purely by the OS `prefers-color-scheme` media query
 * (`colorSchemeSelector: "media"`), so there is no toggle and no flash of the wrong scheme.
 * Primary blues were picked for >= 4.5:1 against their scheme's paper colour.
 */
export const theme = createTheme({
	cssVariables: { colorSchemeSelector: "media" },
	colorSchemes: {
		light: {
			palette: {
				primary: { main: "#0066cc" },
				background: { default: "#f5f5f7", paper: "#ffffff" }
			}
		},
		dark: {
			palette: {
				primary: { main: "#4da3ff" },
				background: { default: "#000000", paper: "#1c1c1e" }
			}
		}
	},
	shape: { borderRadius: 10 },
	typography: {
		fontFamily: systemFont,
		button: { textTransform: "none", fontWeight: 600 }
	},
	components: {
		MuiButton: { defaultProps: { disableElevation: true } },
		MuiPaper: { styleOverrides: { rounded: { borderRadius: 14 } } },
		MuiDialog: { styleOverrides: { paper: { borderRadius: 16 } } }
	}
});
