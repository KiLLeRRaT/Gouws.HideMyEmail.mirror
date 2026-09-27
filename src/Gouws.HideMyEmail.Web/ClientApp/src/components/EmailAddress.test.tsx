import { render, screen } from "@testing-library/react";
import { addressSegments, EmailAddress } from "./EmailAddress";

describe("EmailAddress", () => {
	it("offers a break after each dot and before the @", () => {
		expect(addressSegments("something.long.word.123@mail.example.org")).toEqual([
			"something.",
			"long.",
			"word.",
			"123",
			"@mail.",
			"example.",
			"org"
		]);
		expect(addressSegments("plain")).toEqual(["plain"]);
	});

	it("keeps the text and the accessible name exactly the address", () => {
		const address = "something.long.word.123@mail.example.org";
		render(
			<button type="button">
				<EmailAddress address={address} />
			</button>
		);
		const button = screen.getByRole("button", { name: address });
		expect(button).toHaveTextContent(address);
		expect(button.querySelectorAll("wbr")).toHaveLength(6);
	});
});
