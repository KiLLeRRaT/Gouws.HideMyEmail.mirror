import { createTheme } from "@mui/material/styles";
import { safeGutters, safeInset } from "./utils/safeArea";

/** WCAG 2.5.5 / Apple HIG minimum hit area, in px. */
export const TOUCH_TARGET = 44;

/**
 * Where controls grow to {@link TOUCH_TARGET}: any touch-first device, plus every viewport below
 * `md` (899.95px mirrors MUI's default `breakpoints.down("md")`, where the card layouts apply).
 */
const touchMedia = "@media (pointer: coarse), (max-width: 899.95px)";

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
		MuiButton: {
			defaultProps: { disableElevation: true },
			styleOverrides: { root: { [touchMedia]: { minHeight: TOUCH_TARGET } } }
		},
		MuiIconButton: {
			styleOverrides: {
				root: { [touchMedia]: { minWidth: TOUCH_TARGET, minHeight: TOUCH_TARGET } }
			}
		},
		// Default switch is 58x38. Grow the root and thumb hit area to 64x44 and keep the track
		// (34x14) and thumb travel (20px) exactly as they were, so it looks the same.
		MuiSwitch: {
			styleOverrides: {
				root: { [touchMedia]: { width: 64, height: TOUCH_TARGET, padding: 15 } },
				switchBase: { [touchMedia]: { padding: 12 } }
			}
		},
		// 48 matches MUI's own phone default; this also covers touch tablets at sm+.
		MuiMenuItem: { styleOverrides: { root: { [touchMedia]: { minHeight: 48 } } } },
		// Small fields (the filters) are 40px tall; make them 44 and re-centre the resting label.
		MuiOutlinedInput: {
			styleOverrides: {
				root: {
					[touchMedia]: {
						"&.MuiInputBase-sizeSmall .MuiInputBase-input": {
							paddingTop: "10.5px",
							paddingBottom: "10.5px"
						}
					}
				}
			}
		},
		MuiInputLabel: {
			styleOverrides: {
				root: {
					[touchMedia]: {
						"&.MuiInputLabel-sizeSmall:not(.MuiInputLabel-shrink)": {
							transform: "translate(14px, 11px) scale(1)"
						}
					}
				}
			}
		},
		MuiPaper: { styleOverrides: { rounded: { borderRadius: 14 } } },
		MuiDialog: {
			styleOverrides: {
				paper: { borderRadius: 16 },
				// Edge to edge on phones: square corners, and keep the title and actions clear of the
				// notch, the Dynamic Island and the home indicator.
				paperFullScreen: {
					borderRadius: 0,
					paddingTop: safeInset("top"),
					paddingBottom: safeInset("bottom"),
					...safeGutters(0),
					// MUI's 8px suits a floating dialog; edge to edge the buttons need the page gutter.
					"& .MuiDialogActions-root": { padding: "12px 16px" }
				}
			}
		},
		MuiSnackbar: {
			styleOverrides: {
				anchorOriginBottomCenter: {
					bottom: "calc(8px + env(safe-area-inset-bottom, 0px))",
					left: safeInset("left", 8),
					right: safeInset("right", 8),
					"@media (min-width: 600px)": { bottom: "calc(24px + env(safe-area-inset-bottom, 0px))" }
				}
			}
		}
	}
});
