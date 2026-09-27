import { useState } from "react";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Chip from "@mui/material/Chip";
import CircularProgress from "@mui/material/CircularProgress";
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
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutline";
import EditIcon from "@mui/icons-material/Edit";
import PersonAddIcon from "@mui/icons-material/PersonAdd";
import { isApiError } from "../api/client";
import { userApi } from "../api/endpoints";
import { errorMessage } from "../api/problem";
import { ConfirmDialog } from "../components/ConfirmDialog";
import { EmailAddress } from "../components/EmailAddress";
import { FAB_CLEARANCE, PrimaryFab } from "../components/PrimaryFab";
import { UserFormDialog, type UserFormDialogMode } from "../components/UserFormDialog";
import { useRefreshUsers, useUsers } from "../hooks/useApiData";
import { useCurrentUser } from "../hooks/useAuth";
import { useCompactLayout } from "../hooks/useCompactLayout";
import { useNotify } from "../hooks/useNotify";
import type { UserDto } from "../models/api";
import { formatDate } from "../utils/format";

function deleteConflictMessage(user: UserDto, detail: string | undefined): string {
	if (detail) {
		return detail;
	}
	if (user.aliasCount > 0) {
		return `${user.email} still owns ${user.aliasCount} ${user.aliasCount === 1 ? "alias" : "aliases"}. Delete or reassign them first.`;
	}
	return "This user can't be deleted: you can't delete yourself or the last administrator.";
}

