import { useId, useMemo, useState } from "react";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import CircularProgress from "@mui/material/CircularProgress";
import Collapse from "@mui/material/Collapse";
import InputAdornment from "@mui/material/InputAdornment";
import MenuItem from "@mui/material/MenuItem";
import Paper from "@mui/material/Paper";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import Typography from "@mui/material/Typography";
import AddIcon from "@mui/icons-material/Add";
import AlternateEmailIcon from "@mui/icons-material/AlternateEmail";
import FilterListIcon from "@mui/icons-material/FilterList";
import SearchIcon from "@mui/icons-material/Search";
import { useSearchParams } from "react-router-dom";
import { errorMessage } from "../api/problem";
import { AliasDetailDialog } from "../components/AliasDetailDialog";
import { AliasList } from "../components/AliasList";
import { CreateAliasDialog } from "../components/CreateAliasDialog";
import { FAB_CLEARANCE, PrimaryFab } from "../components/PrimaryFab";
import { SyncButton } from "../components/SyncButton";
import { useAliases, useProviders, useUsers } from "../hooks/useApiData";
import { useCurrentUser } from "../hooks/useAuth";
import { useCompactLayout } from "../hooks/useCompactLayout";
import { useDebouncedValue } from "../hooks/useDebouncedValue";
import type { AliasDto, AliasQuery } from "../models/api";
import { selectFieldProps } from "../utils/fieldProps";

export const SEARCH_DEBOUNCE_MS = 300;

/** `ownerId` page param that shows every owner's aliases to an admin. */
const ALL_OWNERS = "all";

type EnabledFilter = "" | "true" | "false";

