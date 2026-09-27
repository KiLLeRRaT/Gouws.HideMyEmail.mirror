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
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutline";
import EditIcon from "@mui/icons-material/Edit";
import PersonAddIcon from "@mui/icons-material/PersonAdd";
import { isApiError } from "../api/client";
import { userApi } from "../api/endpoints";
import { errorMessage } from "../api/problem";
import { ConfirmDialog } from "../components/ConfirmDialog";
import { UserFormDialog, type UserFormDialogMode } from "../components/UserFormDialog";
import { useRefreshUsers, useUsers } from "../hooks/useApiData";
import { useCurrentUser } from "../hooks/useAuth";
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

	return (
		<Stack spacing={2.5}>
			<Stack
				direction={{ xs: "column", sm: "row" }}
				sx={{ alignItems: { xs: "stretch", sm: "center" }, gap: 1.5 }}
			>
				<Typography variant="h4" component="h1" sx={{ fontWeight: 700, flexGrow: 1 }}>
					Users
				</Typography>
				<Button
					variant="contained"
					startIcon={<PersonAddIcon />}
					onClick={() => setFormMode({ kind: "create" })}
				>
					Add user
				</Button>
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

			{users.data ? (
				<TableContainer component={Paper} variant="outlined">
					<Table aria-label="Users" size="small">
						<TableHead>
							<TableRow>
								<TableCell>Name</TableCell>
								<TableCell>Email</TableCell>
								<TableCell>Role</TableCell>
								<TableCell align="right">Aliases</TableCell>
								<TableCell sx={{ display: { xs: "none", sm: "table-cell" } }}>Created</TableCell>
								<TableCell align="right">Actions</TableCell>
							</TableRow>
						</TableHead>
						<TableBody>
							{users.data.map((u) => (
								<TableRow key={u.id} hover data-testid={`user-row-${u.id}`}>
									<TableCell>
										{u.displayName || "—"}
										{u.id === me.id ? (
											<Typography component="span" color="text.secondary">
												{" "}
												(you)
											</Typography>
										) : undefined}
									</TableCell>
									<TableCell sx={{ overflowWrap: "anywhere" }}>{u.email}</TableCell>
									<TableCell>
										<Chip
											size="small"
											variant="outlined"
											label={u.isAdmin ? "Admin" : "User"}
											color={u.isAdmin ? "primary" : "default"}
											sx={{ color: "text.primary" }}
										/>
									</TableCell>
									<TableCell align="right">{u.aliasCount}</TableCell>
									<TableCell
										sx={{ display: { xs: "none", sm: "table-cell" }, whiteSpace: "nowrap" }}
									>
										<time dateTime={u.createdUtc}>{formatDate(u.createdUtc)}</time>
									</TableCell>
									<TableCell align="right" sx={{ whiteSpace: "nowrap" }}>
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
									</TableCell>
								</TableRow>
							))}
						</TableBody>
					</Table>
				</TableContainer>
			) : undefined}

			<UserFormDialog mode={formMode} onClose={() => setFormMode(null)} />
			<ConfirmDialog
				open={!!deleting}
				title={`Delete ${deleting?.email ?? "user"}?`}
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
