import Alert from "@mui/material/Alert";

/** Form-level error (server problem not tied to one field). Announced when it appears. */
export function FormErrorAlert({ messages }: { messages: string[] }) {
	if (messages.length === 0) {
		return null;
	}
	return (
		<Alert severity="error" role="alert">
			{messages.length === 1 ? (
				messages[0]
			) : (
				<ul style={{ margin: 0, paddingLeft: "1.25em" }}>
					{messages.map((m) => (
						<li key={m}>{m}</li>
					))}
				</ul>
			)}
		</Alert>
	);
}
