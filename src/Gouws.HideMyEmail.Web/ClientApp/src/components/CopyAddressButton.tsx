import type { MouseEvent } from "react";
import IconButton from "@mui/material/IconButton";
import ContentCopyIcon from "@mui/icons-material/ContentCopy";
import { useNotify } from "../hooks/useNotify";
import { copyText } from "../utils/clipboard";

export function CopyAddressButton({ address }: { address: string }) {
	const notify = useNotify();

	const copy = async (event: MouseEvent<HTMLButtonElement>) => {
		if (await copyText(address, event.currentTarget)) {
			notify(`Copied ${address} to the clipboard.`);
		} else {
			notify(`Couldn't copy. Select ${address} and copy it manually.`, "error");
		}
	};

	return (
		<IconButton
			aria-label={`Copy ${address}`}
			onClick={(event) => void copy(event)}
			size="medium"
			sx={{ flexShrink: 0 }}
		>
			<ContentCopyIcon fontSize="small" />
		</IconButton>
	);
}
