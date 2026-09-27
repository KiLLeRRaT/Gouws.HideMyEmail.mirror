import type { ReactNode } from "react";
import Box from "@mui/material/Box";
import IconButton from "@mui/material/IconButton";
import Paper from "@mui/material/Paper";
import Stack from "@mui/material/Stack";
import Table from "@mui/material/Table";
import TableBody from "@mui/material/TableBody";
import TableCell from "@mui/material/TableCell";
import TableContainer from "@mui/material/TableContainer";
import TableHead from "@mui/material/TableHead";
import TableRow from "@mui/material/TableRow";
import Typography from "@mui/material/Typography";
import useMediaQuery from "@mui/material/useMediaQuery";
import { useTheme } from "@mui/material/styles";
import EditIcon from "@mui/icons-material/Edit";
import type { AliasDto } from "../models/api";
import { formatDate } from "../utils/format";
import { MissingAtProviderChip, SourceChip } from "./AliasChips";
import { AliasEnabledSwitch } from "./AliasEnabledSwitch";
import { CopyAddressButton } from "./CopyAddressButton";
import { EmailAddress } from "./EmailAddress";

export interface AliasListProps {
	aliases: AliasDto[];
	showOwner: boolean;
	onEdit: (alias: AliasDto) => void;
}

/** Table on desktop, stacked cards on narrow screens. Same controls and names in both. */
export function AliasList(props: AliasListProps) {
	const theme = useTheme();
	const narrow = useMediaQuery(theme.breakpoints.down("md"));
	return narrow ? <AliasCards {...props} /> : <AliasTable {...props} />;
}

function EditButton({ alias, onEdit }: { alias: AliasDto; onEdit: (alias: AliasDto) => void }) {
	return (
		<IconButton aria-label={`Edit ${alias.address}`} onClick={() => onEdit(alias)}>
			<EditIcon fontSize="small" />
		</IconButton>
	);
}

function AddressLine({ alias }: { alias: AliasDto }) {
	return (
		<Stack direction="row" spacing={0.5} sx={{ alignItems: "center", minWidth: 0 }}>
			<Typography
				component="span"
				sx={{ fontWeight: 600, overflowWrap: "anywhere", fontFamily: "inherit" }}
			>
				<EmailAddress address={alias.address} />
			</Typography>
			<CopyAddressButton address={alias.address} />
		</Stack>
	);
}

function AliasTable({ aliases, showOwner, onEdit }: AliasListProps) {
	return (
		<TableContainer component={Paper} variant="outlined">
			<Table aria-label="Aliases" size="small">
				<TableHead>
					<TableRow>
						<TableCell>Address</TableCell>
						<TableCell>Label</TableCell>
						<TableCell>Forwards to</TableCell>
						{showOwner ? <TableCell>Owner</TableCell> : undefined}
						<TableCell>Enabled</TableCell>
						<TableCell>Source</TableCell>
						<TableCell>Created</TableCell>
						<TableCell align="right">
							<Box component="span" sx={visuallyHidden}>
								Actions
							</Box>
						</TableCell>
					</TableRow>
				</TableHead>
				<TableBody>
					{aliases.map((alias) => (
						<TableRow key={alias.id} hover data-testid={`alias-row-${alias.id}`}>
							<TableCell sx={{ maxWidth: 320 }}>
								<AddressLine alias={alias} />
								{alias.isMissingAtProvider ? <MissingAtProviderChip /> : undefined}
							</TableCell>
							<TableCell>{alias.label || <Muted>—</Muted>}</TableCell>
							<TableCell sx={{ overflowWrap: "anywhere" }}>{alias.forwardTo}</TableCell>
							{showOwner ? (
								<TableCell sx={{ overflowWrap: "anywhere" }}>{alias.ownerEmail}</TableCell>
							) : undefined}
							<TableCell>
								<AliasEnabledSwitch alias={alias} />
							</TableCell>
							<TableCell>
								<SourceChip source={alias.source} />
							</TableCell>
							<TableCell sx={{ whiteSpace: "nowrap" }}>
								<time dateTime={alias.createdUtc}>{formatDate(alias.createdUtc)}</time>
							</TableCell>
							<TableCell align="right">
								<EditButton alias={alias} onEdit={onEdit} />
							</TableCell>
						</TableRow>
					))}
				</TableBody>
			</Table>
		</TableContainer>
	);
}

function AliasCards({ aliases, showOwner, onEdit }: AliasListProps) {
	return (
		<Stack component="ul" aria-label="Aliases" spacing={1.5} sx={{ listStyle: "none", m: 0, p: 0 }}>
			{aliases.map((alias) => (
				<Paper
					component="li"
					variant="outlined"
					key={alias.id}
					data-testid={`alias-row-${alias.id}`}
					sx={{ p: 2 }}
				>
					<Stack spacing={1}>
						<Stack direction="row" sx={{ alignItems: "flex-start", gap: 1 }}>
							<Box sx={{ flexGrow: 1, minWidth: 0 }}>
								<AddressLine alias={alias} />
								{alias.label ? <Typography variant="body2">{alias.label}</Typography> : undefined}
							</Box>
							<EditButton alias={alias} onEdit={onEdit} />
						</Stack>
						<Typography variant="body2" color="text.secondary" sx={{ overflowWrap: "anywhere" }}>
							Forwards to {alias.forwardTo}
							{showOwner ? ` · Owner ${alias.ownerEmail}` : ""}
						</Typography>
						<Stack direction="row" sx={{ alignItems: "center", flexWrap: "wrap", gap: 1 }}>
							<SourceChip source={alias.source} />
							{alias.isMissingAtProvider ? <MissingAtProviderChip /> : undefined}
							<Typography variant="body2" color="text.secondary">
								Created <time dateTime={alias.createdUtc}>{formatDate(alias.createdUtc)}</time>
							</Typography>
							<Box sx={{ flexGrow: 1 }} />
							<Stack direction="row" sx={{ alignItems: "center" }}>
								<Typography variant="body2" component="span" aria-hidden>
									Enabled
								</Typography>
								<AliasEnabledSwitch alias={alias} />
							</Stack>
						</Stack>
					</Stack>
				</Paper>
			))}
		</Stack>
	);
}

function Muted({ children }: { children: ReactNode }) {
	return (
		<Typography component="span" color="text.secondary">
			{children}
		</Typography>
	);
}

// Mirrors @mui/utils visuallyHidden; spelled out with px units (a bare `width: 1` in sx means 100%).
const visuallyHidden = {
	border: 0,
	clip: "rect(0 0 0 0)",
	height: "1px",
	margin: "-1px",
	overflow: "hidden",
	padding: 0,
	position: "absolute",
	whiteSpace: "nowrap",
	width: "1px"
} as const;
