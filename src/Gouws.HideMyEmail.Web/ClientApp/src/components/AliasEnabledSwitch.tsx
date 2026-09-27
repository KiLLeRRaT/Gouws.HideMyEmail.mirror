import { useState } from "react";
import Switch from "@mui/material/Switch";
import { aliasApi } from "../api/endpoints";
import { errorMessage } from "../api/problem";
import { useRefreshAliases } from "../hooks/useApiData";
import { useNotify } from "../hooks/useNotify";
import type { AliasDto } from "../models/api";

/**
 * Toggles forwarding on/off. Shows the requested state immediately (optimistic) and locks the
 * switch until the server answers; on failure it snaps back and says why.
 */
export function AliasEnabledSwitch({ alias }: { alias: AliasDto }) {
	const notify = useNotify();
	const refreshAliases = useRefreshAliases();
	const [pending, setPending] = useState<boolean | null>(null);
	const checked = pending ?? alias.isEnabled;

	const toggle = async (next: boolean) => {
		setPending(next);
		try {
			await aliasApi.update(alias.id, { isEnabled: next });
			await refreshAliases();
			notify(`${alias.address} ${next ? "enabled" : "disabled"}.`);
		} catch (error) {
			notify(
				`Couldn't ${next ? "enable" : "disable"} ${alias.address}: ${errorMessage(error)}`,
				"error"
			);
		} finally {
			setPending(null);
		}
	};

	return (
		<Switch
			checked={checked}
			disabled={pending !== null}
			onChange={(_event, value) => void toggle(value)}
			slotProps={{ input: { "aria-label": `Forwarding enabled for ${alias.address}` } }}
		/>
	);
}
