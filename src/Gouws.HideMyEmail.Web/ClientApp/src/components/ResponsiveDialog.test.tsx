import { act, render, screen } from "@testing-library/react";
import DialogActions from "@mui/material/DialogActions";
import DialogTitle from "@mui/material/DialogTitle";
import { emulatePhoneViewport } from "../testUtils/phoneViewport";
import { ResponsiveDialog } from "./ResponsiveDialog";

/** A stand-in for iOS Safari's visualViewport, which shrinks when the keyboard opens. */
class FakeVisualViewport extends EventTarget {
	height = window.innerHeight;
	offsetTop = 0;
	set(height: number, offsetTop = 0) {
		this.height = height;
		this.offsetTop = offsetTop;
		this.dispatchEvent(new Event("resize"));
	}
}

describe("ResponsiveDialog", () => {
	let restoreViewport: () => void;
	let viewport: FakeVisualViewport;

	beforeEach(() => {
		restoreViewport = () => undefined;
		viewport = new FakeVisualViewport();
		Object.defineProperty(window, "visualViewport", { configurable: true, value: viewport });
	});
	afterEach(() => {
		restoreViewport();
		Object.defineProperty(window, "visualViewport", { configurable: true, value: undefined });
	});

	const renderDialog = () =>
		render(
			<ResponsiveDialog open aria-labelledby="dialog-title">
				<DialogTitle id="dialog-title">Edit</DialogTitle>
				<DialogActions>
					<button type="button">Save</button>
				</DialogActions>
			</ResponsiveDialog>
		);

	it("is a normal centred dialog on desktop and ignores the visual viewport", () => {
		viewport.set(300);
		renderDialog();
		const dialog = screen.getByRole("dialog", { name: "Edit" });
		expect(dialog).not.toHaveClass("MuiDialog-paperFullScreen");
		expect(dialog.style.height).toBe("");
	});

	it("goes full-screen on a phone and shrinks to sit above the on-screen keyboard", () => {
		restoreViewport = emulatePhoneViewport();
		renderDialog();
		const dialog = screen.getByRole("dialog", { name: "Edit" });
		expect(dialog).toHaveClass("MuiDialog-paperFullScreen");
		expect(dialog.style.height).toBe("");

		// Keyboard opens and Safari pans the visual viewport down by 40px.
		act(() => viewport.set(420, 40));
		expect(dialog.style.height).toBe("420px");
		expect(dialog.style.marginTop).toBe("40px");

		// Keyboard closes.
		act(() => viewport.set(window.innerHeight));
		expect(dialog.style.height).toBe("");
	});
});