export function UsersPage() {
	const me = useCurrentUser();
	const notify = useNotify();
	const users = useUsers(true);
	const refreshUsers = useRefreshUsers();
	const theme = useTheme();
	// Same split as the aliases list: a table from md up, stacked cards below.
	const narrow = useMediaQuery(theme.breakpoints.down("md"));
	const compact = useCompactLayout();
	const [formMode, setFormMode] = useState<UserFormDialogMode | null>(null);
	const [deleting, setDeleting] = useState<UserDto | null>(null);
	const [deleteBusy, setDeleteBusy] = useState(false);
	const [deleteError, setDeleteError] = useState<string | null>(null);

	const confirmDelete = async () => {
		if (!deleting) {
			return;
		}
		setDeleteBusy(true);
		setDeleteError(null);
		try {
			await userApi.remove(deleting.id);
			await refreshUsers();
			notify(`Deleted ${deleting.email}.`);
			setDeleting(null);
		} catch (error) {
			if (isApiError(error, 409)) {
				setDeleteError(deleteConflictMessage(deleting, error.problem?.detail));
			} else if (isApiError(error, 404)) {
				await refreshUsers();
				setDeleting(null);
			} else {
				setDeleteError(errorMessage(error));
			}
		} finally {
			setDeleteBusy(false);
		}
	};

	const openCreate = () => setFormMode({ kind: "create" });

	// A render helper, not a component, so the table and the cards share one set of buttons.
	const rowActions = (u: UserDto) => (
		<Stack direction="row" sx={{ flexShrink: 0, justifyContent: "flex-end" }}>
			<IconButton
				aria-label={`Edit user ${u.email}`}
				onClick={() => setFormMode({ kind: "edit", user: u })}
			>
				<EditIcon fontSize="small" />
			</IconButton>
			<IconButton
				aria-label={`Delete user ${u.email}`}
				onClick={() => {
					setDeleteError(null);
					setDeleting(u);
				}}
			>
				<DeleteOutlineIcon fontSize="small" />
			</IconButton>
		</Stack>
	);

	return (
		<Stack spacing={2.5} sx={{ pb: compact ? FAB_CLEARANCE : 0 }}>
			<Stack direction="row" sx={{ alignItems: "center", gap: 1.5 }}>
				<Typography variant="h4" component="h1" sx={{ fontWeight: 700, flexGrow: 1 }}>
					Users
				</Typography>
				{compact ? undefined : (
					<Button variant="contained" startIcon={<PersonAddIcon />} onClick={openCreate}>
						Add user
					</Button>
				)}
			</Stack>

			{users.error ? (
				<Alert
					severity="error"
					action={
						<Button color="inherit" size="small" onClick={() => void users.mutate()}>
							Retry
						</Button>
					}
				>
					Couldn&apos;t load users: {errorMessage(users.error)}
				</Alert>
			) : undefined}

			{!users.data && users.isLoading ? (
				<Box sx={{ display: "grid", placeItems: "center", py: 6 }}>
					<CircularProgress aria-label="Loading users" />
				</Box>
			) : undefined}

			{users.data && narrow ? (
				<Stack
					component="ul"
					aria-label="Users"
					spacing={1.5}
					sx={{ listStyle: "none", m: 0, p: 0 }}
				>
					{users.data.map((u) => (
						<Paper
							component="li"
							variant="outlined"
							key={u.id}
							data-testid={`user-row-${u.id}`}
							sx={{ p: 2 }}
						>
							<Stack direction="row" sx={{ alignItems: "flex-start", gap: 1 }}>
								<Box sx={{ flexGrow: 1, minWidth: 0 }}>
									<Typography sx={{ fontWeight: 600, overflowWrap: "anywhere" }}>
										{u.displayName || <EmailAddress address={u.email} />}
										{u.id === me.id ? <You /> : undefined}
									</Typography>
									{u.displayName ? (
										<Typography
											variant="body2"
											color="text.secondary"
											sx={{ overflowWrap: "anywhere" }}
										>
											<EmailAddress address={u.email} />
										</Typography>
									) : undefined}
								</Box>
								{rowActions(u)}
							</Stack>
							<Stack
								direction="row"
								sx={{ alignItems: "center", flexWrap: "wrap", columnGap: 1.5, rowGap: 1, mt: 1 }}
							>
								<RoleChip user={u} />
								<Typography variant="body2" color="text.secondary">
									{u.aliasCount === 1 ? "1 alias" : `${u.aliasCount} aliases`}
								</Typography>
								<Typography variant="body2" color="text.secondary">
									Created <time dateTime={u.createdUtc}>{formatDate(u.createdUtc)}</time>
								</Typography>
							</Stack>
						</Paper>
					))}
				</Stack>
			) : undefined}

			{users.data && !narrow ? (
				<TableContainer component={Paper} variant="outlined">
					<Table aria-label="Users" size="small">
						<TableHead>
							<TableRow>
								<TableCell>Name</TableCell>
								<TableCell>Email</TableCell>
								<TableCell>Role</TableCell>
								<TableCell align="right">Aliases</TableCell>
								<TableCell>Created</TableCell>
								<TableCell align="right">Actions</TableCell>
							</TableRow>
						</TableHead>
						<TableBody>
							{users.data.map((u) => (
								<TableRow key={u.id} hover data-testid={`user-row-${u.id}`}>
									<TableCell>
										{u.displayName || "—"}
										{u.id === me.id ? <You /> : undefined}
									</TableCell>
									<TableCell sx={{ overflowWrap: "anywhere" }}>
										<EmailAddress address={u.email} />
									</TableCell>
									<TableCell>
										<RoleChip user={u} />
									</TableCell>
									<TableCell align="right">{u.aliasCount}</TableCell>
									<TableCell sx={{ whiteSpace: "nowrap" }}>
										<time dateTime={u.createdUtc}>{formatDate(u.createdUtc)}</time>
									</TableCell>
									<TableCell align="right">{rowActions(u)}</TableCell>
								</TableRow>
							))}
						</TableBody>
					</Table>
				</TableContainer>
			) : undefined}

			{compact ? (
				<PrimaryFab label="Add user" icon={<PersonAddIcon />} onClick={openCreate} />
			) : undefined}
			<UserFormDialog mode={formMode} onClose={() => setFormMode(null)} />
			<ConfirmDialog
				open={!!deleting}
				title={
					<>
						Delete <EmailAddress address={deleting?.email ?? "user"} />?
					</>
				}
				confirmLabel="Delete"
				destructive
				busy={deleteBusy}
				error={deleteError}
				onCancel={() => setDeleting(null)}
				onConfirm={() => void confirmDelete()}
			>
				They will no longer be able to sign in. Users who still own aliases can&apos;t be deleted.
			</ConfirmDialog>
		</Stack>
	);
}

function You() {
	return (
		<Typography component="span" color="text.secondary" sx={{ fontWeight: 400 }}>
			{" "}
			(you)
		</Typography>
	);
}

function RoleChip({ user }: { user: UserDto }) {
	return (
		<Chip
			size="small"
			variant="outlined"
			label={user.isAdmin ? "Admin" : "User"}
			color={user.isAdmin ? "primary" : "default"}
			sx={{ color: "text.primary" }}
		/>
	);
}
