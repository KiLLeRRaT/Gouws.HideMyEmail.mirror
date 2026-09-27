import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { CopyAddressButton } from "./CopyAddressButton";
import { NotificationProvider } from "./NotificationProvider";

const ADDRESS = "copy.me.1@example.test";

function setup() {
	// userEvent.setup() installs its own navigator.clipboard stub, so override it afterwards.
	const user = userEvent.setup();
	render(
		<NotificationProvider>
			<CopyAddressButton address={ADDRESS} />
		</NotificationProvider>
	);
	return { user, button: screen.getByRole("button", { name: `Copy ${ADDRESS}` }) };
}

function setClipboard(value: Partial<Clipboard> | undefined) {
	Object.defineProperty(navigator, "clipboard", { value, configurable: true, writable: true });
}

/** jsdom has no execCommand; install one that records what was selected when "copy" ran. */
function installExecCommand(result: boolean) {
	const seen: { command: string; selected: string; readOnly: boolean }[] = [];
	const execCommand = jest.fn((command: string) => {
		const active = document.activeElement as HTMLTextAreaElement;
		seen.push({
			command,
			selected: active.value.slice(active.selectionStart, active.selectionEnd),
			readOnly: active.readOnly
		});
		return result;
	});
	Object.defineProperty(document, "execCommand", {
		value: execCommand,
		configurable: true,
		writable: true
	});
	return { execCommand, seen };
}

afterEach(() => {
	Reflect.deleteProperty(document, "execCommand");
});

describe("CopyAddressButton", () => {
	it("uses the async Clipboard API when it's available", async () => {
		const { user, button } = setup();
		const writeText = jest.fn().mockResolvedValue(undefined);
		setClipboard({ writeText });
		const { execCommand } = installExecCommand(true);

		await user.click(button);

		expect(writeText).toHaveBeenCalledWith(ADDRESS);
		expect(execCommand).not.toHaveBeenCalled();
		expect(await screen.findByText(`Copied ${ADDRESS} to the clipboard.`)).toBeInTheDocument();
	});

	it("falls back to a temporary textarea + execCommand without navigator.clipboard (plain http)", async () => {
		const { user, button } = setup();
		setClipboard(undefined);
		const { execCommand, seen } = installExecCommand(true);

		await user.click(button);

		expect(execCommand).toHaveBeenCalledWith("copy");
		expect(seen).toEqual([{ command: "copy", selected: ADDRESS, readOnly: true }]);
		expect(await screen.findByText(`Copied ${ADDRESS} to the clipboard.`)).toBeInTheDocument();
		// The helper textarea is gone and focus is back on the button.
		expect(document.querySelector("textarea")).toBeNull();
		expect(button).toHaveFocus();
	});

	it("falls back when the Clipboard API rejects (permission denied)", async () => {
		const { user, button } = setup();
		setClipboard({ writeText: jest.fn().mockRejectedValue(new Error("NotAllowedError")) });
		const { execCommand } = installExecCommand(true);

		await user.click(button);

		expect(execCommand).toHaveBeenCalledWith("copy");
		expect(await screen.findByText(`Copied ${ADDRESS} to the clipboard.`)).toBeInTheDocument();
	});

	it("tells the user to copy manually when the fallback fails too", async () => {
		const { user, button } = setup();
		setClipboard(undefined);
		installExecCommand(false);

		await user.click(button);

		expect(await screen.findByRole("alert")).toHaveTextContent(
			`Couldn't copy. Select ${ADDRESS} and copy it manually.`
		);
		expect(document.querySelector("textarea")).toBeNull();
	});
});