export function AliasesPage() {
	const user = useCurrentUser();
	const [params, setParams] = useSearchParams();
	const domain = params.get("domain") ?? "";
	const enabledParam = params.get("enabled");
	const enabled: EnabledFilter =
		enabledParam === "true" || enabledParam === "false" ? enabledParam : "";
	// Admins see their own aliases unless the URL names another owner or ALL_OWNERS. The default
	// has no param, so it has one canonical URL.
	const ownerFilter = user.isAdmin ? params.get("ownerId") || user.id : "";
	const ownerId = ownerFilter === ALL_OWNERS ? "" : ownerFilter;
	// Only someone else's aliases narrow the list; "mine" and "all" are both the unfiltered view.
	const otherOwner = !!ownerId && ownerId !== user.id;

	const [searchText, setSearchText] = useState(params.get("search") ?? "");
	const search = useDebouncedValue(searchText.trim(), SEARCH_DEBOUNCE_MS);

	const query: AliasQuery = useMemo(
		() => ({
			search: search || undefined,
			domain: domain || undefined,
			enabled: enabled === "" ? undefined : enabled === "true",
			ownerId: ownerId || undefined
		}),
		[search, domain, enabled, ownerId]
	);
	const hasFilters = !!(query.search || query.domain || enabled || otherOwner);

	const aliases = useAliases(query);
	const providers = useProviders();
	const users = useUsers(user.isAdmin);
	const domains = useMemo(
		() =>
			Array.from(
				new Set((providers.data ?? []).flatMap((p) => p.domains.map((d) => d.domain)))
			).sort(),
		[providers.data]
	);

	const compact = useCompactLayout();
	const filtersId = useId();
	const [filtersOpen, setFiltersOpen] = useState(false);
	const [createOpen, setCreateOpen] = useState(false);
	const [editing, setEditing] = useState<AliasDto | null>(null);

	const setParam = (name: string, value: string) => {
		setParams(
			(prev) => {
				const next = new URLSearchParams(prev);
				if (value) {
					next.set(name, value);
				} else {
					next.delete(name);
				}
				return next;
			},
			{ replace: true }
		);
	};

	const clearFilters = () => {
		setSearchText("");
		setParams(new URLSearchParams(), { replace: true });
	};

	const list = aliases.data;
	const activeFilterCount = [domain, enabled, otherOwner].filter(Boolean).length;
	// The signed-in admin is known before /api/users loads, so the default shows from first render.
	const owners = users.data ?? [user];

	const searchField = (
		<TextField
			label="Search"
			type="search"
			value={searchText}
			onChange={(event) => setSearchText(event.target.value)}
			sx={{ flexGrow: 1, minWidth: { md: 240 } }}
			size="small"
			slotProps={{
				htmlInput: {
					enterKeyHint: "search",
					autoCapitalize: "none",
					autoCorrect: "off",
					spellCheck: false
				},
				input: {
					startAdornment: (
						<InputAdornment position="start">
							<SearchIcon fontSize="small" />
						</InputAdornment>
					)
				}
			}}
		/>
	);

	const selectFilters = (
		<>
			<TextField
				{...selectFieldProps("domain")}
				select
				label="Domain"
				value={domains.includes(domain) || !domain ? domain : ""}
				onChange={(event) => setParam("domain", event.target.value)}
				size="small"
				sx={{ minWidth: 180 }}
			>
				<MenuItem value="">All domains</MenuItem>
				{domains.map((d) => (
					<MenuItem key={d} value={d}>
						{d}
					</MenuItem>
				))}
			</TextField>
			<TextField
				{...selectFieldProps("enabled")}
				select
				label="Status"
				value={enabled}
				onChange={(event) => setParam("enabled", event.target.value)}
				size="small"
				sx={{ minWidth: 150 }}
			>
				<MenuItem value="">All</MenuItem>
				<MenuItem value="true">Enabled</MenuItem>
				<MenuItem value="false">Disabled</MenuItem>
			</TextField>
			{user.isAdmin ? (
				<TextField
					{...selectFieldProps("ownerId")}
					select
					label="Owner"
					value={owners.some((u) => u.id === ownerFilter) ? ownerFilter : ALL_OWNERS}
					onChange={(event) =>
						setParam("ownerId", event.target.value === user.id ? "" : event.target.value)
					}
					size="small"
					sx={{ minWidth: 200 }}
				>
					<MenuItem value={ALL_OWNERS}>All owners</MenuItem>
					{owners.map((u) => (
						<MenuItem key={u.id} value={u.id}>
							{u.displayName || u.email}
						</MenuItem>
					))}
				</TextField>
			) : undefined}
		</>
	);

	return (
		<Stack spacing={2.5} sx={{ pb: compact ? FAB_CLEARANCE : 0 }}>
			<Stack direction="row" sx={{ alignItems: "center", gap: 1.5 }}>
				<Typography variant="h4" component="h1" sx={{ fontWeight: 700, flexGrow: 1 }}>
					Aliases
				</Typography>
				{user.isAdmin ? <SyncButton /> : undefined}
				{compact ? undefined : (
					<Button variant="contained" startIcon={<AddIcon />} onClick={() => setCreateOpen(true)}>
						Create new address
					</Button>
				)}
			</Stack>

			{compact ? (
				// Phones: search stays visible; the three selects fold away behind one button that
				// shows how many are active, so the list starts near the top of the screen.
				<Box role="search" aria-label="Filter aliases">
					<Stack direction="row" spacing={1} sx={{ alignItems: "stretch" }}>
						{searchField}
						<Button
							variant={activeFilterCount > 0 ? "contained" : "outlined"}
							startIcon={<FilterListIcon />}
							aria-expanded={filtersOpen}
							aria-controls={filtersId}
							onClick={() => setFiltersOpen((open) => !open)}
							sx={{ flexShrink: 0 }}
						>
							{activeFilterCount > 0 ? `Filters (${activeFilterCount})` : "Filters"}
						</Button>
					</Stack>
					<Collapse in={filtersOpen} id={filtersId}>
						<Stack direction={{ xs: "column", sm: "row" }} spacing={1.5} sx={{ pt: 1.5 }}>
							{selectFilters}
						</Stack>
					</Collapse>
				</Box>
			) : (
				<Stack
					role="search"
					aria-label="Filter aliases"
					direction={{ xs: "column", md: "row" }}
					spacing={1.5}
				>
					{searchField}
					{selectFilters}
				</Stack>
			)}

			{aliases.error ? (
				<Alert
					severity="error"
					action={
						<Button color="inherit" size="small" onClick={() => void aliases.mutate()}>
							Retry
						</Button>
					}
				>
					Couldn&apos;t load aliases: {errorMessage(aliases.error)}
				</Alert>
			) : undefined}

			<Typography role="status" variant="body2" color="text.secondary">
				{list === undefined
					? aliases.isLoading
						? "Loading aliases…"
						: ""
					: `${list.length} ${list.length === 1 ? "alias" : "aliases"}${hasFilters ? " match" : ""}`}
			</Typography>

			{list === undefined && aliases.isLoading ? (
				<Box sx={{ display: "grid", placeItems: "center", py: 6 }}>
					<CircularProgress aria-label="Loading aliases" />
				</Box>
			) : undefined}

			{list && list.length > 0 ? (
				<AliasList aliases={list} showOwner={user.isAdmin} onEdit={setEditing} />
			) : undefined}

			{list && list.length === 0 && hasFilters ? (
				<Paper variant="outlined" sx={{ p: 4, textAlign: "center" }}>
					<Typography sx={{ mb: 2 }}>No aliases match these filters.</Typography>
					<Button onClick={clearFilters}>Clear filters</Button>
				</Paper>
			) : undefined}

			{list && list.length === 0 && !hasFilters ? (
				<Paper variant="outlined" sx={{ p: { xs: 3, sm: 6 }, textAlign: "center" }}>
					<AlternateEmailIcon color="primary" sx={{ fontSize: 56 }} aria-hidden />
					<Typography variant="h6" component="h2" sx={{ mt: 1 }}>
						No addresses yet
					</Typography>
					<Typography color="text.secondary" sx={{ mt: 1, mb: 3, maxWidth: 440, mx: "auto" }}>
						Create a unique, random address to hand out instead of your real email. Mail sent to it
						is forwarded to you, and you can switch it off any time.
					</Typography>
					<Button variant="contained" startIcon={<AddIcon />} onClick={() => setCreateOpen(true)}>
						Create your first address
					</Button>
				</Paper>
			) : undefined}

			{compact ? (
				<PrimaryFab
					label="Create new address"
					icon={<AddIcon />}
					onClick={() => setCreateOpen(true)}
				/>
			) : undefined}
			<CreateAliasDialog open={createOpen} onClose={() => setCreateOpen(false)} />
			<AliasDetailDialog alias={editing} onClose={() => setEditing(null)} />
		</Stack>
	);
}
