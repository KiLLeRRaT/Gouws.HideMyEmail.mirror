import Dialog, { type DialogProps } from "@mui/material/Dialog";
import { styled } from "@mui/material/styles";
import { useCompactLayout } from "../hooks/useCompactLayout";
import { useVisualViewportBox } from "../hooks/useVisualViewportBox";

export type ResponsiveDialogProps = Omit<DialogProps, "fullWidth" | "slotProps">;

/**
 * The app's only Dialog. Full-screen on phones (see useCompactLayout); `fullScreen` overrides that.
 * While full-screen it tracks the visual viewport, so the actions stay above the iOS keyboard.
 */
export function ResponsiveDialog({ fullScreen, ...props }: ResponsiveDialogProps) {
	const compact = useCompactLayout();
	const isFullScreen = fullScreen ?? compact;
	const box = useVisualViewportBox(isFullScreen && props.open);

	return (
		<Dialog
			{...props}
			fullWidth
			fullScreen={isFullScreen}
			slotProps={{
				paper: {
					style: box
						? { height: box.height, marginTop: box.offsetTop, alignSelf: "flex-start" }
						: undefined
				}
			}}
		/>
	);
}

/**
 * A `<form>` that takes part in the dialog paper's flex column, so DialogContent scrolls and
 * DialogActions stay pinned to the bottom instead of scrolling off with the fields.
 */
export const DialogForm = styled("form")({
	display: "flex",
	flexDirection: "column",
	flex: "1 1 auto",
	minHeight: 0
});
